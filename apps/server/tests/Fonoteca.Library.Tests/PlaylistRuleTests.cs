using Fonoteca.Library.Browsing;
using Fonoteca.Library.Playlists;

namespace Fonoteca.Library.Tests;

public sealed class PlaylistRuleTests
{
    private static readonly PlaylistPlaces Places = new([new RootOptions { Id = 1, Name = "Music", Path = "/music" }, new RootOptions { Id = 2, Name = "More", Path = "/more" }]);

    [Fact]
    public void AFileIsReadAndWrittenBackWithEverythingItHeld()
    {
        const string text = "#EXTM3U\n#PLAYLIST:Soprano\n#FONOTECA-OWNER:ann\n#FONOTECA-PRIVATE\n#EXTALB:Believe\n#EXTINF:228,Katherine Jenkins - Adagio\n#FONOTECA-SONG:abc\n#FONOTECA-RECORDING:rec-1\n../A/B/01 Adagio.flac\nhttp://radio.example/stream\n#left over\n";

        var document = PlaylistText.Parse(text);

        Assert.Equal(("Soprano", "ann", true), (document.Name, document.Owner, document.IsPrivate));
        var first = document.Entries[0];
        Assert.Equal(("../A/B/01 Adagio.flac", "Adagio", "Katherine Jenkins", 228, "abc", "rec-1"), (first.Location, first.Title, first.Artist, first.Seconds, first.SongId, first.RecordingId));
        Assert.Equal(["#EXTALB:Believe"], first.Foreign);
        Assert.Equal(["#left over"], document.Trailer);
        Assert.Equal(text, PlaylistText.Render(document));
    }

    [Fact]
    public void AFileOfAnotherProgramHasNoHeaderOfOursAndIsPublicAndOwnerless()
    {
        var document = PlaylistText.Parse("﻿#EXTM3U\r\n#EXTINF:-1,Just A Title\r\n../x.mp3\r\n");

        Assert.Null(document.Owner);
        Assert.False(document.IsPrivate);
        var entry = Assert.Single(document.Entries);
        Assert.Equal(("Just A Title", null, null), (entry.Title, entry.Artist, entry.Seconds));
    }

    [Fact]
    public void ALineNamesAFileFromThePlaylistsFolderOrByAbsolutePathAndNothingElse()
    {
        Assert.Equal(new SongPlace(1, "A/B/01.flac"), Places.Resolve("../A/B/01.flac"));
        Assert.Equal(new SongPlace(2, "X/y.flac"), Places.Resolve("/more/X/y.flac"));
        Assert.Equal(new SongPlace(2, "X/y.flac"), Places.Resolve("../../more/X/y.flac"));
        Assert.Equal(new SongPlace(1, "A/01.flac"), Places.Resolve("..\\A\\01.flac"));
        Assert.Null(Places.Resolve("http://radio.example/stream"));
        Assert.Null(Places.Resolve("../../etc/passwd"));
        Assert.Null(Places.Resolve("/etc/passwd"));
        Assert.Equal("../A/B/01.flac", Places.Locate(new SongPlace(1, "A/B/01.flac")));
        Assert.Equal("../../more/X/y.flac", Places.Locate(new SongPlace(2, "X/y.flac")));
    }

    [Fact]
    public void RulesAreRefusedWhereTheLibraryCannotRunThem()
    {
        SmartRules With(SmartCondition condition, string order = SmartOrders.Title, int? limit = null) =>
            new(new SmartGroup(SmartMatch.All, [condition], []), order, limit, 1);

        Assert.Null(SmartRulesCheck.Problem(With(new("genre", "isAnyOf", ["Jazz"]))));
        Assert.Null(SmartRulesCheck.Problem(With(new("samplingRate", "atLeast", ["96000"]), SmartOrders.Random, 50)));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("mood", "is", ["calm"]))));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("year", "contains", ["19"]))));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("year", "is", ["nineteen"]))));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("genre", "isAnyOf", []))));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("title", "is", ["a", "b"]))));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("title", "is", ["a"]), "loudest")));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("title", "is", ["a"]), limit: 0)));
        Assert.NotNull(SmartRulesCheck.Problem(With(new("title", "is", [new string('x', 201)]))));
        Assert.NotNull(SmartRulesCheck.Problem(null));
    }

    [Fact]
    public void GroupsGoNoDeeperThanTheLimit()
    {
        var group = new SmartGroup(SmartMatch.All, [], []);
        for (var depth = 0; depth < SmartRulesCheck.MostDepth; depth++)
        {
            group = new SmartGroup(SmartMatch.Any, [], [group]);
        }

        Assert.NotNull(SmartRulesCheck.Problem(new SmartRules(group, SmartOrders.Title, null, 0)));
    }

    [Fact]
    public void ARecordingTwiceIsARepeatButTwoSingersOfOneTitleAreNot()
    {
        PlaylistLine Line(string key, string title, string artist, string? recording) =>
            new(key, key, title, artist, 1, Song(key, title, artist, recording));

        var lines = new[]
        {
            Line("a", "Carrickfergus", "Church", "rec-1"),
            Line("b", "Carrickfergus", "Jenkins", "rec-2"),
            Line("c", "Carrickfergus (live)", "Church", "rec-1"),
            Line("d", "Ave Maria", "Westenra", null),
            Line("e", "AVE MARIA", "westenra", null),
        };

        var repeats = PlaylistDuplicates.In(lines);

        Assert.Equal([[0, 2], [3, 4]], repeats.Select(repeat => repeat.Positions));
    }

    private static Song Song(string id, string title, string artist, string? recording) => new()
    {
        Id = id,
        Title = title,
        Artist = artist,
        Added = DateTimeOffset.UnixEpoch,
        Path = id,
        Size = 1,
        Suffix = "flac",
        ContentType = "audio/flac",
        MusicBrainzId = recording,
    };
}
