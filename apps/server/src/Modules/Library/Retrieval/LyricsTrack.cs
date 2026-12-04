namespace Fonoteca.Library.Retrieval;

/// <summary>
/// One set of a song's lyrics, as the file has them. A song may hold several: languages,
/// translations, pronunciations. It is timed where every line has a start.
/// </summary>
public sealed record LyricsTrack(IReadOnlyList<LyricsLine> Lines)
{
    /// <summary>An ISO 639 code, or null where the source states none.</summary>
    public string? Language { get; init; }

    public LyricsKind Kind { get; init; }

    /// <summary>Applies to every time: positive shows the words sooner, negative later.</summary>
    public TimeSpan Offset { get; init; }

    public string? DisplayArtist { get; init; }

    public string? DisplayTitle { get; init; }

    public IReadOnlyList<LyricsSinger> Singers { get; init; } = [];
}

public enum LyricsKind
{
    Main,
    Translation,
    Pronunciation,
}

/// <summary>Times are from the start of the song; null where the source states none.</summary>
public sealed record LyricsLine(string Text)
{
    public TimeSpan? Start { get; init; }

    public TimeSpan? End { get; init; }

    /// <summary>The line's words with their own times, one entry per singer who has them.</summary>
    public IReadOnlyList<LyricsVoice> Voices { get; init; } = [];
}

/// <summary><see cref="Text"/> is what this singer sings of the line.</summary>
public sealed record LyricsVoice(string Text, IReadOnlyList<LyricsWord> Words)
{
    public string? SingerId { get; init; }
}

/// <summary>A word or syllable: where it lies in its voice's text, in .NET characters.</summary>
public sealed record LyricsWord(int Position, int Length, TimeSpan Start)
{
    public TimeSpan? End { get; init; }
}

public sealed record LyricsSinger(string Id, LyricsSingerRole Role)
{
    public string? Name { get; init; }
}

public enum LyricsSingerRole
{
    Main,
    Voice,
    Background,
    Group,
}
