using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Fonoteca.Library.Quality;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Duplicates;

internal sealed class LibraryDuplicates(IDbContextFactory<LibraryDbContext> database) : IDuplicates
{
    public async Task<IReadOnlyList<DuplicateQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Queue.Sorted((await OpenAsync(cancellationToken).ConfigureAwait(false)).Select(open => open.Question));

    public async Task<QueuePlace<DuplicateQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Queue.Place(await ListAsync(cancellationToken).ConfigureAwait(false), id);

    public async Task<Answered?> KeepAsync(string id, string copyId, CancellationToken cancellationToken)
    {
        var open = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var sorted = Queue.Sorted(open.Select(each => each.Question));
        var index = sorted.FindIndex(question => question.Id == id);
        var held = open.SingleOrDefault(each => each.Question.Id == id).Held;
        if (index < 0 || held is null || held.Copies.All(copy => copy.Id != copyId))
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.KeepAsync(Decisions.Duplicates, id, copyId, held.Basis, cancellationToken).ConfigureAwait(false);
        return new Answered(Queue.NextOf(sorted, index));
    }

    private async Task<List<(DuplicateQuestion Question, CopiesHeld Held)>> OpenAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var repeated = context.Songs.Where(song => song.RecordingId != null)
            .GroupBy(song => song.RecordingId)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);
        var rows = await context.Songs.AsNoTracking()
            .Where(song => repeated.Contains(song.RecordingId))
            .Select(song => new { song.Key, song.RootId, song.Path, song.RecordingId, song.Size, song.Facts })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var decided = await context.ReadAsync(Decisions.Duplicates, cancellationToken).ConfigureAwait(false);
        var found = rows.Select(row => new CopyFound(
            row.Key,
            row.RootId,
            row.Path,
            row.RecordingId!,
            Text.Fold(row.Facts.Album ?? ""),
            row.Facts.Title ?? System.IO.Path.GetFileNameWithoutExtension(row.Path),
            row.Facts.Artist,
            row.Facts.Album,
            FileFormat.Text(row.Facts.Codec, row.Facts.BitDepth, row.Facts.SamplingRate, row.Facts.BitRateKbps),
            row.Size,
            row.Facts.Duration));
        return [.. DuplicateRule.Groups(found)
            .Where(held => !(decided.TryGetValue(held.Id, out var answer) && answer.Basis == held.Basis))
            .Select(held => (
                new DuplicateQuestion(
                    held.Id,
                    held.Title,
                    held.Copies[0].Artist,
                    held.Copies[0].Album,
                    [.. held.Copies.Select(copy => new DuplicateCopy(copy.Id, copy.RootId, copy.Path, copy.Format, copy.Size, copy.Duration))]),
                held))];
    }
}
