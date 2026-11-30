using System.Text;

namespace Fonoteca.Provider.Torrent;

/// <summary>
/// Reads the file list out of a <c>.torrent</c> file: bencode, nothing else.
/// </summary>
/// <remarks>
/// A torrent file is hostile input from whoever made it, so nesting is bounded,
/// every length is checked against what is left, and anything wrong is "no
/// list" rather than an exception.
/// </remarks>
internal static class Bencode
{
    private const int DeepestNesting = 16;

    // 1 TiB: past any album, and well short of where sums of lengths overflow.
    private const long LargestFile = 1L << 40;

    /// <summary>The info hash a client would give this file: SHA-1 of the bencoded <c>info</c> dictionary as stored, or null.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "BitTorrent names a torrent by the SHA-1 of its info dictionary; it is an identity here, not a security check.")]
    public static string? InfoHash(byte[] torrent)
    {
        try
        {
            var position = 0;

            if (Peek(torrent, position) != 'd') return null;

            position++;

            while (Peek(torrent, position) != 'e')
            {
                if (Read(torrent, ref position, 1) is not byte[] key) return null;

                var start = position;

                Read(torrent, ref position, 1);

                if (Encoding.UTF8.GetString(key) == "info")
                {
                    return Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(torrent.AsSpan(start, position - start)));
                }
            }

            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static IReadOnlyList<TorrentFile>? Files(byte[] torrent)
    {
        try
        {
            var position = 0;

            if (Read(torrent, ref position, 0) is not Dictionary<string, object> root
                || !root.TryGetValue("info", out var infoValue)
                || infoValue is not Dictionary<string, object> info
                || Name(info) is not { } name)
            {
                return null;
            }

            if (info.TryGetValue("length", out var single) && single is long length and >= 0 and <= LargestFile)
            {
                return [new TorrentFile(name, length)];
            }

            if (!info.TryGetValue("files", out var filesValue) || filesValue is not List<object> entries) return null;

            var files = new List<TorrentFile>();

            foreach (var entry in entries)
            {
                if (entry is not Dictionary<string, object> file
                    || file.GetValueOrDefault("length") is not long size
                    || size is < 0 or > LargestFile
                    || file.GetValueOrDefault("path") is not List<object> parts
                    || parts.Count == 0
                    || parts.Any(part => part is not byte[] bytes || bytes.Length == 0))
                {
                    return null;
                }

                var path = string.Join('/', parts.Select(part => Encoding.UTF8.GetString((byte[])part)));

                files.Add(new TorrentFile($"{name}/{path}", size));
            }

            return files;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? Name(Dictionary<string, object> info) =>
        info.GetValueOrDefault("name") is byte[] bytes && bytes.Length > 0 ? Encoding.UTF8.GetString(bytes) : null;

    private static object Read(byte[] data, ref int position, int depth)
    {
        if (depth > DeepestNesting) throw new FormatException("Nested too deep.");

        if (position >= data.Length) throw new FormatException("Ends early.");

        var lead = (char)data[position];

        if (lead == 'i')
        {
            position++;

            return Number(data, ref position, 'e');
        }

        if (lead == 'l')
        {
            position++;

            var list = new List<object>();

            while (Peek(data, position) != 'e') list.Add(Read(data, ref position, depth + 1));

            position++;

            return list;
        }

        if (lead == 'd')
        {
            position++;

            var dictionary = new Dictionary<string, object>(StringComparer.Ordinal);

            while (Peek(data, position) != 'e')
            {
                if (Read(data, ref position, depth + 1) is not byte[] key) throw new FormatException("Key is not a string.");

                // Two readers of one dictionary must not disagree about which duplicate counts.
                if (!dictionary.TryAdd(Encoding.UTF8.GetString(key), Read(data, ref position, depth + 1))) throw new FormatException("Repeated key.");
            }

            position++;

            return dictionary;
        }

        var size = Number(data, ref position, ':');

        if (size < 0 || size > data.Length - position) throw new FormatException("String runs past the end.");

        var bytes = data.AsSpan(position, (int)size).ToArray();

        position += (int)size;

        return bytes;
    }

    private static char Peek(byte[] data, int position) =>
        position < data.Length ? (char)data[position] : throw new FormatException("Ends early.");

    private static long Number(byte[] data, ref int position, char terminator)
    {
        var start = position;

        while (position < data.Length && data[position] != terminator)
        {
            if (position - start > 18) throw new FormatException("Number too long.");

            position++;
        }

        if (position >= data.Length || position == start) throw new FormatException("Bad number.");

        var text = Encoding.ASCII.GetString(data, start, position - start);

        position++;

        return long.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException("Bad number.");
    }
}
