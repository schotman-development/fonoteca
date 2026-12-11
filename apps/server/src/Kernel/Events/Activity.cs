namespace Fonoteca.Kernel.Events;

/// <summary>What a module appends when it has done something a person may want to read about.</summary>
/// <param name="Source">The module's own name; <see cref="IEventUndo.Source"/> of the one that can step it back.</param>
public sealed record NewEvent(
    string Source,
    string Sentence,
    IReadOnlyDictionary<string, long> Counts,
    FollowUp? FollowUp = null,
    EventScope? Scope = null);

/// <summary>Where modules write what they did. The store behind it is the one place events live.</summary>
public interface IEventLog
{
    Task AppendAsync(NewEvent newEvent, CancellationToken cancellationToken);
}

/// <summary>What an <see cref="IEventUndo"/> did with an event it was asked to step back.</summary>
public enum UndoOutcome
{
    /// <summary>The change was stepped back.</summary>
    Undone,

    /// <summary>It had been stepped back already, by this or another screen.</summary>
    AlreadyUndone,

    /// <summary>It could not be, for the reason the module gives.</summary>
    Refused,
}

public sealed record UndoAnswer(UndoOutcome Outcome, string? Reason = null);

/// <summary>A module that can step back the events it appended.</summary>
public interface IEventUndo
{
    string Source { get; }

    Task<UndoAnswer> UndoAsync(LibraryEvent libraryEvent, CancellationToken cancellationToken);
}

/// <summary>
/// One page of the log is whole days, newest first, so a day is never split across two answers.
/// </summary>
/// <param name="Before">Only what happened before this instant; null starts at the newest.</param>
/// <param name="Days">How many days with events the page holds.</param>
/// <param name="UtcOffsetMinutes">The reader's offset from UTC, which decides where a day begins.</param>
/// <param name="Scope">Only the events about this album or folder.</param>
public sealed record ActivityQuery(DateTimeOffset? Before, int Days, int UtcOffsetMinutes, EventScope? Scope);

/// <param name="Date">The day as the reader's clock has it.</param>
public sealed record ActivityDay(DateOnly Date, IReadOnlyList<LibraryEvent> Events);

/// <param name="Next">Pass as <see cref="ActivityQuery.Before"/> for the next page; null where nothing is older.</param>
public sealed record ActivityPage(IReadOnlyList<ActivityDay> Days, DateTimeOffset? Next);

public enum ActivityUndoResult
{
    NotFound,

    /// <summary>The event offers no undo, or nobody can step back what its source appended.</summary>
    NotUndoable,
    Undone,
    AlreadyUndone,
    Refused,
}

public sealed record ActivityUndo(ActivityUndoResult Result, string? Reason = null);

/// <summary>The event log as a screen reads it, and the undo of what it lists.</summary>
public interface IActivity
{
    Task<ActivityPage> GetPageAsync(ActivityQuery query, CancellationToken cancellationToken);

    Task<ActivityUndo> UndoAsync(string eventId, CancellationToken cancellationToken);

    /// <summary>When the newest event of the source happened; null where it has none.</summary>
    Task<DateTimeOffset?> GetLastAsync(string source, CancellationToken cancellationToken);
}
