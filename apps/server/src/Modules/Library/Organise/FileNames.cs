using System.Text;

namespace Fonoteca.Library.Organise;

/// <summary>What a file or folder may be called, whoever chose the name.</summary>
internal static class FileNames
{
    private const string UploadFallback = "upload";
    private const int MostBytes = 200;
    private const int MostBytesOnDisk = 255;
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>Why a person's chosen name is not one, or null where it is. Hidden names are refused: the scan passes them over.</summary>
    public static string? Refusal(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "A name is needed"
        : name is "." or ".." || name.StartsWith('.') ? "A name cannot be dots or start with one"
        : name.Any(character => character is '/' or '\\' || char.IsControl(character)) ? "A name has no slash and no control characters"
        : Encoding.UTF8.GetByteCount(name) > MostBytesOnDisk ? $"A name is at most {MostBytesOnDisk} bytes"
        : name != name.Trim() || name.EndsWith('.') ? "A name does not end in a dot or a space"
        : null;

    /// <summary>
    /// The name a browser gave an upload, made fit for the disk: the last segment only, nothing a Windows
    /// share forbids, no leading dot, and at most 200 bytes with the extension kept.
    /// </summary>
    public static string Sanitised(string? name)
    {
        var segment = (name ?? "")[((name ?? "").LastIndexOfAny(['/', '\\']) + 1)..];
        var cleaned = new StringBuilder();
        foreach (var rune in segment.EnumerateRunes().Where(rune => !Rune.IsControl(rune)))
        {
            cleaned.Append(rune.Value <= char.MaxValue && Forbidden.Contains((char)rune.Value) ? "_" : rune.ToString());
        }

        var text = cleaned.ToString().Trim().TrimStart('.').TrimEnd('.', ' ');
        if (text.Length == 0)
        {
            return UploadFallback;
        }

        var extension = Path.GetExtension(text);
        var stem = Path.GetFileNameWithoutExtension(text);
        return stem.Length == 0 ? text : Clamp(stem, MostBytes - Encoding.UTF8.GetByteCount(extension)) + extension;
    }

    private static string Clamp(string text, int bytes)
    {
        var kept = new StringBuilder();
        var used = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            used += rune.Utf8SequenceLength;
            if (used > bytes)
            {
                break;
            }

            kept.Append(rune.ToString());
        }

        return kept.ToString();
    }
}
