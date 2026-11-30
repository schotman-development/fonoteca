using System.Globalization;
using System.Text.RegularExpressions;
using Fonoteca.Download.Contract;

namespace Fonoteca.Provider.Torrent;

/// <summary>What a release's name claims: who, which album, when, and in what format.</summary>
/// <remarks>
/// A torrent's name is a person's typing, so every part is a claim and any may be
/// missing. This is why the provider says it does not describe albums: the
/// passes decide what the files are once they land.
/// </remarks>
internal sealed partial record ReleaseName(string? Artist, string Album, int? Year, OfferedQualityBody Quality)
{
    private const int ShortestAlbum = 1;

    // Format words only: a bracket holding "Deluxe Edition" is part of the title.
    private static readonly Regex FormatWord = FormatWordPattern();
    private static readonly Regex Brackets = BracketsPattern();
    private static readonly Regex YearInBrackets = YearInBracketsPattern();
    private static readonly Regex YearAnywhere = YearAnywherePattern();
    private static readonly Regex YearOnly = YearOnlyPattern();

    public static ReleaseName Parse(string name)
    {
        var text = name.Replace('_', ' ').Trim();
        var year = YearOf(text);
        var quality = QualityOf(text);

        var withoutBrackets = Brackets.Replace(text, " ");
        var withoutFormats = Regex.Replace(withoutBrackets, @"\(([^)]*)\)", match =>
            FormatWord.IsMatch(match.Groups[1].Value) || YearInBrackets.IsMatch(match.Value) ? " " : match.Value);
        var cleaned = Regex.Replace(withoutFormats, @"\s+", " ").Trim(' ', '-', '.');

        var split = cleaned.IndexOf(" - ", StringComparison.Ordinal);
        var artist = split > 0 ? cleaned[..split].Trim() : null;
        var album = split > 0 ? cleaned[(split + 3)..].Trim() : cleaned;

        album = WithoutTail(album);

        return new ReleaseName(artist, album.Length >= ShortestAlbum ? album : name.Trim(), year, quality);
    }

    /// <summary>"Album - 2015 - FLAC": what follows the album after more dashes is a year or a format, not the title.</summary>
    private static string WithoutTail(string album)
    {
        var parts = album.Split(" - ").ToList();

        while (parts.Count > 1 && (YearOnly.IsMatch(parts[^1].Trim()) || FormatWord.IsMatch(parts[^1]))) parts.RemoveAt(parts.Count - 1);

        return string.Join(" - ", parts).Trim();
    }

    private static int? YearOf(string text)
    {
        var match = YearInBrackets.Match(text);

        if (!match.Success) match = YearAnywhere.Matches(text).LastOrDefault() ?? Match.Empty;

        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static OfferedQualityBody QualityOf(string text)
    {
        var bitDepth = Regex.Match(text, @"\b(16|24|32)\s*-?\s*bit\b", RegexOptions.IgnoreCase);
        var rate = Regex.Match(text, @"\b(44\.1|48|88\.2|96|176\.4|192)\s*k\s*hz\b", RegexOptions.IgnoreCase);

        if (Regex.IsMatch(text, @"\b(flac|alac|ape|wavpack|lossless|sacd|dsd\d*|wav)\b", RegexOptions.IgnoreCase))
        {
            return new OfferedQualityBody(
                Lossless: true,
                BitDepth: bitDepth.Success ? int.Parse(bitDepth.Groups[1].Value, CultureInfo.InvariantCulture) : null,
                SampleRateHz: rate.Success ? double.Parse(rate.Groups[1].Value, CultureInfo.InvariantCulture) * 1000 : null,
                Codec: "flac");
        }

        // Anything not named lossless is claimed lossy, which can never replace a lossless album.
        var codec = Regex.IsMatch(text, @"\bmp3\b", RegexOptions.IgnoreCase) ? "mp3" : null;

        return new OfferedQualityBody(Lossless: false, Codec: codec, BitrateKbps: BitrateOf(text));
    }

    private static int? BitrateOf(string text)
    {
        if (Regex.Match(text, @"\b(320|256|192|128)\s*(?:kbps|k)?\b", RegexOptions.IgnoreCase) is { Success: true } rate)
        {
            return int.Parse(rate.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        // LAME's variable-bitrate presets, at their nominal average.
        if (Regex.IsMatch(text, @"\bV0\b", RegexOptions.IgnoreCase)) return 245;

        return Regex.IsMatch(text, @"\bV2\b", RegexOptions.IgnoreCase) ? 190 : null;
    }

    [GeneratedRegex(@"\b(flac|mp3|aac|alac|ape|wav|lossless|vinyl|cd|web|sacd|dsd\d*|\d+\s*-?\s*bit|\d+(\.\d+)?\s*k\s*hz|\d+\s*kbps|v0|v2|remaster(ed)?|rip)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FormatWordPattern();

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex BracketsPattern();

    [GeneratedRegex(@"[\(\[\{]\s*((?:19|20)\d{2})\s*[\)\]\}]")]
    private static partial Regex YearInBracketsPattern();

    [GeneratedRegex(@"^(?:19|20)\d{2}\z")]
    private static partial Regex YearOnlyPattern();

    [GeneratedRegex(@"\b((?:19|20)\d{2})\b")]
    private static partial Regex YearAnywherePattern();
}
