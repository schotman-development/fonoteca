using System.Text;
using Fonoteca.Library.Retrieval;
using Fonoteca.OpenSubsonic.Lyrics;
using Fonoteca.OpenSubsonic.Protocol;

namespace Fonoteca.OpenSubsonic.Retrieval;

/// <summary>
/// The <c>songLyrics</c> form of the library's lyrics. The library hands over what a file says,
/// so everything the spec demands of a response is made true here.
/// </summary>
internal static class StructuredLyricsBuilder
{
    private const string UnknownLanguage = "und";
    private const string MainRole = "main";

    public static LyricsList Build(IReadOnlyList<LyricsTrack> tracks, bool isEnhanced)
    {
        var served = tracks
            .Where(track => track.Lines.Count > 0 && (isEnhanced || track.Kind == LyricsKind.Main))
            .Select(track => Structured(track, isEnhanced))
            .ToList();
        return new LyricsList { StructuredLyrics = served.Count > 0 ? served : null };
    }

    private static StructuredLyrics Structured(LyricsTrack track, bool isEnhanced)
    {
        var isSynced = track.Lines.All(line => line.Start is not null);
        var lines = isSynced ? track.Lines.OrderBy(line => line.Start).ToList() : track.Lines;
        var cueLines = isEnhanced && isSynced ? CueLines(lines) : [];
        var agents = Attribute(cueLines, track.Singers);
        var language = XmlEncoding.Writable(track.Language ?? string.Empty);

        return new StructuredLyrics
        {
            Lang = string.IsNullOrWhiteSpace(language) ? UnknownLanguage : language,
            Synced = isSynced,
            Line = lines.Select(line => Line(line, isSynced, isEnhanced)).ToList(),
            DisplayArtist = track.DisplayArtist,
            DisplayTitle = track.DisplayTitle,
            Offset = track.Offset == TimeSpan.Zero ? null : Milliseconds(track.Offset),
            Kind = isEnhanced ? KindName(track.Kind) : null,
            Agents = agents,
            CueLine = cueLines.Count > 0 ? cueLines : null,
        };
    }

    private static LyricLine Line(LyricsLine line, bool isSynced, bool isEnhanced) => new()
    {
        Value = line.Text,
        Start = isSynced ? Milliseconds(line.Start!.Value) : null,
        End = isSynced && isEnhanced ? EndOf(line) : null,
    };

    private static long? EndOf(LyricsLine line) =>
        line.End is { } end && end >= line.Start ? Milliseconds(end) : null;

    // Each still names the singer the source gave; Attribute settles that against the agents.
    private static List<CueLine> CueLines(IReadOnlyList<LyricsLine> lines) =>
        lines
            .SelectMany((line, index) => line.Voices.Select(voice => CueLineOf(line, index, voice)))
            .Where(cueLine => cueLine.Cue.Count > 0)
            .ToList();

    private static CueLine CueLineOf(LyricsLine line, int index, LyricsVoice voice) => new()
    {
        Index = index,
        Start = Milliseconds(line.Start!.Value),
        End = EndOf(line),
        // Cleaned before the bytes are counted, so JSON and XML carry the string the offsets are in.
        Value = XmlEncoding.Writable(voice.Text),
        AgentId = voice.SingerId is { } singer ? XmlEncoding.Writable(singer) : null,
        Cue = Cues(voice, EndOf(line)),
    };

    // Sorted, none running into the next, and an end on every one or on none.
    private static List<LyricCue> Cues(LyricsVoice voice, long? lineEnd)
    {
        // A word of characters nobody can write has no bytes to point at, and counts for nothing.
        var words = voice.Words
            .Where(word => LiesIn(voice.Text, word) && XmlEncoding.Writable(voice.Text.Substring(word.Position, word.Length)).Length > 0)
            .OrderBy(word => word.Start)
            .ToList();
        var hasEnds = words.Any(word => word.End is not null);

        return words.Select((word, position) =>
        {
            var start = Milliseconds(word.Start);
            long? next = position + 1 < words.Count ? Milliseconds(words[position + 1].Start) : null;
            var end = word.End is { } given ? Milliseconds(given) : next ?? lineEnd ?? start;
            var value = XmlEncoding.Writable(voice.Text.Substring(word.Position, word.Length));
            var byteStart = Encoding.UTF8.GetByteCount(XmlEncoding.Writable(voice.Text[..word.Position]));
            return new LyricCue
            {
                Value = value,
                Start = start,
                End = hasEnds ? Math.Max(start, Math.Min(end, next ?? end)) : null,
                ByteStart = byteStart,
                ByteEnd = byteStart + Encoding.UTF8.GetByteCount(value) - 1,
            };
        }).ToList();
    }

