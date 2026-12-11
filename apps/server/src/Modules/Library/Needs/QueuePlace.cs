namespace Fonoteca.Library.Needs;

/// <summary>A question in a Needs-you queue. Its id is the same however many others are answered.</summary>
public interface IQuestion
{
    string Id { get; }

    /// <summary>What the queue is sorted by, with the id to break a tie.</summary>
    string Title { get; }
}

/// <param name="Position">From 1, among the questions still open.</param>
public sealed record QueuePlace<TQuestion>(TQuestion Question, int Position, int Total, string? PreviousId, string? NextId)
    where TQuestion : IQuestion;

/// <param name="NextId">The question after the answered one, null at the end of the queue.</param>
public sealed record Answered(string? NextId);

internal static class Queue
{
    public static List<TQuestion> Sorted<TQuestion>(IEnumerable<TQuestion> open)
        where TQuestion : IQuestion =>
        [.. open.OrderBy(question => Text.Fold(question.Title), StringComparer.Ordinal).ThenBy(question => question.Id, StringComparer.Ordinal)];

    /// <summary>Where a question is among the open ones; null where it is not open.</summary>
    public static QueuePlace<TQuestion>? Place<TQuestion>(IReadOnlyList<TQuestion> sorted, string id)
        where TQuestion : IQuestion
    {
        var index = sorted.ToList().FindIndex(question => question.Id == id);
        return index < 0
            ? null
            : new(sorted[index], index + 1, sorted.Count, index > 0 ? sorted[index - 1].Id : null, NextOf(sorted, index));
    }

    public static string? NextOf<TQuestion>(IReadOnlyList<TQuestion> sorted, int index)
        where TQuestion : IQuestion =>
        index + 1 < sorted.Count ? sorted[index + 1].Id : null;
}
