namespace Fonoteca.Acquisition.Storage;

/// <summary>
/// What one provider offered as a held album, asked about by its artist and title. Keyed on the
/// library's album id, so a retagged album is asked about again; the rows of albums the library no
/// longer holds are never read.
/// </summary>
internal sealed class UpgradeMatchRow
{
    public string AlbumId { get; set; } = "";
    public string ProviderId { get; set; } = "";

    /// <summary>When the provider was last asked, answered or not, so an album it failed on goes to the back of the line.</summary>
    public DateTimeOffset Attempted { get; set; }

    /// <summary>When the provider last answered; null where it has not yet. An answer of "nothing" is an answer.</summary>
    public DateTimeOffset? Answered { get; set; }

    /// <summary>The <c>OfferedAlbumSummary</c> that is the album; null where the provider has none.</summary>
    public string? OfferJson { get; set; }

    public string? Problem { get; set; }
}
