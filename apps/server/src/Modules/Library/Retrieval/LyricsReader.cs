using System.Globalization;
using System.Text.RegularExpressions;
using ATL;

namespace Fonoteca.Library.Retrieval;

/// <summary>
/// A song's lyrics: those in its tags, else those in the <c>.lrc</c> file of its name. The tags'
/// text is read as ffprobe gives it, whole; ATL's reading, which drops an offset and blank lines,
/// is only for what ffprobe does not show, such as timed ID3 frames.
/// </summary>
internal static partial class LyricsReader
{
    private const long LargestFileBytes = 1024 * 1024;

    public static IReadOnlyList<LyricsTrack> Read(string songPath, IReadOnlyDictionary<string, string> tags)
    {
        var written = tags
            .Where(tag => tag.Key.StartsWith("lyrics", StringComparison.OrdinalIgnoreCase)
                || tag.Key.StartsWith("unsyncedlyrics", StringComparison.OrdinalIgnoreCase))
            .Select(tag => Parse(tag.Value) is { } read ? read with { Language = LanguageOf(tag.Key) } : null)
            .OfType<LyricsTrack>()
            .ToList();
        if (written.Count > 0)
        {
            return written;
        }

        var tagged = (new Track(songPath).Lyrics ?? [])
            .Select(FromTag)
            .OfType<LyricsTrack>()
            .ToList();
        if (tagged.Count > 0)
        {
            return tagged;
        }

        var beside = new FileInfo(Path.ChangeExtension(songPath, ".lrc"));
        return beside.Exists && beside.Length <= LargestFileBytes && Parse(File.ReadAllText(beside.FullName)) is { } read
            ? [read]
            : [];
    }

    /// <summary>LRC, or plain text where no line has a time; null where there are no words.</summary>
    public static LyricsTrack? Parse(string text)
    {
        var timed = new List<LyricsLine>();
        var plain = new List<LyricsLine>();
        var offset = TimeSpan.Zero;
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var rest = line.TrimStart('﻿');
            var starts = new List<TimeSpan>();
            while (TimeStamp().Match(rest) is { Success: true } stamp)
            {
                starts.Add(TimeSpan.FromSeconds(
                    (60 * int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture))
                    + double.Parse(stamp.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture)));
                rest = rest[stamp.Length..];
            }

            if (starts.Count > 0)
            {
                timed.AddRange(starts.Select(start => new LyricsLine(rest.Trim()) { Start = start }));
            }
            else if (InfoTag().Match(rest) is { Success: true } info)
            {
                if (info.Groups[1].Value == "offset"
                    && int.TryParse(info.Groups[2].Value, CultureInfo.InvariantCulture, out var milliseconds))
                {
                    offset = TimeSpan.FromMilliseconds(milliseconds);
                }
            }
            else
            {
                plain.Add(new LyricsLine(rest.TrimEnd()));
            }
        }

        if (timed.Count > 0)
        {
            return new LyricsTrack(timed.OrderBy(line => line.Start).ToList()) { Offset = offset };
        }

        return plain.Any(line => line.Text.Length > 0) ? new LyricsTrack(plain) : null;
    }

    /// <summary>ffprobe names an ID3 frame's language after a dash, as in "lyrics-eng".</summary>
    private static string? LanguageOf(string key) =>
        key.IndexOf('-', StringComparison.Ordinal) is var dash and >= 0 ? Language(key[(dash + 1)..]) : null;

    private static string? Language(string? code) =>
        code is { Length: > 0 } && !code.Equals("xxx", StringComparison.OrdinalIgnoreCase) ? code : null;

    private static LyricsTrack? FromTag(LyricsInfo lyrics)
    {
        var language = Language(lyrics.LanguageCode);
        if (lyrics.SynchronizedLyrics is { Count: > 0 } phrases)
        {
            return new LyricsTrack(phrases
                .Select(phrase => new LyricsLine(phrase.Text.Trim())
                {
                    Start = TimeSpan.FromMilliseconds(phrase.TimestampStart),
                })
                .ToList())
            {
                Language = language,
            };
        }

        return Parse(lyrics.UnsynchronizedLyrics ?? "") is { } parsed ? parsed with { Language = language } : null;
    }

    [GeneratedRegex(@"^\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]", RegexOptions.CultureInvariant)]
    private static partial Regex TimeStamp();

    [GeneratedRegex(@"^\[([a-z]+):\s*(.*?)\]\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex InfoTag();
}
