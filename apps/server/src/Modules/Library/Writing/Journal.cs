using System.Text.Json.Serialization;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Writing;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum JournalKind
{
    TagsWritten,
    Renamed,
    Trashed,
    Uploaded,
}

/// <summary>
/// What a change did, enough to step it back. A file is named by its song id, never by its path, which
/// moves; a path is kept only as the place a move or an upload went to and came from.
/// </summary>
/// <param name="From">Where a moved thing was, under its root; null for an upload.</param>
/// <param name="To">Where it went: under its root, or the absolute place in the trash.</param>
/// <param name="Tags">Each file's fields as they were and as they became.</param>
internal sealed record JournalDetail(int RootId, string? From, string? To, IReadOnlyList<FilePlan>? Tags);

/// <summary>
/// One change to the files, or a dry run of one. Like a person's answers, the library's journal cannot be
/// read again from the files, so nothing a scan does touches it.
/// </summary>
internal sealed class JournalRow
{
    public long Id { get; init; }
    public required DateTimeOffset AtUtc { get; init; }
    public required JournalKind Kind { get; init; }

    /// <summary>The account's name, or the process that made the change.</summary>
    public required string By { get; init; }

    /// <summary>Writes were off: the change was worked out and recorded, and no file moved.</summary>
    public required bool IsDryRun { get; init; }

    public DateTimeOffset? UndoneUtc { get; init; }
    public required string Sentence { get; init; }

    /// <summary>The folder the change was made in or on, as it was then.</summary>
    public string? FolderId { get; init; }

    /// <summary>Every song the change touched: how an album finds its own history.</summary>
    public required string[] SongIds { get; init; }

    public required JournalDetail Detail { get; init; }
}

internal static class Journal
{
    public static async Task<long> AppendAsync(
        this LibraryDbContext context,
        JournalRow entry,
        CancellationToken cancellationToken)
    {
        context.Journal.Add(entry);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return entry.Id;
    }

    /// <summary>The entries that touched these songs or were made in this folder, newest first.</summary>
    public static IQueryable<JournalRow> About(this IQueryable<JournalRow> journal, string[] songIds, string? folderId) =>
        journal.Where(entry => entry.SongIds.Any(id => songIds.Contains(id)) || (folderId != null && entry.FolderId == folderId))
            .OrderByDescending(entry => entry.Id);
}

/// <summary>An entry of an album's history, as a person reads it.</summary>
/// <param name="IsUndone">Stepped back already; a dry run has nothing to step back.</param>
public sealed record HistoryEntry(
    long Id,
    DateTimeOffset AtUtc,
    JournalKind Kind,
    string Sentence,
    string By,
    bool IsDryRun,
    bool IsUndone);

/// <summary>Held by the one thing that changes files at a time: two writers of one file lose each other's work.</summary>
internal sealed class FileWriteLock : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    public void Dispose() => _lock.Dispose();

    public async Task<IDisposable> TakeAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Release(_lock);
    }

    private sealed class Release(SemaphoreSlim held) : IDisposable
    {
        public void Dispose() => held.Release();
    }
}
