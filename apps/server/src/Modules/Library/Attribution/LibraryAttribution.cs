using System.Globalization;
using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Index;
using Fonoteca.Library.Quality;
using Fonoteca.Sdk.MusicBrainz;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Attribution;

/// <summary>
/// Which album each folder is, and its pressing only on proof. The unit is the album folder, decided whole whenever
/// any file in it has changed. Candidates are the releases the folder's own tags name. A folder no album fits is
/// stamped too, so it is not asked again until its files change; MusicBrainz being out of reach stamps nothing and
/// ends the pass. Opens no files and never touches the disk.
/// </summary>
internal sealed partial class LibraryAttribution(
    IDbContextFactory<LibraryDbContext> database,
    IMusicBrainz musicBrainz,
    IEventLog log,
    ILogger<LibraryAttribution> logger) : IJobSource, IPassRunner, IDisposable
{
    /// <summary>A folder naming more releases than this is asked about the first ones only, and then not believed to have seen every edition.</summary>
    public const int MaximumCandidates = 12;

    /// <summary>A quarter of itself: a candidate explaining less is a stray compilation, not the album.</summary>
    public const double MinimumCoverage = 0.25;

    private const string PassName = "Attribute";
    private const int FoldersPerRead = 100;

    private readonly PassRun _run = new(PassName);

    string IPassRunner.Pass => PassName;

    Task IPassRunner.RunAsync(CancellationToken cancellationToken) =>
        _run.Begin(RunAndReportAsync).WaitAsync(cancellationToken);

    public Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<JobProgress>>([_run.Progress()]);

    public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) =>
        Task.FromResult(_run.Cancel(pass));

    public void Dispose() => _run.Dispose();

    private async Task RunAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            await DecidePendingAsync(cancellationToken).ConfigureAwait(false);
            _run.Finish();
            await TellAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (MusicBrainzUnavailableException exception)
        {
            LogMusicBrainzUnavailable(logger, exception);
        }
        catch (OperationCanceledException)
        {
            LogStopped(logger);
        }
#pragma warning disable CA1031 // Nobody waits for the pass, so this is where its failure surfaces.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    private Task TellAsync(CancellationToken cancellationToken)
    {
        var (decided, questions) = _run.Counts();

        // A run with nothing pending says nothing: it would add a line for every flow.
        return decided == 0
            ? Task.CompletedTask
            : log.AppendAsync(
                new NewEvent(
                    "Library.Attribute",
                    AttributionSummary.Sentence(decided, questions),
                    new Dictionary<string, long> { ["folders"] = decided, ["questions"] = questions }),
                cancellationToken);
    }

    private async Task DecidePendingAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var folders = await context.Songs.AsNoTracking()
            .Where(song => song.FolderId != null && song.RecordingId != null)
            .Select(song => song.FolderId!)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var before = await context.Attribution.AsNoTracking()
            .ToDictionaryAsync(row => row.FolderId, row => row.Basis, cancellationToken)
            .ConfigureAwait(false);

        var pending = new List<(string FolderId, List<StoredSong> Songs)>();
        foreach (var chunk in folders.Chunk(FoldersPerRead))
        {
            var songs = await ReadAsync(context, chunk, cancellationToken).ConfigureAwait(false);
            pending.AddRange(songs
                .Where(folder => before.GetValueOrDefault(folder.Key) != AttributionBasis.Of(folder.Value))
                .Select(folder => (folder.Key, folder.Value)));
        }

        _run.SetTotal(pending.Count);
        foreach (var (folderId, songs) in pending)
        {
            await DecideAsync(context, folderId, songs, cancellationToken).ConfigureAwait(false);
        }

        // Rows of folders that hold no identified file any more; never from an index that holds none, which may be an unmounted volume's.
        if (folders.Count > 0)
        {
            var held = folders.ToHashSet();
            foreach (var gone in before.Keys.Where(key => !held.Contains(key)).Chunk(1000))
            {
                await context.Attribution.Where(row => gone.Contains(row.FolderId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<Dictionary<string, List<StoredSong>>> ReadAsync(
        LibraryDbContext context,
        string[] folderIds,
        CancellationToken cancellationToken)
    {
        var songs = await context.Songs.AsNoTracking()
            .Where(song => folderIds.Contains(song.FolderId!))
            .Select(song => new { song.FolderId, song.Key, song.Path, song.Size, song.Modified, song.Disc, song.Track, song.RecordingId, song.Facts })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return songs
            .GroupBy(song => song.FolderId!)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(song => new StoredSong(song.Key, song.Path, song.Size, song.Modified, song.Disc, song.Track, song.RecordingId, song.Facts))
                    .ToList());
    }

    private async Task DecideAsync(LibraryDbContext context, string folderId, List<StoredSong> songs, CancellationToken cancellationToken)
    {
        var named = songs.Select(song => song.TaggedRelease).OfType<Guid>().Distinct().ToList();
        var candidates = await FindCandidatesAsync(named.Take(MaximumCandidates), cancellationToken).ConfigureAwait(false);
        var groupsOf = candidates
            .Where(candidate => candidate.ReleaseGroupId is not null)
            .SelectMany(candidate => candidate.Tracks.Where(track => track.Recording is not null).Select(track => (Recording: track.Recording!.Value, Group: candidate.ReleaseGroupId!.Value)))
            .GroupBy(pair => pair.Recording)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Group).ToHashSet());

        var decision = ReleaseAttribution.Decide(
            [.. songs.Select(song => song.ToFolderSong(groupsOf))],
            candidates,
            albumByHand: null,
            gatherComplete: named.Count <= MaximumCandidates,
            MinimumCoverage);

        var row = new AttributionRow
        {
            FolderId = folderId,
            Basis = AttributionBasis.Of(songs),
            AlbumGroupId = decision.Album,
            ProposedGroupId = decision.Proposed,
            ReleaseId = decision.Edition?.Id,
            EditionsProven = decision.EditionsProven,
            Order = decision.Order,
            Files = [.. decision.Files.Select(file => new FileAttribution(
                file.File,
                file.Outcome,
                file.Recording,
                file.Slot?.Disc,
                file.Slot?.Position,
                file.Position))],
            AskedUtc = DateTimeOffset.UtcNow,
        };

        await context.Attribution.Where(each => each.FolderId == folderId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Attribution.Add(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();

        _run.CountDone();
        if (decision.Album is null)
        {
            _run.CountFlagged();
        }
    }

    /// <summary>A release MusicBrainz has no record of is an answer and is left out; being unable to ask is not, and throws.</summary>
    private async Task<List<Pressing>> FindCandidatesAsync(IEnumerable<Guid> releaseIds, CancellationToken cancellationToken)
    {
        var found = new List<Pressing>();
        foreach (var id in releaseIds)
        {
            if (await musicBrainz.FindReleaseAsync(id, cancellationToken).ConfigureAwait(false) is { } release)
            {
                found.Add(Pressing.Of(release));
            }
        }

        return found;
    }

    [LoggerMessage(LogLevel.Warning, "The attribute pass ended: MusicBrainz could not be asked, so no folder was stamped for it.")]
    private static partial void LogMusicBrainzUnavailable(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "The attribute pass was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The attribute pass failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>What an attribute run decided, in the sentence the activity log keeps.</summary>
internal static class AttributionSummary
{
    public static string Sentence(long folders, long questions)
    {
        var decided = folders.ToString("N0", CultureInfo.InvariantCulture);
        return questions == 0
            ? $"Attributed {decided} folders: none left as a question"
            : $"Attributed {decided} folders: {questions.ToString("N0", CultureInfo.InvariantCulture)} left as a question";
    }
}
