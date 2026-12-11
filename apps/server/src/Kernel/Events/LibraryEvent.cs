using System.Text.Json.Serialization;

namespace Fonoteca.Kernel.Events;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FollowUpKind
{
    /// <summary>Takes the person to what the event was about.</summary>
    Show,

    /// <summary>Steps the change back.</summary>
    Undo,
}

/// <param name="TargetIds">What the follow-up acts on, in the ids of the surface that shows them.</param>
public sealed record FollowUp(FollowUpKind Kind, IReadOnlyList<string> TargetIds);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EventScopeKind
{
    Album,
    Folder,
}

/// <summary>What an event is about, so an album's page can list its own.</summary>
public sealed record EventScope(EventScopeKind Kind, string Id);

/// <param name="Sentence">Whole and for a person: "Filed Kind of Blue under Miles Davis".</param>
/// <param name="Counts">Named numbers the sentence mentions, such as files or albums.</param>
/// <param name="Source">The module that appended it, which is who can undo it.</param>
public sealed record LibraryEvent(
    string Id,
    DateTimeOffset AtUtc,
    string Sentence,
    IReadOnlyDictionary<string, long> Counts,
    FollowUp? FollowUp = null,
    EventScope? Scope = null,
    string Source = "")
{
    /// <summary>The newest <paramref name="count"/> of the lists together, newest first.</summary>
    public static IReadOnlyList<LibraryEvent> Newest(IEnumerable<IEnumerable<LibraryEvent>> lists, int count) =>
        [.. lists.SelectMany(list => list).OrderByDescending(each => each.AtUtc).Take(count)];
}

/// <summary>What a module has done, newest first.</summary>
public interface IEventSource
{
    Task<IReadOnlyList<LibraryEvent>> GetRecentAsync(int count, CancellationToken cancellationToken);
}

/// <summary>The events of every source in one list, newest first; the host implements it.</summary>
public interface IEvents
{
    Task<IReadOnlyList<LibraryEvent>> GetRecentAsync(int count, CancellationToken cancellationToken);
}
