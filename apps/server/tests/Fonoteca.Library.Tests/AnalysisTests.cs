using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality.Analysis;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Tests;

public sealed class AnalysisTests(Postgres postgres)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static Task AnalyseAsync(TestLibrary library) =>
        ((IPassRunner)library.Get<LibraryAnalysis>()).RunAsync(Cancel);

    private static async Task<List<AnalysisRow>> RowsAsync(TestLibrary library)
    {
        await using var context = await library.Get<IDbContextFactory<LibraryDbContext>>().CreateDbContextAsync(Cancel);
        return await context.Analysis.AsNoTracking().ToListAsync(Cancel);
    }

    [Fact]
    public async Task EveryFileIsMeasuredOnceAndNotAgainUntilItChanges()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Hurt/01 one.flac", 300, "title=One", "album=Hurt", "artist=Them");
        library.Add(1, "Hurt/02 two.flac", 310, "title=Two", "album=Hurt", "artist=Them");
        await library.ScanAsync();

        await AnalyseAsync(library);
        library.Options.FfmpegPath = "ffmpeg-that-is-not-installed";
        await AnalyseAsync(library);

        var rows = await RowsAsync(library);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.NotNull(row.IntegratedLufs);
            Assert.NotNull(row.PeakDb);
            Assert.NotNull(row.BitDepth);
        });
    }

    [Fact]
    public async Task AFileThatChangedIsMeasuredAgain()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        var file = library.Add(1, "Hurt/01 one.flac", 300, "title=One", "album=Hurt", "artist=Them");
        await library.ScanAsync();
        await AnalyseAsync(library);
        var before = Assert.Single(await RowsAsync(library));

        File.AppendAllText(file, "x");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        await library.ScanAsync();
        await AnalyseAsync(library);

        var after = Assert.Single(await RowsAsync(library));
        Assert.True(after.MeasuredUtc > before.MeasuredUtc);
    }

    [Fact]
    public async Task AMissingProgramStopsThePassAndMarksNoFile()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Hurt/01 one.flac", 300, "title=One", "album=Hurt", "artist=Them");
        await library.ScanAsync();
        library.Options.FfmpegPath = "ffmpeg-that-is-not-installed";

        await AnalyseAsync(library);

        Assert.Empty(await RowsAsync(library));
    }

    [Fact]
    public async Task ThePassReportsItselfAndTellsTheLogWhatItMeasured()
    {
        await using var library = await TestLibrary.CreateAsync(postgres);
        library.Add(1, "Hurt/01 one.flac", 300, "title=One", "album=Hurt", "artist=Them");
        await library.ScanAsync();

        await AnalyseAsync(library);

        var source = (IJobSource)library.Get<LibraryAnalysis>();
        var progress = Assert.Single(await source.GetProgressAsync(Cancel));
        Assert.Equal(("Analyze", JobState.Finished, 1L), (progress.Pass, progress.State, progress.ItemsDone));
        Assert.Contains(library.Told, told => told.Source == "Library.Analyze");
    }
}
