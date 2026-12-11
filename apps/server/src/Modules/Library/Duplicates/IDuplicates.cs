using Fonoteca.Library.Needs;

namespace Fonoteca.Library.Duplicates;

public sealed record DuplicateCopy(string Id, int RootId, string Path, string Format, long Size, TimeSpan? Duration);

/// <summary>One recording of one album held in several folders; the person chooses the copy that stays.</summary>
public sealed record DuplicateQuestion(string Id, string Title, string? Artist, string? Album, IReadOnlyList<DuplicateCopy> Copies)
    : IQuestion;

/// <summary>
/// The duplicates still open, over the whole library: a question is not scoped to an account's folders.
/// Nothing is removed by an answer; the copies that do not stay are for the file manager.
/// </summary>
public interface IDuplicates
{
    Task<IReadOnlyList<DuplicateQuestion>> ListAsync(CancellationToken cancellationToken);

    Task<QueuePlace<DuplicateQuestion>?> FindAsync(string id, CancellationToken cancellationToken);

    /// <summary>Null where the question is not open or the copy is not one of its copies.</summary>
    Task<Answered?> KeepAsync(string id, string copyId, CancellationToken cancellationToken);
}
