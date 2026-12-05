using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Lyrics;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Retrieval;

/// <summary>
/// The spec's Media retrieval category, but for <c>getCaptions</c>, which is for video, and
/// <c>hls</c>, which has its own file. Fetching a song records no play.
/// </summary>
public static class RetrievalEndpoints
{
    public static void MapRetrievalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonicMedia("stream", StreamAsync);
        endpoints.MapSubsonicMedia("download", DownloadAsync);
        endpoints.MapSubsonicMedia("getCoverArt", GetCoverArtAsync);
        endpoints.MapSubsonicMedia("getAvatar", GetAvatarAsync);
        endpoints.MapSubsonic("getLyrics", GetLyricsAsync);
        endpoints.MapSubsonic("getLyricsBySongId", GetLyricsBySongIdAsync);
    }

    private static async Task<IResult> StreamAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Stream);
        var file = await FindSongFileAsync(call, call.Parameters.Require("id")).ConfigureAwait(false);
        var choice = TranscodeChoice.For(
            file,
            call.Parameters.Find("format"),
            call.Parameters.FindNumber("maxBitRate") ?? 0,
            call.Account.MaximumBitRateKbps);
        if (choice is null)
        {
            return Original(file);
        }

        var request = new TranscodeRequest(file.FullPath, choice.Format, choice.Kbps)
        {
            // Only a transcode starts later: whoever gets the original seeks in it with ranges.
            Start = TranscodeStart.At(call.Parameters.FindNumber("timeOffset"), file.Duration),
        };
        return await TranscodedAsync(call, request).ConfigureAwait(false);
    }

    private static async Task<IResult> DownloadAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Download);
        var file = await FindSongFileAsync(call, call.Parameters.Require("id")).ConfigureAwait(false);
        return Original(file, Path.GetFileName(file.FullPath));
    }

    private static async Task<IResult> GetCoverArtAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var size = call.Parameters.FindNumber("size") is > 0 and var asked ? asked : (int?)null;
        var cover = await Files(call).FindCoverAsync(id, size, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Cover art");
        return Results.Bytes(cover.Content, cover.ContentType, lastModified: cover.Changed);
    }

    private static async Task<IResult> GetAvatarAsync(SubsonicCall call)
    {
        var username = call.Parameters.Require("username");
        var avatar = await call.Services.GetRequiredService<IAvatars>()
            .FindAsync(username, call.CancellationToken)
            .ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Avatar");
        return Results.Bytes(avatar.Content, avatar.ContentType);
    }

    private static async Task<SubsonicPayload?> GetLyricsAsync(SubsonicCall call)
    {
        var artist = call.Parameters.Find("artist");
        var title = call.Parameters.Find("title");
        var lyrics = await Files(call).FindLyricsAsync(artist, title, call.Scope, call.CancellationToken).ConfigureAwait(false);

        // No words is an answer, not a failure: the element comes empty.
        return new("lyrics", lyrics is null
            ? new PlainLyrics { Value = string.Empty }
            : new PlainLyrics { Value = lyrics.Text, Artist = lyrics.Artist, Title = lyrics.Title });
    }

    private static async Task<SubsonicPayload?> GetLyricsBySongIdAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var isEnhanced = call.Parameters.FindFlag("enhanced") ?? false;
        var tracks = await Files(call).FindSongLyricsAsync(id, call.Scope, call.CancellationToken).ConfigureAwait(false)
            ?? throw SubsonicException.NotFound("Song");
        return new("lyricsList", StructuredLyricsBuilder.Build(tracks, isEnhanced));
    }

    internal static async Task<SongFile> FindSongFileAsync(SubsonicCall call, string songId) =>
        await FindSongFileAsync(call.Services, songId, call.Scope, call.CancellationToken).ConfigureAwait(false);

    internal static async Task<SongFile> FindSongFileAsync(
        IServiceProvider services,
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var file = await services.GetRequiredService<IMediaFiles>()
            .FindSongFileAsync(songId, scope, cancellationToken)
            .ConfigureAwait(false);

        // The index may be behind the disk.
        return file is not null && File.Exists(file.FullPath) ? file : throw SubsonicException.NotFound("Song");
    }

    internal static async Task<IResult> TranscodedAsync(
        IServiceProvider services,
        TranscodeRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var audio = await services.GetRequiredService<ITranscoder>()
                .OpenAsync(request, cancellationToken)
                .ConfigureAwait(false);
            return Results.Stream(audio, request.Format.ContentType);
        }
        catch (TranscoderBusyException busy)
        {
            throw new SubsonicException(SubsonicErrorCode.Generic, busy.Message);
        }
    }

    private static Task<IResult> TranscodedAsync(SubsonicCall call, TranscodeRequest request) =>
        TranscodedAsync(call.Services, request, call.CancellationToken);

    // Opened here, so that a file that cannot be read is refused before any header is written.
    internal static IResult Original(SongFile file, string? downloadName = null) => Results.File(
        new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
        file.ContentType,
        downloadName,
        lastModified: File.GetLastWriteTimeUtc(file.FullPath),
        enableRangeProcessing: true);

    private static IMediaFiles Files(SubsonicCall call) => call.Services.GetRequiredService<IMediaFiles>();
}
