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
}

/// <param name="Held">What the library holds that is this album, while <see cref="DownloadState.AwaitingAnswer"/>.</param>
/// <param name="FiledTo">The folder the album is filed in, relative to its music root.</param>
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
    DateTimeOffset Updated);

public enum StartOutcome
{
    Started,
    NoSuchProvider,
    CannotDownload,
    NoSuchAlbum,
    NoSuchTrack,
    BadId,
    AlreadyActive,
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
