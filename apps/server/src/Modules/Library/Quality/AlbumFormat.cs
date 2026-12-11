using Fonoteca.Sdk.Audio;

namespace Fonoteca.Library.Quality;

/// <summary>Files sharing a codec, depth and rate; <paramref name="AverageBitRateKbps"/> is the mean of those that state one.</summary>
public sealed record FormatGroup(
    string? Codec,
    int? BitDepth,
    int? SamplingRate,
    double? AverageBitRateKbps,
    int Files);

/// <summary>What a set of files is, as one line and one class.</summary>
public sealed record AlbumFormatFacts(string Text, QualityClass Quality, int Files);

/// <summary>
/// The format of an album whose files differ. Lossless files are told apart by codec, depth and rate; lossy ones
/// by codec alone, at the mean bit rate, so a variable-rate album is one format. One format is
/// its own text, up to three are joined by <c>+</c> in order of how many files hold them (a codec
/// is not repeated after itself: <c>FLAC 24/96 + 16/44.1</c>), more are <c>Mixed</c>. The class is the
/// lowest of the files', since one lossy bonus track is what an upgrade list wants to show.
/// </summary>
public static class AlbumFormat
{
    private const int MostFormatsNamed = 3;
    public const string Mixed = "Mixed";

    public static AlbumFormatFacts? Of(IReadOnlyList<FormatGroup> groups)
    {
        var kinds = groups
            .Where(group => group.Files > 0)
            .GroupBy(KeyOf)
            .Select(Merge)
            .OrderByDescending(kind => kind.Files)
            .ThenBy(kind => kind.Text, StringComparer.Ordinal)
            .ToList();
        return kinds.Count == 0
            ? null
            : new AlbumFormatFacts(TextOf(kinds), kinds.Min(kind => kind.Quality), kinds.Sum(kind => kind.Files));
    }

    private static (string Codec, bool IsLossless, int? BitDepth, int? SamplingRate) KeyOf(FormatGroup group)
    {
        var isLossless = AudioQuality.IsLossless(group.Codec);
        var codec = AudioFormatText.CodecName(group.Codec, isLossless);
        return isLossless ? (codec, true, group.BitDepth, group.SamplingRate) : (codec, false, null, null);
    }

    private static Kind Merge(IGrouping<(string Codec, bool IsLossless, int? BitDepth, int? SamplingRate), FormatGroup> merged)
    {
        var (codec, isLossless, depth, rate) = merged.Key;
        var files = merged.Sum(group => group.Files);
        var rated = merged.Where(group => group.AverageBitRateKbps is not null).ToList();
        int? bitrate = isLossless || rated.Count == 0
            ? null
            : (int)Math.Round(rated.Sum(group => group.AverageBitRateKbps!.Value * group.Files) / rated.Sum(group => group.Files));
        var detail = AudioFormatText.Detail(isLossless, depth, rate, bitrate);
        return new Kind(
            codec,
            detail,
            files,
            AudioQuality.Classify(isLossless, depth, rate));
    }

    private static string TextOf(List<Kind> kinds)
    {
        if (kinds.Count > MostFormatsNamed)
        {
            return Mixed;
        }

        var parts = kinds.Select((kind, index) =>
            index > 0 && kinds[index - 1].Codec == kind.Codec && kind.Detail is not null ? kind.Detail : kind.Text);
        return string.Join(" + ", parts);
    }

    private sealed record Kind(string Codec, string? Detail, int Files, QualityClass Quality)
    {
        public string Text => Detail is null ? Codec : $"{Codec} {Detail}";
    }
}
