namespace Fonoteca.Acquisition.Download;

public enum DownloadState
{
    /// <summary>Waiting for its turn.</summary>
    Queued,

    /// <summary>The provider is preparing it, or its files are being fetched into the inbox.</summary>
    Fetching,

    /// <summary>Fetched and whole, but the library holds this album: a person says whether to file it anyway.</summary>
    AwaitingAnswer,

    /// <summary>Being moved from the inbox into the music root.</summary>
    Filing,

    Done,
    Failed,
    Cancelled,

    /// <summary>A person stopped it at the next track; what was fetched and the provider's copy are kept for resuming.</summary>
    Paused,
}

/// <param name="Held">What the library holds that is this album, while <see cref="DownloadState.AwaitingAnswer"/>.</param>
/// <param name="FiledTo">The folder the album is filed in, relative to its music root.</param>
/// <param name="Format">What the provider says it sells (<c>FLAC 24/192</c>), a claim.</param>
/// <param name="BytesTotal">Estimated from the tracks' lengths until the provider has prepared them (<paramref name="BytesTotalIsEstimate"/>).</param>
/// <param name="SecondsLeft">By the speed of this run of fetching; null before there is one.</param>
/// <param name="ReplacesAlbumId">The held album this download replaces; null where it is new to the library.</param>
/// <param name="ReplacesFormat">What is held of that album, as <c>FLAC 16/44.1</c>.</param>
/// <param name="FiledAlbumId">The library's album for the filed files, once a scan has made one.</param>
public sealed record DownloadJob(
    Guid Id,
    string ProviderId,
    string AlbumId,
    string Artist,
    string Title,
    DownloadState State,
    double Progress,
    string? Message,
    IReadOnlyList<string> Held,
    string? FiledTo,
    DateTimeOffset Created,
    DateTimeOffset Updated,
    string? CoverUrl = null,
    string? Format = null,
    int? Year = null,
    long BytesDone = 0,
    long? BytesTotal = null,
    bool BytesTotalIsEstimate = false,
    int? SecondsLeft = null,
    string? ReplacesAlbumId = null,
    string? ReplacesFormat = null,
    string? FiledAlbumId = null);

public enum StartOutcome
{
    Started,
    NoSuchProvider,
    CannotDownload,
    NoSuchAlbum,
    NoSuchTrack,
    BadId,
    AlreadyActive,

    /// <summary>A replacement is refused while file writes are off, or no archive folder is configured.</summary>
    ReplacementNotAllowed,

    NoSuchHeldAlbum,

    /// <summary>The held album is not the one the provider offers.</summary>
    NotTheSameAlbum,

    /// <summary>The offer is no better than what is held, or has fewer tracks.</summary>
    NotAnUpgrade,
}

/// <param name="Job">The download started, or for <see cref="StartOutcome.AlreadyActive"/> the one already under way.</param>
/// <param name="Problem">Why a provider cannot download, where it said.</param>
public sealed record StartResult(StartOutcome Outcome, DownloadJob? Job = null, string? Problem = null);

public enum AnswerOutcome
{
    Done,
    NoSuchDownload,
    NotAsking,
}

public enum RetryOutcome
{
    Done,
    NoSuchDownload,

    /// <summary>Only a failed download is tried again.</summary>
    NotFailed,

    /// <summary>The album is being downloaded by another job.</summary>
    AlreadyActive,
}
