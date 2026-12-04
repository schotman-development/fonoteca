using Fonoteca.Library.Retrieval;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>The lyrics of <c>so-1</c>, as untidy as a tagged file can make them.</summary>
internal static class SampleLyrics
{
    public static readonly IReadOnlyList<LyricsTrack> Tracks =
    [
        // Two singers share the first line; its words overlap and only one states its end.
        new(
        [
            new("Second") { Start = Ms(5000), End = Ms(4000) },
            new("Oh\u0001 né echo")
            {
                Start = Ms(1000),
                End = Ms(3000),
                Voices =
                [
                    new("echo", [new(0, 4, Ms(2000))]) { SingerId = "back" },
                    new(
                        "Oh\u0001 né",
                        [new(4, 2, Ms(1500)), new(0, 2, Ms(1000)) { End = Ms(2500) }, new(9, 1, Ms(1))]),
                ],
            },
        ])
        {
            Language = "eng",
            Offset = Ms(-100),
            DisplayArtist = "The Beatles",
            Singers = [new("back", LyricsSingerRole.Background), new("unheard", LyricsSingerRole.Main)],
        },
        new([new("One") { Start = Ms(0) }, new("Two")]),
        new([new("Un") { Start = Ms(0), End = Ms(0) }]) { Language = "fra", Kind = LyricsKind.Translation },
    ];

    /// <summary>Of <c>so-odd</c>: one track for each thing that can be wrong with a part of one.</summary>
    public static readonly IReadOnlyList<LyricsTrack> Odd =
    [
        new([]),
        new([Sung("la", new LyricsVoice("la", [new(0, 2, Ms(0))])), new("untimed")]) { Language = "  " },
        // Halves of a surrogate pair, a word XML cannot write, and one that ends before it starts.
        new(
        [
            Sung(
                "\U0001F600a\u0001",
                new LyricsVoice(
                    "\U0001F600a\u0001",
                    [new(0, 1, Ms(0)), new(1, 1, Ms(0)), new(2, 1, Ms(10)) { End = Ms(5) }, new(3, 1, Ms(20)) { End = Ms(100) }])
                { SingerId = "nobody" }),
        ])
        { Language = "\u0001" },
        new([Sung("a b", Word("a", "x"), Word("b", "y"))])
        {
            Singers = [new("x", LyricsSingerRole.Main), new("x", LyricsSingerRole.Group), new("y", LyricsSingerRole.Main)],
        },
        new([Sung("a b", Word("a", null), Word("b", null))]),
        new([Sung("a b", Word("a", "main"), Word("b", null))]) { Singers = [new("main", LyricsSingerRole.Voice)] },
    ];

    private static LyricsLine Sung(string text, params LyricsVoice[] voices) =>
        new(text) { Start = Ms(0), Voices = voices };

    private static LyricsVoice Word(string text, string? singer) => new(text, [new(0, 1, Ms(0))]) { SingerId = singer };

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
