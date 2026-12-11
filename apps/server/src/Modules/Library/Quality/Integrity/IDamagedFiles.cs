using Fonoteca.Library.Needs;

namespace Fonoteca.Library.Quality.Integrity;

/// <param name="Id">The file's key.</param>
/// <param name="Message">What the decoder said.</param>
public sealed record DamagedQuestion(
    string Id,
    string Title,
    string? Artist,
    string? Album,
    int RootId,
    string Path,
    string Message,
    DateTimeOffset CheckedUtc) : IQuestion;

/// <summary>
/// Files the last decode objected to, over the whole library. Replacing one is a download and belongs
/// to Acquisition; here a person can only leave the file out of the question.
/// </summary>
public interface IDamagedFiles
{
    Task<IReadOnlyList<DamagedQuestion>> ListAsync(CancellationToken cancellationToken);

    Task<QueuePlace<DamagedQuestion>?> FindAsync(string id, CancellationToken cancellationToken);

    /// <summary>Stops asking about the file as it is; a changed file is checked and asked about again. Null where it is not open.</summary>
    Task<Answered?> LeaveOutAsync(string id, CancellationToken cancellationToken);
}
