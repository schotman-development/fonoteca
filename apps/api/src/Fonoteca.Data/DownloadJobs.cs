namespace Fonoteca.Data;

/// <summary>
/// An album a person asked a provider for, from the press of the button to the
/// moment it is in the library (ADR 0023).
/// </summary>
/// <remarks>
/// <b>The rows are the worklist</b>, the shape ADR 0007 gave every pass: the
/// worker holds nothing in memory that this table does not, so a restart on
/// either side of the provider boundary resumes where the row says. A provider
/// that forgot its own preparation (a restart without state) fails the row,
/// which asking again resolves — the files already landed are found by name.
///
/// Everything a person could be asked about — which folder is held, whether
/// the offer is an upgrade, whether to replace on a doubt — is decided
/// <i>before</i> the row exists, in the request. What is stored is the answer,
/// so nobody is needed later.
/// </remarks>
public sealed class DownloadJob
{
    public required Guid Id { get; init; }

    /// <summary>The configured provider's id, as in <c>Fonoteca:Acquisition:Providers</c>.</summary>
    public required string Provider { get; init; }

    public required string AlbumId { get; init; }

    /// <summary>What the person saw, kept for the shelf: the provider's album is not asked again to draw it.</summary>
    public required string Title { get; init; }

    public string? Artist { get; init; }

    public DownloadJobKind Kind { get; init; }

    /// <summary>The one track a <see cref="DownloadJobKind.Track"/> fetches.</summary>
    public string? TrackId { get; init; }

    /// <summary>The library folder this replaces, decided in the request; null for a new album.</summary>
    public string? HeldFolder { get; init; }

    /// <summary>How many files <see cref="HeldFolder"/> held then, so a folder that grew is refused.</summary>
    public int HeldFiles { get; init; }

    public bool Confirmed { get; init; }

    /// <summary>Who pressed the button; journalled as the actor of every write the import makes.</summary>
    public required string ActorId { get; init; }

    public DownloadJobState State { get; set; }

    /// <summary>The provider's own preparation, 0 to 1.</summary>
    public double Progress { get; set; }

    public string? Message { get; set; }

    /// <summary>Set once the provider has accepted the request; its restart-proof handle.</summary>
    public string? ProviderDownloadId { get; set; }

    /// <summary>The <c>AlbumUpgrade</c> the import produced, as JSON, once it is over.</summary>
    public string? ResultJson { get; set; }

    public DateTimeOffset CreatedUtc { get; init; }

    public DateTimeOffset UpdatedUtc { get; set; }
}

public enum DownloadJobKind
{
    Album = 0,
    Track = 1,
}

public enum DownloadJobState
{
    /// <summary>Accepted; the provider has not been asked yet.</summary>
    Queued = 0,

    /// <summary>The provider is getting it ready: a torrent downloading, a video being fetched.</summary>
    Preparing = 1,

    /// <summary>Ready; waiting for the library, then copying into it and filing.</summary>
    Importing = 2,

    Done = 3,

    Failed = 4,

    Cancelled = 5,
}
