using System.Globalization;
using System.Text;

namespace Fonoteca.Library.Playlists;

/// <summary>
/// Extended M3U as players write it, plus a few comments of Fonoteca's own. Players ignore a comment
/// they do not know, so the file stays one any of them reads, and what another program adds is kept.
/// </summary>
internal static class PlaylistText
{
    private const string Header = "#EXTM3U";
    private const string Info = "#EXTINF:";
    private const string NameLine = "#PLAYLIST:";
    private const string CommentLine = "#FONOTECA-COMMENT:";
    private const string OwnerLine = "#FONOTECA-OWNER:";
    private const string PrivateLine = "#FONOTECA-PRIVATE";
    private const string SmartLine = "#FONOTECA-SMART:";
    private const string SongLine = "#FONOTECA-SONG:";
    private const string RecordingLine = "#FONOTECA-RECORDING:";
    private const string BillingSeparator = " - ";

    public static PlaylistDocument Parse(string text)
    {
        var document = new PlaylistDocument();
        var entries = new List<PlaylistEntry>();
        var pending = new PendingEntry();
        foreach (var raw in text.TrimStart('﻿').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line == Header)
            {
                continue;
            }

            if (!line.StartsWith('#'))
            {
                entries.Add(pending.Complete(line));
                pending = new PendingEntry();
            }
            else if (!pending.TryTake(line))
            {
                if (TryReadHeader(document, line, out var read))
                {
                    document = read;
                }
                else
                {
                    pending.Foreign.Add(line);
                }
            }
        }

        return document with { Entries = entries, Trailer = pending.Foreign };
    }

    public static string Render(PlaylistDocument document)
    {
        var text = new StringBuilder(Header).Append('\n');
        Append(text, NameLine, document.Name);
        Append(text, CommentLine, document.Comment);
        Append(text, OwnerLine, document.Owner);
        if (document.IsPrivate)
        {
            text.Append(PrivateLine).Append('\n');
        }

        Append(text, SmartLine, document.SmartRules);
        foreach (var entry in document.Entries)
        {
            foreach (var foreign in entry.Foreign)
            {
                text.Append(foreign).Append('\n');
            }

            if (entry.Title is not null || entry.Seconds is not null)
            {
                text.Append(Info)
                    .Append(entry.Seconds?.ToString(CultureInfo.InvariantCulture) ?? "-1")
                    .Append(',')
                    .Append(Billing(entry))
                    .Append('\n');
            }

            Append(text, SongLine, entry.SongId);
            Append(text, RecordingLine, entry.RecordingId);
            text.Append(OneLine(entry.Location)).Append('\n');
        }

        foreach (var trailing in document.Trailer)
        {
            text.Append(trailing).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>A path with a line break cannot be a line of the file: no reader could take it back.</summary>
    public static bool CanHold(string location) => location.AsSpan().IndexOfAny('\r', '\n') < 0;

    private static bool TryReadHeader(PlaylistDocument document, string line, out PlaylistDocument read)
    {
        read = document;
        if (line == PrivateLine)
        {
            read = document with { IsPrivate = true };
        }
        else if (Value(line, NameLine) is { } name)
        {
            read = document with { Name = name };
        }
        else if (Value(line, CommentLine) is { } comment)
        {
            read = document with { Comment = comment };
        }
        else if (Value(line, OwnerLine) is { } owner)
        {
            read = document with { Owner = owner };
        }
        else if (Value(line, SmartLine) is { } rules)
        {
            read = document with { SmartRules = rules };
        }

        return !ReferenceEquals(read, document);
    }

    private static string? Value(string line, string directive) =>
        line.StartsWith(directive, StringComparison.Ordinal) && line[directive.Length..].Trim() is { Length: > 0 } value
            ? value
            : null;

    private static void Append(StringBuilder text, string directive, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            text.Append(directive).Append(OneLine(value)).Append('\n');
        }
    }

    private static string OneLine(string value) => value.ReplaceLineEndings(" ");

    private static string Billing(PlaylistEntry entry) =>
        OneLine(entry.Artist is { Length: > 0 } artist ? artist + BillingSeparator + entry.Title : entry.Title ?? "");

    /// <summary>The comments seen since the last line, which belong to the next one.</summary>
    private sealed class PendingEntry
    {
        private string? _title;
        private string? _artist;
        private int? _seconds;
        private string? _songId;
        private string? _recordingId;

        public List<string> Foreign { get; } = [];

        public bool TryTake(string line)
        {
            if (line.StartsWith(Info, StringComparison.Ordinal))
            {
                ReadInfo(line[Info.Length..]);
                return true;
            }

            if (Value(line, SongLine) is { } songId)
            {
                _songId = songId;
                return true;
            }

            if (Value(line, RecordingLine) is { } recordingId)
            {
                _recordingId = recordingId;
                return true;
            }

            return false;
        }

        public PlaylistEntry Complete(string location) => new(location)
        {
            Title = _title,
            Artist = _artist,
            Seconds = _seconds,
            SongId = _songId,
            RecordingId = _recordingId,
            Foreign = Foreign,
        };

        // "123,Artist - Title", where some writers put attributes after the length.
        private void ReadInfo(string text)
        {
            var comma = text.IndexOf(',');
            var length = (comma < 0 ? text : text[..comma]).Split(' ', 2)[0];
            _seconds = int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ? seconds : null;
            var billing = comma < 0 ? "" : text[(comma + 1)..].Trim();
            var split = billing.IndexOf(BillingSeparator, StringComparison.Ordinal);
            (_artist, _title) = split > 0 && split + BillingSeparator.Length < billing.Length
                ? (billing[..split], billing[(split + BillingSeparator.Length)..])
                : (null, billing.Length == 0 ? null : billing);
        }
    }
}
