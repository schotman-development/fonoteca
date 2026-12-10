using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Wanted;

/// <summary>
/// Albums by the artists an account follows that the library does not hold, as providers offer them.
/// What providers answered is kept for a day and is the same for every account; the library is asked
/// at each read.
/// </summary>
public interface IWanted
{
    Task<WantedList> GetAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Asks each provider about each followed artist whose answer is older than a day or never came.</summary>
    Task RefreshAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>False where the names are unusable.</summary>
    Task<bool> DismissAsync(string accountId, string artist, string title, CancellationToken cancellationToken);

    /// <summary>False where the account had not dismissed it.</summary>
    Task<bool> RestoreAsync(string accountId, string artist, string title, CancellationToken cancellationToken);
}

/// <param name="Answered">When the oldest answer used was given; null where no provider has answered.</param>
public sealed record WantedList(
    IReadOnlyList<WantedAlbum> Albums,
    IReadOnlyList<DismissedAlbum> Dismissed,
    IReadOnlyList<WantedProblem> Problems,
    DateTimeOffset? Answered);

/// <summary>One album, however many providers offer it.</summary>
public sealed record WantedAlbum(string Artist, string Title, int? Year, IReadOnlyList<WantedOffer> Offers);

public sealed record WantedOffer(string ProviderId, string AlbumId, int? TrackCount, string? CoverUrl, OfferedQuality Quality);

public sealed record DismissedAlbum(string Artist, string Title, DateTimeOffset At);

/// <summary>A provider that could not be asked about an artist at the last refresh.</summary>
public sealed record WantedProblem(string Artist, string ProviderId, string Message);
