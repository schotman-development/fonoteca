using Fonoteca.Library.Needs;

namespace Fonoteca.Library.Incomplete;

/// <param name="Id">The album's id.</param>
/// <param name="Held">Tracks of the edition the library holds.</param>
public sealed record IncompleteQuestion(
    string Id,
    string Title,
    string? Artist,
    int Held,
    int Expected,
    IReadOnlyList<MissingTrack> Missing) : IQuestion;

/// <summary>
/// Albums short of the MusicBrainz release their files name. An album whose files name none, or whose
/// release MusicBrainz cannot answer now, is not on the list: nothing says what it should hold.
/// </summary>
public interface IIncompleteAlbums
{
    Task<IReadOnlyList<IncompleteQuestion>> ListAsync(CancellationToken cancellationToken);

    Task<QueuePlace<IncompleteQuestion>?> FindAsync(string id, CancellationToken cancellationToken);

    /// <summary>Accepts the album as it is, for as long as it holds what it holds now. Null where it is not open.</summary>
    Task<Answered?> AcceptAsync(string id, CancellationToken cancellationToken);
}
