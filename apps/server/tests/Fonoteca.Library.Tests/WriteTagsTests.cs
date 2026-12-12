using System.Security.Cryptography;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality.Analysis;
using Fonoteca.Library.Writing;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class WriteTagsTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<TestLibrary> AnalysedAsync(Postgres postgres, string extension = "flac", int songs = 2)
    {
        var library = await TestLibrary.CreateAsync(postgres);
        for (var number = 1; number <= songs; number++)
        {
            library.Add(1, $"Hurt/0{number} song.{extension}", 300 + number * 10, $"title=Song {number}", "album=Hurt", "artist=Them", $"track={number}");
        }

        await library.ScanAsync();
        await ((IPassRunner)library.Get<LibraryAnalysis>()).RunAsync(Cancel);
        return library;
    }

    private static Task WriteTagsAsync(TestLibrary library) =>
        ((IPassRunner)library.Get<LibraryTagWrite>()).RunAsync(Cancel);

    private static async Task<T> InContextAsync<T>(TestLibrary library, Func<LibraryDbContext, Task<T>> read)
    {
        await using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return await read(context);
    }

    private static string Path1(TestLibrary library, string path) => Path.Combine(library.Root(1), path);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Theory]
    [InlineData("flac")]
    [InlineData("mp3")]
    [InlineData("m4a")]
    public async Task EveryAnalysedFileGetsItsReplayGainAndTheRowsKeepUpWithTheNewBytes(string extension)
    {
        await using var library = await AnalysedAsync(postgres, extension);
        var path = Path1(library, $"Hurt/01 song.{extension}");
        var hashBefore = Hash(path);

        await WriteTagsAsync(library);

        var tags = AtlTags.Read(path);
        Assert.Matches(@"^-?\d+\.\d\d dB$", Assert.Single(tags.Get(TagField.ReplayGainTrackGain)));
        Assert.Matches(@"^\d\.\d{6}$", Assert.Single(tags.Get(TagField.ReplayGainTrackPeak)));
        Assert.NotEqual(hashBefore, Hash(path));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, ".fonoteca-*"));

        // Rule 2: the rows say what the disk says, so the scan reads nothing again and the analysis stays fresh.
        var songs = await InContextAsync(library, context => context.Songs.AsNoTracking().ToListAsync(Cancel));
        var rows = await InContextAsync(library, context => context.Analysis.AsNoTracking().ToListAsync(Cancel));
        foreach (var song in songs)
        {
            var info = new FileInfo(Path.Combine(library.Root(1), song.Path));
            Assert.Equal(info.Length, song.Size);
            var measured = Assert.Single(rows, row => row.SongKey == song.Key);
            Assert.Equal((song.Size, song.Modified), (measured.Size, measured.Modified));
        }

        var measuredAt = rows.ToDictionary(row => row.SongKey, row => row.MeasuredUtc);
        library.Options.FfmpegPath = "ffmpeg-that-is-not-installed";
        await library.ScanAsync();
        await ((IPassRunner)library.Get<LibraryAnalysis>()).RunAsync(Cancel);
        var after = await InContextAsync(library, context => context.Analysis.AsNoTracking().ToListAsync(Cancel));
        Assert.Equal(measuredAt, after.ToDictionary(row => row.SongKey, row => row.MeasuredUtc));
    }

    [Fact]
    public async Task AFileSayingItAlreadyIsNotWrittenAgainAndTheJournalHasOneEntryPerFolderRun()
    {
        await using var library = await AnalysedAsync(postgres);

        await WriteTagsAsync(library);
        var written = Hash(Path1(library, "Hurt/01 song.flac"));
        await WriteTagsAsync(library);

        Assert.Equal(written, Hash(Path1(library, "Hurt/01 song.flac")));
        var entry = Assert.Single(await InContextAsync(library, context => context.Journal.AsNoTracking().ToListAsync(Cancel)));
        Assert.Equal((JournalKind.TagsWritten, false, 2), (entry.Kind, entry.IsDryRun, entry.SongIds.Length));
        Assert.Contains(library.Told, told => told.Source == "Library.WriteTags");
    }

    [Fact]
    public async Task WithWritesOffTheRunIsADryRunThatChangesNoFileAndNoRow()
    {
        await using var library = await AnalysedAsync(postgres);
        library.FileWritesAllowed = false;
        var paths = new[] { Path1(library, "Hurt/01 song.flac"), Path1(library, "Hurt/02 song.flac") };
        var hashes = paths.Select(Hash).ToArray();
        var stamps = paths.Select(File.GetLastWriteTimeUtc).ToArray();
        var songsBefore = await InContextAsync(library, context => context.Songs.AsNoTracking().Select(song => new { song.Key, song.Size, song.Modified }).ToListAsync(Cancel));

        await WriteTagsAsync(library);

        Assert.Equal(hashes, paths.Select(Hash));
        Assert.Equal(stamps, paths.Select(File.GetLastWriteTimeUtc));
        Assert.Equal(songsBefore, await InContextAsync(library, context => context.Songs.AsNoTracking().Select(song => new { song.Key, song.Size, song.Modified }).ToListAsync(Cancel)));
        var entry = Assert.Single(await InContextAsync(library, context => context.Journal.AsNoTracking().ToListAsync(Cancel)));
        Assert.True(entry.IsDryRun);
        Assert.Contains(library.Told, told => told.Source == "Library.WriteTags" && told.Sentence.StartsWith("Writes are off", StringComparison.Ordinal));
        Assert.All(paths, path => Assert.Empty(AtlTags.Read(path).Get(TagField.ReplayGainTrackGain)));
    }

    [Fact]
    public async Task AFileThatCannotBeWrittenIsRefusedAloneAndLeftAsItWas()
    {
        await using var library = await AnalysedAsync(postgres, songs: 3);
        var broken = Path1(library, "Hurt/02 song.flac");
        var stamp = File.GetLastWriteTimeUtc(broken);
        var size = new FileInfo(broken).Length;
        File.WriteAllBytes(broken, new byte[size]);
        File.SetLastWriteTimeUtc(broken, stamp);
        var garbage = Hash(broken);

        await WriteTagsAsync(library);

        Assert.Equal(garbage, Hash(broken));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(broken)!, ".fonoteca-*"));
        Assert.NotEmpty(AtlTags.Read(Path1(library, "Hurt/01 song.flac")).Get(TagField.ReplayGainTrackGain));
        Assert.NotEmpty(AtlTags.Read(Path1(library, "Hurt/03 song.flac")).Get(TagField.ReplayGainTrackGain));
        var entry = Assert.Single(await InContextAsync(library, context => context.Journal.AsNoTracking().ToListAsync(Cancel)));
        Assert.Equal(2, entry.SongIds.Length);
        Assert.Contains(library.Told, told => told.Source == "Library.WriteTags" && told.Sentence.Contains("1 refused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFileTheIndexHoldsOtherwiseThanItIsOnDiskIsNotWritten()
    {
        await using var library = await AnalysedAsync(postgres, songs: 1);
        var path = Path1(library, "Hurt/01 song.flac");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        var before = Hash(path);

        await WriteTagsAsync(library);

        Assert.Equal(before, Hash(path));
        Assert.Empty(await InContextAsync(library, context => context.Journal.AsNoTracking().ToListAsync(Cancel)));
    }

    private static AtlTags.Reading Reading(string? gain) =>
        new(
            gain is null ? TagSet.Empty : TagSet.Empty.With(TagField.ReplayGainTrackGain, gain),
            [],
            0,
            TimeSpan.FromSeconds(1));

    [Fact]
    public void AWriteThatDoesNotReadBackAsMeantAbortsAndSoDoesOneThatChangedWhatItWasNotAskedTo()
    {
        var changes = new[] { new FieldChange(TagField.ReplayGainTrackGain, [], ["-6.00 dB"]) };

        AtlTags.Verify(Reading(null), Reading("-6.00 dB"), changes);
        var wrong = Assert.Throws<TagWriteRefusedException>(() => AtlTags.Verify(Reading(null), Reading("-7.00 dB"), changes));
        var missing = Assert.Throws<TagWriteRefusedException>(() => AtlTags.Verify(Reading(null), Reading(null), changes));
        var lostPicture = Assert.Throws<TagWriteRefusedException>(() => AtlTags.Verify(Reading(null), Reading("-6.00 dB") with { Pictures = -1 }, changes));
        var shortened = Assert.Throws<TagWriteRefusedException>(() => AtlTags.Verify(Reading(null), Reading("-6.00 dB") with { Duration = TimeSpan.FromMilliseconds(500) }, changes));

        Assert.Contains("ReplayGainTrackGain", wrong.Message, StringComparison.Ordinal);
        Assert.Contains("ReplayGainTrackGain", missing.Message, StringComparison.Ordinal);
        Assert.Contains("picture", lostPicture.Message, StringComparison.Ordinal);
        Assert.Contains("length", shortened.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFiguresBecomeReplayGainAsItIsStated()
    {
        Assert.Equal("-4.00 dB", ReplayGainRule.Gain(-14));
        Assert.Equal("5.50 dB", ReplayGainRule.Gain(-23.5));
        Assert.Equal("0.501187", ReplayGainRule.Peak(-6));
        Assert.Equal("1.000000", ReplayGainRule.Peak(0));
        Assert.Null(ReplayGainRule.Gain(null));
        Assert.Empty(ReplayGainRule.Edit(null, null).Named);
        Assert.Equal([TagField.ReplayGainTrackGain], ReplayGainRule.Edit(-14, null).Named);
    }

    [Fact]
    public void AGainThatIsNoFigureIsRefused()
    {
        Assert.Null(TagPlanner.Refusal(ReplayGainRule.Edit(-14, -3)));
        Assert.NotNull(TagPlanner.Refusal(TagSet.Empty.With(TagField.ReplayGainTrackGain, "loud")));
        Assert.NotNull(TagPlanner.Refusal(TagSet.Empty.With(TagField.ReplayGainTrackPeak, "-1")));
    }
}
