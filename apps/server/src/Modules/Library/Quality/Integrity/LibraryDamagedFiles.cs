using Fonoteca.Library.Index;
using Fonoteca.Library.Needs;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Quality.Integrity;

internal sealed class LibraryDamagedFiles(IDbContextFactory<LibraryDbContext> database) : IDamagedFiles
{
    private const string LeftOut = "left out";

    public async Task<IReadOnlyList<DamagedQuestion>> ListAsync(CancellationToken cancellationToken) =>
        Queue.Sorted((await OpenAsync(cancellationToken).ConfigureAwait(false)).Select(open => open.Question));

    public async Task<QueuePlace<DamagedQuestion>?> FindAsync(string id, CancellationToken cancellationToken) =>
        Queue.Place(await ListAsync(cancellationToken).ConfigureAwait(false), id);

    public async Task<Answered?> LeaveOutAsync(string id, CancellationToken cancellationToken)
    {
        var open = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var sorted = Queue.Sorted(open.Select(each => each.Question));
        var index = sorted.FindIndex(question => question.Id == id);
        if (index < 0)
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.KeepAsync(Decisions.Damaged, id, LeftOut, open.Single(each => each.Question.Id == id).Basis, cancellationToken)
            .ConfigureAwait(false);
        return new Answered(Queue.NextOf(sorted, index));
    }

    private async Task<List<(DamagedQuestion Question, string Basis)>> OpenAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // A check of a file that has changed since says nothing: until it is checked again the file is not asked about.
        var damaged = await (
            from check in context.Integrity.AsNoTracking()
            join song in context.Songs.AsNoTracking() on check.SongKey equals song.Key
            where check.IsDamaged && check.Size == song.Size && check.Modified == song.Modified
            select new { song.Key, song.RootId, song.Path, song.Facts, check.Message, check.CheckedUtc, check.Size, check.Modified })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var decided = await context.ReadAsync(Decisions.Damaged, cancellationToken).ConfigureAwait(false);
        return [.. damaged
            .Select(file => (
                Question: new DamagedQuestion(
                    file.Key,
                    file.Facts.Title ?? System.IO.Path.GetFileNameWithoutExtension(file.Path),
                    file.Facts.Artist,
                    file.Facts.Album,
                    file.RootId,
                    file.Path,
                    file.Message ?? "",
                    file.CheckedUtc),
                Basis: $"{file.Size}/{file.Modified.UtcTicks}"))
            .Where(open => !(decided.TryGetValue(open.Question.Id, out var answer) && answer.Basis == open.Basis))];
    }
}
