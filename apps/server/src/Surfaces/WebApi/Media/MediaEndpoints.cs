using Fonoteca.Library.Browsing;
using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.WebApi.Accounts;
using Fonoteca.WebApi.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Fonoteca.WebApi.Media;

/// <summary>
/// Songs and covers for a page that holds only the session cookie, which OpenSubsonic's routes do not
/// take. They answer as OpenSubsonic's <c>stream</c> and <c>getCoverArt</c> do: within the account's
/// folders, a song only to an account with the stream role and never above its bit rate limit.
/// </summary>
internal static class MediaEndpoints
{
    public static void MapMediaEndpoints(this IEndpointRouteBuilder api)
    {
        var media = api.MapGroup("/media");
        media.MapGet("/songs/{id}/stream", StreamAsync);
        media.MapGet("/covers/{id}", CoverAsync);
    }

    private static async Task<IResult> StreamAsync(string id, HttpContext context, IMediaFiles files, ITranscoder transcoder)
    {
        var account = SignedInFilter.AccountOf(context);
        if (!Problems.Has(account, AccountRoles.Stream))
        {
            return Problems.Forbidden();
        }

        var file = await files.FindSongFileAsync(id, new MusicScope(account.MusicRootIds), context.RequestAborted).ConfigureAwait(false);

        // The index may be behind the disk.
        if (file is null || !File.Exists(file.FullPath))
        {
            return Problems.Refused(StatusCodes.Status404NotFound, "No such song");
        }

        var choice = TranscodeChoice.For(file, "raw", 0, account.MaximumBitRateKbps);
        return choice is null ? Original(file) : await TranscodedAsync(transcoder, file, choice, context.RequestAborted).ConfigureAwait(false);
    }

    private static async Task<IResult> CoverAsync(string id, int? size, HttpContext context, IMediaFiles files)
    {
        var account = SignedInFilter.AccountOf(context);
        var cover = await files
            .FindCoverAsync(id, size is > 0 ? size : null, new MusicScope(account.MusicRootIds), context.RequestAborted)
            .ConfigureAwait(false);
        return cover is null
            ? Problems.Refused(StatusCodes.Status404NotFound, "No such cover")
            : Results.Bytes(cover.Content, cover.ContentType, lastModified: cover.Changed);
    }

    // Opened here, so that a file that cannot be read is refused before any header is written.
    private static IResult Original(SongFile file) => Results.File(
        new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
        file.ContentType,
        lastModified: File.GetLastWriteTimeUtc(file.FullPath),
        enableRangeProcessing: true);

    private static async Task<IResult> TranscodedAsync(ITranscoder transcoder, SongFile file, TranscodeChoice choice, CancellationToken cancellationToken)
    {
        try
        {
            var audio = await transcoder
                .OpenAsync(new TranscodeRequest(file.FullPath, choice.Format, choice.Kbps), cancellationToken)
                .ConfigureAwait(false);
            return Results.Stream(audio, choice.Format.ContentType);
        }
        catch (TranscoderBusyException busy)
        {
            return Problems.Refused(StatusCodes.Status503ServiceUnavailable, busy.Message);
        }
    }
}
