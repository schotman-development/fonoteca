using System.Text.Json;
using Fonoteca.Data;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Ingest;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// OpenSubsonic's <c>transcoding</c> extension: the client says what it plays,
/// the server says how to send a song, and the stream follows.
/// </summary>
/// <remarks>
/// A negotiation over what <c>stream</c> already does
/// (<see cref="TranscodeDecision"/> is <see cref="Transcode.For"/> plus a
/// comparison with the client's profiles), so the bytes of
/// <c>getTranscodeStream</c> are <c>stream</c>'s, with the offset in
/// <c>offset</c>. Songs only; the library holds no podcasts. The account's
/// <c>maxBitRate</c>, which nothing else applies, caps the decision. The
/// <c>transcodeParams</c> a client hands back are read as untrusted: a rate
/// outside what Subsonic lists, or a codec the server does not make, is
/// refused.
/// </remarks>
public static partial class SubsonicEndpoints
{
    /// <summary>A client profile is a few hundred bytes; this is for the one that is not.</summary>
    private const int ClientInfoLimitBytes = 64 * 1024;

    private static readonly JsonSerializerOptions ClientInfoJson = new(JsonSerializerDefaults.Web);

    private static async Task<IResult> GetTranscodeDecision(
        HttpContext http,
        FonotecaDbContext db,
        UserManager<Account> users,
        CancellationToken cancellationToken)
    {
        if (!May(http, AccountRoles.Stream)) return NotAuthorized();
        if (!HttpMethods.IsPost(http.Request.Method)) return SubsonicResult.Error(0, "getTranscodeDecision must be a POST.");
        if (Missing(http, "mediaId") is { } missing) return missing;
        if (!IsSong(http)) return NotASong();

        var client = await ReadClientInfoAsync(http, cancellationToken).ConfigureAwait(false);

        if (client is null) return SubsonicResult.Error(10, "The body must be a ClientInfo object.");

        var path = await PathOfAsync(db, Text(http, "mediaId"), cancellationToken).ConfigureAwait(false);

        if (path is null || !AudioFormats.IsAudioFile(path)) return NotASong();

        var source = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.Path == path)
            .Select(file => file.Quality)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var account = await users.GetUserAsync(http.User).ConfigureAwait(false);
        var decision = TranscodeDecision.Decide(client, Path.GetExtension(path), source, account?.MaxBitRate ?? 0);

        return SubsonicResult.Ok("transcodeDecision", writer =>
        {
            writer.Attr("canDirectPlay", decision.CanDirectPlay);
            writer.Attr("canTranscode", decision.Transcode is not null);
            writer.Strings("transcodeReason", decision.Reasons);
            writer.Attr("errorReason", decision.ErrorReason);
            writer.Attr("transcodeParams", decision.Transcode is null ? null : TranscodeDecision.ParamsOf(decision.Transcode));
            writer.Child("sourceStream", stream => WriteSourceStream(stream, Path.GetExtension(path), source));

            if (decision.Transcode is { } transcode)
            {
                writer.Child("transcodeStream", stream => WriteTranscodeStream(stream, transcode, source));
            }
        });
    }

    private static async Task<IResult> GetTranscodeStream(
        HttpContext http,
        FfmpegTranscoder transcoder,
        FonotecaDbContext db,
        ILogger<FfmpegTranscoder> logger,
        CancellationToken cancellationToken)
    {
        if (!May(http, AccountRoles.Stream)) return NotAuthorized();
        if (Missing(http, "mediaId", "transcodeParams") is { } missing) return missing;
        if (!IsSong(http)) return NotASong();

        if (TranscodeDecision.FromParams(Text(http, "transcodeParams")) is not { } transcode)
        {
            return SubsonicResult.Error(10, "transcodeParams is not one this server gave.");
        }

        var path = await PathOfAsync(db, Text(http, "mediaId"), cancellationToken).ConfigureAwait(false);

        if (path is null || !AudioFormats.IsAudioFile(path)) return NotASong();

        var duration = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.Path == path)
            .Select(file => file.Quality!.Duration)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return await TranscodedAsync(http, transcoder, path, transcode, TimeOffset(http, "offset"), duration, logger, cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool IsSong(HttpContext http) =>
        Text(http, "mediaType") is null || string.Equals(Text(http, "mediaType"), "song", StringComparison.OrdinalIgnoreCase);

    private static SubsonicResult NotASong() => SubsonicResult.Error(70, "No such song.");

    /// <summary>The body as a profile, or null where it is not one or is larger than a profile should be.</summary>
    private static async Task<ClientProfile?> ReadClientInfoAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var buffer = new byte[ClientInfoLimitBytes + 1];
        var length = await http.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

        if (length > ClientInfoLimitBytes) return null;

        try
        {
            return JsonSerializer.Deserialize<ClientProfile>(buffer.AsSpan(0, length), ClientInfoJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void WriteSourceStream(ISubsonicWriter stream, string extension, AudioQuality? source)
    {
        stream.Attr("protocol", "http");
        stream.Attr("container", extension.TrimStart('.').ToLowerInvariant());
        stream.Attr("codec", source?.Codec);
        stream.Attr("audioChannels", source?.Channels);
        stream.Attr("audioBitrate", source?.BitrateBps);
        stream.Attr("audioSamplerate", source?.SampleRateHz);
        stream.Attr("audioBitdepth", source?.BitDepth);
    }

    private static void WriteTranscodeStream(ISubsonicWriter stream, Transcode transcode, AudioQuality? source)
    {
        stream.Attr("protocol", "http");
        stream.Attr("container", transcode.Codec switch { StreamCodec.Opus => "ogg", StreamCodec.Aac => "adts", _ => "mp3" });
        stream.Attr("codec", transcode.Name);
        stream.Attr("audioChannels", source?.Channels);
        stream.Attr("audioBitrate", transcode.KilobitsPerSecond * 1000L);
        stream.Attr("audioSamplerate", source?.SampleRateHz);
    }
}