    // Inside the text, and cutting no surrogate pair in two.
    private static bool LiesIn(string text, LyricsWord word) =>
        word.Position >= 0
        && word.Position < text.Length
        && word.Length > 0
        && word.Length <= text.Length - word.Position
        && !char.IsLowSurrogate(text[word.Position])
        && (word.Position + word.Length == text.Length || !char.IsLowSurrogate(text[word.Position + word.Length]));

    // No agents where nobody is named and no line is shared. Otherwise every cue line names one,
    // exactly one of them is the main one, and its cue line leads those of the same line.
    private static List<LyricAgent>? Attribute(List<CueLine> cueLines, IReadOnlyList<LyricsSinger> singers)
    {
        // Ids as XML can write them, or two that differ only in what it drops would become one.
        var declared = singers
            .Select(singer => singer with { Id = XmlEncoding.Writable(singer.Id) })
            .Where(singer => singer.Id.Length > 0)
            .DistinctBy(singer => singer.Id)
            .ToList();
        var sung = cueLines.Select(cueLine => cueLine.AgentId).ToHashSet();
        var agents = declared
            .Where(singer => sung.Contains(singer.Id))
            .Select(singer => new LyricAgent { Id = singer.Id, Role = RoleName(singer.Role), Name = singer.Name })
            .ToList();
        var isShared = cueLines.DistinctBy(cueLine => cueLine.Index).Count() < cueLines.Count;
        if (agents.Count == 0 && !isShared)
        {
            for (var position = 0; position < cueLines.Count; position++)
            {
                cueLines[position] = cueLines[position] with { AgentId = null };
            }

            return null;
        }

        var main = MainAgent(agents, declared, cueLines);
        var known = agents.Select(agent => agent.Id).ToHashSet();
        var ordered = cueLines
            .Select(cueLine => cueLine.AgentId is { } id && known.Contains(id) ? cueLine : cueLine with { AgentId = main })
            .OrderBy(cueLine => cueLine.Index)
            .ThenBy(cueLine => cueLine.AgentId != main)
            .ToList();
        cueLines.Clear();
        cueLines.AddRange(ordered);

        return agents
            .Select(agent => agent.Id == main ? agent with { Role = MainRole }
                : agent.Role == MainRole ? agent with { Role = RoleName(LyricsSingerRole.Voice) }
                : agent)
            .ToList();
    }

    // The first singer the source calls main. Failing that, words with no singer get one made
    // for them, and where every word has one the first singer leads.
    private static string MainAgent(List<LyricAgent> agents, List<LyricsSinger> declared, List<CueLine> cueLines)
    {
        if (agents.Find(agent => agent.Role == MainRole) is { } stated)
        {
            return stated.Id;
        }

        var known = agents.Select(agent => agent.Id).ToHashSet();
        if (cueLines.All(cueLine => cueLine.AgentId is { } id && known.Contains(id)))
        {
            return agents[0].Id;
        }

        var made = MainRole;
        while (declared.Any(singer => singer.Id == made))
        {
            made += "_";
        }

        agents.Insert(0, new LyricAgent { Id = made, Role = MainRole });
        return made;
    }

    private static string KindName(LyricsKind kind) => kind switch
    {
        LyricsKind.Translation => "translation",
        LyricsKind.Pronunciation => "pronunciation",
        _ => "main",
    };

    private static string RoleName(LyricsSingerRole role) => role switch
    {
        LyricsSingerRole.Voice => "voice",
        LyricsSingerRole.Background => "bg",
        LyricsSingerRole.Group => "group",
        _ => MainRole,
    };

    private static long Milliseconds(TimeSpan time) => (long)time.TotalMilliseconds;
}
