using Fonoteca.Kernel.Events;

namespace Fonoteca.Activity.Storage;

/// <summary>One thing a module did. Nothing can rebuild it from the files, so nothing a scan does touches it.</summary>
internal sealed class EventRow
{
    public required string Id { get; init; }
    public required DateTimeOffset AtUtc { get; init; }
    public required string Source { get; init; }
    public required string Sentence { get; init; }
    public required string CountsJson { get; init; }
    public FollowUpKind? FollowUpKind { get; init; }
    public string[] FollowUpTargetIds { get; init; } = [];
    public EventScopeKind? ScopeKind { get; init; }
    public string? ScopeId { get; init; }

    /// <summary>Set once the change was stepped back, so the follow-up is no longer offered.</summary>
    public DateTimeOffset? UndoneUtc { get; set; }
}
