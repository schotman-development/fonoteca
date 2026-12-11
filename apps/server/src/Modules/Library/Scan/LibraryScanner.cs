using System.Collections.Concurrent;
using System.Text.Json;
using Fonoteca.Kernel.Events;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Library.Scan;

/// <summary>
/// Walks the roots, reads the files that are new or changed, and writes the rows of the index that
/// differ. While it reads it saves what is wholly new, so music appears as it goes and a stopped
/// scan does not read it again; what changed, left or moved is decided at the end. Not seeing a file is not proof it is gone: what lies in a root that is missing or
/// empty, or in a directory that cannot be read, stays as it was. A root emptied because all of
/// it turned up elsewhere is the exception: that is a move.
/// </summary>
internal sealed partial class LibraryScanner(
    LibraryOptions options,
    IDbContextFactory<LibraryDbContext> database,
    IEnumerable<IAlbumMoves> listeners,
    IEnumerable<IScanFinished> finishedListeners,
    IEventLog log,
    ILogger<LibraryScanner> logger) : ILibraryScan, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentDictionary<int, int> _reached = new();
    private readonly Lock _lock = new();
    private Task _scan = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = RunAsync();
        return Task.CompletedTask;
    }

    /// <summary>The scan that is running, begun here where none was.</summary>
    internal Task RunAsync()
    {
        lock (_lock)
        {
            if (_scan.IsCompleted)
            {
                _reached.Clear();
                _scan = Task.Run(() => ScanAndReportAsync(_stopping.Token));
            }

            return _scan;
        }
    }

    public async Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        bool isScanning;
        lock (_lock)
        {
            isScanning = !_scan.IsCompleted;
        }

        if (isScanning)
        {
            return new ScanState(true, _reached.Where(root => scope.Holds(root.Key)).Sum(root => (long)root.Value));
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var count = await context.Songs.Within(scope)
            .Select(song => song.SongId)
            .Distinct()
            .LongCountAsync(cancellationToken)
            .ConfigureAwait(false);
        return new ScanState(false, count);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    private async Task ScanAndReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ScanAsync(cancellationToken).ConfigureAwait(false);
            foreach (var listener in finishedListeners)
            {
                await listener.ScanFinishedAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            LogStopped(logger);
        }
#pragma warning disable CA1031 // Nobody waits for a scan, so this is where its failure surfaces.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var stored = await ReadStoredAsync(context, cancellationToken).ConfigureAwait(false);
        var before = stored.Songs;
        var known = before.ToDictionary(row => (row.RootId, row.Path));

        // A song seen elsewhere before keeps the day it was added.
        var addedBySong = before.GroupBy(row => row.SongId)
            .ToDictionary(song => song.Key, song => song.Min(row => row.Added));
        var covers = new Dictionary<(int, string), string>();
        var portraits = new Dictionary<(int, string), string>();
        var files = new ConcurrentBag<IndexedFile>();
        var emptied = new List<(RootOptions Root, List<SongRow> Held)>();
        var unread = new List<(RootOptions Root, WalkedFile File, SongRow? Previous)>();

        // Every root is walked before any file is read, so a checkpoint has all the images.
        foreach (var root in options.Roots)
        {
            var walked = FileWalker.Walk(root.Path, cancellationToken);
            var held = before.Where(row => row.RootId == root.Id).ToList();
            foreach (var (directory, image) in walked.Covers)
            {
                covers[(root.Id, directory)] = image;
            }

            foreach (var (directory, image) in walked.ArtistImages)
            {
                portraits[(root.Id, directory)] = image;
            }

            var seen = walked.Files.Select(file => file.Path).ToHashSet();
            var missing = held.Where(row => !seen.Contains(row.Path)).ToLookup(row =>
                walked.Unreachable.Any(path => row.Path == path || LibraryPath.IsUnder(row.Path, path))
                || walked.Unread.Any(directory => LibraryPath.IsUnder(row.Path, directory)));
            foreach (var row in missing[true])
            {
                files.Add(AsBefore(row));
            }

            if (walked.Files.Count == 0 && missing[false].Any())
            {
                // An emptied root looks like an unmounted one: judged once every root has been read.
                emptied.Add((root, [.. missing[false]]));
            }

            foreach (var path in walked.Unreachable)
            {
                LogUnreachable(logger, root.Name, path);
            }

            foreach (var directory in walked.Unread)
            {
                LogUnread(logger, root.Name, directory);
            }

            // A name that is not UTF-8 reads as the same path as one holding U+FFFD.
            foreach (var file in walked.Files.DistinctBy(file => file.Path).OrderBy(file => file.Path, StringComparer.Ordinal))
            {
                var previous = known.GetValueOrDefault((root.Id, file.Path));
                if (previous is not null && previous.Size == file.Size && previous.Modified == file.Modified)
                {
                    files.Add(AsBefore(previous));
                    _reached.AddOrUpdate(root.Id, 1, (_, count) => count + 1);
                }
                else
                {
                    unread.Add((root, file, previous));
                }
            }
        }

        var images = new FolderImages(covers, portraits);

        // Nothing here is at a path or has audio the index holds, so saving it early can neither
        // replace a row nor hide that an album moved, however the scan ends.
        var added = new List<IndexedFile>();
        var saved = 0;
        // ponytail: each save builds and compares the whole index, a few seconds at 100,000 songs
        // against the minute or more a batch takes to read; save less often if that stops being so.
        foreach (var batch in unread.Chunk(options.CheckpointFiles))
        {
            if (added.Count > saved)
            {
                saved = added.Count;
                var soFar = IndexBuilder.Build(before.Select(AsBefore).Concat(added), images.Keeping(stored));
                await WriteAsync(context, stored, soFar, cancellationToken).ConfigureAwait(false);
                stored = soFar;
            }

            await Parallel.ForEachAsync(
                batch,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Environment.ProcessorCount,
                    CancellationToken = cancellationToken,
                },
                async (next, token) =>
                {
                    var (root, file, previous) = next;
                    var read = await ReadAsync(root, file, previous, addedBySong, token).ConfigureAwait(false);
                    if (read is not null)
                    {
                        files.Add(read);
                        _reached.AddOrUpdate(root.Id, 1, (_, count) => count + 1);
                    }
                }).ConfigureAwait(false);

            var read = batch.Select(next => (next.Root.Id, next.File.Path)).ToHashSet();
            added.AddRange(files.Where(file => read.Contains((file.RootId, file.Path))
                && !known.ContainsKey((file.RootId, file.Path))
                && !addedBySong.ContainsKey(file.SongId)));
        }

        var arrived = files.Where(file => !known.ContainsKey((file.RootId, file.Path)))
            .Select(file => file.SongId)
            .ToHashSet();
        foreach (var (root, held) in emptied.Where(each => !each.Held.All(row => arrived.Contains(row.SongId))))
        {
            LogUnread(logger, root.Name, "");
            foreach (var row in held)
            {
                files.Add(AsBefore(row));
            }
        }

        var index = IndexBuilder.Build(files, images);
        await WriteAsync(context, stored, index, cancellationToken).ConfigureAwait(false);
        await TellAsync(before, index.Songs, cancellationToken).ConfigureAwait(false);

        foreach (var (from, to) in AlbumMoves.Between(before, index.Songs))
        {
            foreach (var listener in listeners)
            {
                await listener.AlbumMovedAsync(from, to, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private Task TellAsync(IReadOnlyList<SongRow> before, IReadOnlyList<SongRow> after, CancellationToken cancellationToken)
    {
        var heldBefore = before.Select(row => row.Key).ToHashSet();
        var heldAfter = after.Select(row => row.Key).ToHashSet();
        var added = heldAfter.Count(key => !heldBefore.Contains(key));
        var removed = heldBefore.Count(key => !heldAfter.Contains(key));
        return log.AppendAsync(
            new NewEvent(
                "Library.Scan",
                ScanSummary.Sentence(heldAfter.Count, added, removed),
                new Dictionary<string, long> { ["files"] = heldAfter.Count, ["added"] = added, ["removed"] = removed }),
            cancellationToken);
    }

    private static IndexedFile AsBefore(SongRow row) =>
        new(row.RootId, row.Path, row.Size, row.Modified, row.Added, row.Facts);

    private async Task<IndexedFile?> ReadAsync(
        RootOptions root,
        WalkedFile file,
        SongRow? previous,
        Dictionary<string, DateTimeOffset> addedBySong,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(root.Path, file.Path);
        try
        {
            var audio = await Ffprobe.DescribeAsync(options.FfprobePath, path, cancellationToken).ConfigureAwait(false);
            var hash = await Ffprobe.HashAudioAsync(options.FfmpegPath, path, cancellationToken).ConfigureAwait(false);
            var facts = ReadTags(root, file, path, audio, hash);
            var added = previous?.Added
                ?? (addedBySong.TryGetValue("so-" + hash, out var first) ? first : file.Modified);
            return new IndexedFile(root.Id, file.Path, file.Size, file.Modified, added, facts);
        }
        catch (Exception exception) when (exception is ProgramMissingException or OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like, and one file must not end a scan.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogUnreadable(logger, root.Name, file.Path, exception);

            // What was read last time still stands, and the changed size or time gets it read again.
            return previous is null ? null : AsBefore(previous);
        }
    }

    /// <summary>A file whose tags no parser can read is still music, known by its audio alone.</summary>
    private FileFacts ReadTags(RootOptions root, WalkedFile file, string path, AudioStream audio, string hash)
    {
        try
        {
            return TagReader.Read(path, audio, hash);
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like.
        catch (Exception exception) when (exception is not (IOException or UnauthorizedAccessException))
#pragma warning restore CA1031
        {
            LogUntagged(logger, root.Name, file.Path, exception);
            return TagReader.Untagged(audio, hash);
        }
    }

    private static async Task<LibraryIndex> ReadStoredAsync(LibraryDbContext context, CancellationToken cancellationToken) =>
        new(
            await context.Songs.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
            await context.Albums.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
            await context.Folders.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false),
            await context.Artists.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Brings the stored index to this one, touching only the rows that differ. What is stored is
    /// what this scan wrote last, or read at its start: a scan is the only writer, so it is not read
    /// again, which at 100,000 songs is seconds of JSON and a second copy of every row in memory.
    /// </summary>
    private async Task WriteAsync(
        LibraryDbContext context,
        LibraryIndex stored,
        LibraryIndex index,
        CancellationToken cancellationToken)
    {
        var state = await context.State.AsNoTracking().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        // One transaction, saved a batch at a time: the change tracker holds a snapshot of every row it
        // is given, which for a whole library at once was a gigabyte at 100,000 songs.
        using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var isChanged = await ApplyAsync(context, context.Songs, stored.Songs, index.Songs, row => row.Key, cancellationToken).ConfigureAwait(false);
        isChanged |= await ApplyAsync(context, context.Albums, stored.Albums, index.Albums, row => row.Id, cancellationToken).ConfigureAwait(false);
        isChanged |= await ApplyAsync(context, context.Folders, stored.Folders, index.Folders, row => row.Id, cancellationToken).ConfigureAwait(false);
        isChanged |= await ApplyAsync(context, context.Artists, stored.Artists, index.Artists, row => row.Id, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            context.State.Add(new StateRow { LastChanged = DateTimeOffset.UtcNow });
        }
        else if (isChanged)
        {
            context.State.Update(new StateRow { LastChanged = DateTimeOffset.UtcNow });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether anything differs. Rows are compared by all they hold.</summary>
    private async Task<bool> ApplyAsync<TRow>(
        LibraryDbContext context,
        DbSet<TRow> set,
        IReadOnlyList<TRow> stored,
        IReadOnlyList<TRow> built,
        Func<TRow, string> key,
        CancellationToken cancellationToken)
        where TRow : class
    {
        var held = stored.ToDictionary(key);
        var pending = 0;
        var isChanged = false;
        foreach (var row in built)
        {
            if (!held.Remove(key(row), out var old))
            {
                set.Add(row);
            }
            else if (!JsonSerializer.SerializeToUtf8Bytes(row).AsSpan()
                .SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(old)))
            {
                set.Update(row);
            }
            else
            {
                continue;
            }

            isChanged = true;
            pending = await SaveWhenFullAsync(context, pending + 1, cancellationToken).ConfigureAwait(false);
        }

        foreach (var row in held.Values)
        {
            set.Remove(row);
            pending = await SaveWhenFullAsync(context, pending + 1, cancellationToken).ConfigureAwait(false);
        }

        return isChanged || held.Count > 0;
    }

    /// <summary>The number of rows still waiting after this: none once a batch was saved.</summary>
    private async Task<int> SaveWhenFullAsync(LibraryDbContext context, int pending, CancellationToken cancellationToken)
    {
        if (pending < options.SaveBatchRows)
        {
            return pending;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();
        return 0;
    }

    [LoggerMessage(LogLevel.Information, "The scan was stopped.")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The scan failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not look in '{Directory}' of {Root}; what it held stays listed.")]
    private static partial void LogUnread(ILogger logger, string root, string directory);

    [LoggerMessage(LogLevel.Warning, "Could not read the tags of '{Path}' of {Root}; it is listed without them.")]
    private static partial void LogUntagged(ILogger logger, string root, string path, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Nothing to read at '{Path}' of {Root}; what it held stays listed.")]
    private static partial void LogUnreachable(ILogger logger, string root, string path);

    [LoggerMessage(LogLevel.Warning, "Could not read '{Path}' of {Root}.")]
    private static partial void LogUnreadable(ILogger logger, string root, string path, Exception exception);
}
