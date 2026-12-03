using System.Globalization;
using System.Text;
using Fonoteca.Library.Transcoding;
using Fonoteca.OpenSubsonic.Protocol;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Retrieval;

/// <summary>
/// <c>hls</c>: a playlist of segments, each transcoded when it is fetched, and with several
/// bitrates a playlist of such playlists. What a playlist links to is signed, not signed in to.
/// </summary>
// ponytail: each segment is encoded on its own, which can be heard as a tick between them; one
// ffmpeg cutting the whole song would cure it.
public static class HlsEndpoints
{
    private const string Method = "hls.m3u8";
    private const string VariantMethod = "hlsVariant.m3u8";
    private const string SegmentMethod = "hlsSegment.ts";
    private const string PlaylistContentType = "application/vnd.apple.mpegurl";
    private const int SegmentSeconds = 10;

    private static readonly TimeSpan SegmentLength = TimeSpan.FromSeconds(SegmentSeconds);

    public static void MapHlsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonicMedia(Method, GetPlaylistAsync);
        endpoints.MapSubsonicLink(VariantMethod, GetVariantAsync);
        endpoints.MapSubsonicLink(SegmentMethod, GetSegmentAsync);
    }

    private static async Task<IResult> GetPlaylistAsync(SubsonicCall call)
    {
        var id = call.Parameters.Require("id");
        var bitrates = ReadBitrates(call.Parameters);
        var duration = await FindDurationAsync(call.Services, id, call.CancellationToken).ConfigureAwait(false);
        var links = call.Services.GetRequiredService<SignedLinks>();
        return bitrates.Count > 1
            ? Variants(links, id, bitrates)
            : Segments(links, id, bitrates[0], duration);
    }

    private static async Task<IResult> GetVariantAsync(
        SubsonicParameters parameters,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var links = services.GetRequiredService<SignedLinks>();
        var values = links.Read(VariantMethod, parameters, "id", "bitRate");
        var duration = await FindDurationAsync(services, values[0], cancellationToken).ConfigureAwait(false);
        return Segments(links, values[0], Number(values[1]), duration);
    }

    private static async Task<IResult> GetSegmentAsync(
        SubsonicParameters parameters,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var values = services.GetRequiredService<SignedLinks>()
            .Read(SegmentMethod, parameters, "id", "bitRate", "segment");
        var file = await RetrievalEndpoints.FindSongFileAsync(services, values[0], cancellationToken)
            .ConfigureAwait(false);
        var request = new TranscodeRequest(file.FullPath, TranscodeFormat.HlsSegment, Number(values[1]))
        {
            Start = SegmentLength * Number(values[2]),
            Length = SegmentLength,
        };
        return await RetrievalEndpoints.TranscodedAsync(services, request, cancellationToken).ConfigureAwait(false);
    }

    private static IResult Variants(SignedLinks links, string id, IReadOnlyList<int> bitrates)
    {
        var playlist = new StringBuilder("#EXTM3U\n");
        foreach (var kbps in bitrates)
        {
            playlist
                .Append(CultureInfo.InvariantCulture, $"#EXT-X-STREAM-INF:BANDWIDTH={kbps * 1000}\n")
                .Append(links.To(VariantMethod, ("id", id), ("bitRate", Text(kbps))))
                .Append('\n');
        }

        return Playlist(playlist);
    }

    private static IResult Segments(SignedLinks links, string id, int kbps, TimeSpan duration)
    {
        var playlist = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n")
            .Append(CultureInfo.InvariantCulture, $"#EXT-X-TARGETDURATION:{SegmentSeconds}\n")
            .Append("#EXT-X-MEDIA-SEQUENCE:0\n#EXT-X-PLAYLIST-TYPE:VOD\n");
        var count = (int)Math.Ceiling(duration / SegmentLength);
        for (var segment = 0; segment < count; segment++)
        {
            var length = Math.Min(SegmentSeconds, duration.TotalSeconds - (segment * SegmentSeconds));
            playlist
                .Append(CultureInfo.InvariantCulture, $"#EXTINF:{length:0.000},\n")
                .Append(links.To(SegmentMethod, ("id", id), ("bitRate", Text(kbps)), ("segment", Text(segment))))
                .Append('\n');
        }

        return Playlist(playlist.Append("#EXT-X-ENDLIST\n"));
    }

    private static IResult Playlist(StringBuilder playlist) =>
        Results.Text(playlist.ToString(), PlaylistContentType, Encoding.UTF8);

    private static async Task<TimeSpan> FindDurationAsync(
        IServiceProvider services,
        string id,
        CancellationToken cancellationToken)
    {
        var file = await RetrievalEndpoints.FindSongFileAsync(services, id, cancellationToken).ConfigureAwait(false);
        return file.Duration is { } duration && duration > TimeSpan.Zero
            ? duration
            : throw new SubsonicException(SubsonicErrorCode.Generic, "The song's length is not known.");
    }

    // `1000` or, for video, `1000@480x360`; the size says nothing about audio.
    private static List<int> ReadBitrates(SubsonicParameters parameters)
    {
        var given = parameters.FindAll("bitRate")
            .Select(text => int.TryParse(text.Split('@')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var kbps)
                ? kbps
                : throw new SubsonicException(SubsonicErrorCode.Generic, "Parameter is not a number: bitRate"))
            .Select(kbps => kbps == 0 ? TranscodeFormat.HlsSegment.DefaultKbps : TranscodeFormat.Clamp(kbps))
            .Distinct()
            .ToList();
        return given.Count > 0 ? given : [TranscodeFormat.HlsSegment.DefaultKbps];
    }

    private static int Number(string signed) => int.Parse(signed, CultureInfo.InvariantCulture);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
