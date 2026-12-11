using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

internal static class SizeEstimate
{
    // FLAC packs CD-style PCM to about this share on music; a guess, only ever shown as "about".
    private const double LosslessShareOfPcm = 0.6;
    private const int StereoChannels = 2;
    private const int CdBitDepth = 16;
    private const double CdSampleRateHz = 44_100;

    /// <summary>
    /// From the tracks' lengths and the claimed quality, for a queued download to show before the
    /// provider has said how big its files are. Null where a length or a lossy bit rate is not known.
    /// </summary>
    public static long? Of(OfferedAlbum album, IReadOnlyCollection<string>? trackIds)
    {
        var tracks = album.Tracks.Where(track => trackIds is null ? track.Available : trackIds.Contains(track.Id)).ToList();
        if (tracks.Count == 0 || tracks.Any(track => track.DurationMs is null))
        {
            return null;
        }

        var bytesPerSecond = BytesPerSecond(album.Quality);
        return bytesPerSecond is null ? null : (long)(tracks.Sum(track => track.DurationMs!.Value) / 1000d * bytesPerSecond);
    }

    private static double? BytesPerSecond(OfferedQuality quality) =>
        quality.Lossless
            ? (quality.BitDepth ?? CdBitDepth) * (quality.SampleRateHz ?? CdSampleRateHz) * StereoChannels / 8 * LosslessShareOfPcm
            : quality.BitrateKbps is > 0 ? quality.BitrateKbps * 1000d / 8 : null;
}
