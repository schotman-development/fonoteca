using System.Text.Json;
using Fonoteca.Activity.Storage;
using Fonoteca.Kernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.Activity;

/// <summary>
/// The store behind the event contract. A page is read a day at a time: the newest event before the cursor
/// says which day is next, and that day is read whole. The undoers are asked for when one is needed, not
/// at construction: the Library's is itself built on this log, and asking early is a cycle that hangs.
/// </summary>
internal sealed class ActivityLog(
    IDbContextFactory<ActivityDbContext> database,
    IServiceProvider services,
    TimeProvider time) : IEventLog, IActivity, IEventSource
{
    public async Task AppendAsync(NewEvent newEvent, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.Events.Add(new EventRow
        {
            Id = Guid.CreateVersion7().ToString("N"),
            AtUtc = time.GetUtcNow(),
            Source = newEvent.Source,
            Sentence = newEvent.Sentence,
            CountsJson = JsonSerializer.Serialize(newEvent.Counts),
            FollowUpKind = newEvent.FollowUp?.Kind,
            FollowUpTargetIds = [.. newEvent.FollowUp?.TargetIds ?? []],
            ScopeKind = newEvent.Scope?.Kind,
            ScopeId = newEvent.Scope?.Id,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ActivityPage> GetPageAsync(ActivityQuery query, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var matching = context.Events.AsNoTracking().Where(row => query.Scope == null
            || (row.ScopeKind == query.Scope.Kind && row.ScopeId == query.Scope.Id));
        var before = query.Before ?? DateTimeOffset.MaxValue;
        var days = new List<ActivityDay>();
        while (days.Count < query.Days
            && await matching.Where(row => row.AtUtc < before).OrderByDescending(row => row.AtUtc)
                .Select(row => (DateTimeOffset?)row.AtUtc).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } newest)
        {
            var start = Days.StartUtc(newest, query.UtcOffsetMinutes);
            var rows = await matching.Where(row => row.AtUtc >= start && row.AtUtc < before)
                .OrderByDescending(row => row.AtUtc).ThenByDescending(row => row.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            days.Add(new ActivityDay(Days.DateOf(newest, query.UtcOffsetMinutes), [.. rows.Select(AsEvent)]));
            before = start;
        }

        var hasOlder = await matching.AnyAsync(row => row.AtUtc < before, cancellationToken).ConfigureAwait(false);
        return new ActivityPage(days, hasOlder ? before : null);
    }

    public async Task<IReadOnlyList<LibraryEvent>> GetRecentAsync(int count, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await context.Events.AsNoTracking().OrderByDescending(row => row.AtUtc).Take(count)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(AsEvent)];
    }

    public async Task<DateTimeOffset?> GetLastAsync(string source, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.Events.AsNoTracking().Where(row => row.Source == source)
            .OrderByDescending(row => row.AtUtc).Select(row => (DateTimeOffset?)row.AtUtc)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ActivityUndo> UndoAsync(string eventId, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Events.SingleOrDefaultAsync(each => each.Id == eventId, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return new ActivityUndo(ActivityUndoResult.NotFound);
        }

        if (row.FollowUpKind != FollowUpKind.Undo)
        {
            return new ActivityUndo(ActivityUndoResult.NotUndoable);
        }

        if (row.UndoneUtc is not null)
        {
            return new ActivityUndo(ActivityUndoResult.AlreadyUndone);
        }

        var undoer = services.GetServices<IEventUndo>().FirstOrDefault(each => each.Source == row.Source);
        if (undoer is null)
        {
            return new ActivityUndo(ActivityUndoResult.NotUndoable, $"Nothing can step back what {row.Source} did");
        }

        var answer = await undoer.UndoAsync(AsEvent(row), cancellationToken).ConfigureAwait(false);
        if (answer.Outcome == UndoOutcome.Refused)
        {
            return new ActivityUndo(ActivityUndoResult.Refused, answer.Reason);
        }

        row.UndoneUtc = time.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ActivityUndo(answer.Outcome == UndoOutcome.Undone ? ActivityUndoResult.Undone : ActivityUndoResult.AlreadyUndone);
    }

    private static LibraryEvent AsEvent(EventRow row) =>
        new(
            row.Id,
            row.AtUtc,
            row.Sentence,
            JsonSerializer.Deserialize<Dictionary<string, long>>(row.CountsJson)!,
            row.FollowUpKind is { } kind && !(kind == FollowUpKind.Undo && row.UndoneUtc is not null)
                ? new FollowUp(kind, row.FollowUpTargetIds)
                : null,
            row.ScopeKind is { } scope ? new EventScope(scope, row.ScopeId!) : null,
            row.Source);
}
