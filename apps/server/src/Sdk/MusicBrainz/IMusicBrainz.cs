namespace Fonoteca.Sdk.MusicBrainz;

/// <summary>
/// What MusicBrainz says, by MusicBrainz id. A module's call waits on it at most once: answers are kept,
/// so asking again is free. Dates are as MusicBrainz states them, partial ("1969", "1969-09") included.
/// </summary>
public interface IMusicBrainz
{
    /// <summary>Null where MusicBrainz has no such artist. Throws <see cref="MusicBrainzUnavailableException"/> where it could not be asked.</summary>
    Task<MusicBrainzArtist?> FindArtistAsync(Guid artistId, CancellationToken cancellationToken);

    /// <summary>
    /// The artist as last kept, however old, and when it was asked; null where it was never asked. Never reaches MusicBrainz,
    /// so a screen that must answer at once can read what is there.
    /// </summary>
    Task<KeptArtist?> FindKeptArtistAsync(Guid artistId, CancellationToken cancellationToken);

    /// <summary>
    /// Asks again whatever is kept, for the artists whose release groups grow (a new record is a new group). Where MusicBrainz
    /// cannot be asked the kept answer stands and is returned; throws only where there is none.
    /// </summary>
    Task<MusicBrainzArtist?> AskArtistAgainAsync(Guid artistId, CancellationToken cancellationToken);

    /// <summary>A release with its media and track lists, lengths included. Null where there is no such release.</summary>
    Task<MusicBrainzRelease?> FindReleaseAsync(Guid releaseId, CancellationToken cancellationToken);

    /// <summary>A work with the recordings of it and who wrote it. Null where there is no such work.</summary>
    Task<MusicBrainzWork?> FindWorkAsync(Guid workId, CancellationToken cancellationToken);

    /// <summary>
    /// Releases matching a Lucene query as MusicBrainz's search takes it (<c>release:"Abbey Road" AND artist:Beatles</c>),
    /// best first. Not kept: a search is not an answer about one thing.
    /// </summary>
    Task<IReadOnlyList<MusicBrainzReleaseHit>> SearchReleasesAsync(string query, CancellationToken cancellationToken);
}

/// <summary>MusicBrainz could not be asked, or answered what cannot be read. Nothing is kept of it.</summary>
public sealed class MusicBrainzUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <param name="Artist">Null where MusicBrainz had no such artist when asked.</param>
public sealed record KeptArtist(MusicBrainzArtist? Artist, DateTimeOffset AskedAt);

/// <param name="Begin">Of the life-span: born or formed.</param>
/// <param name="Links">Every web address MusicBrainz holds for the artist, with what it is (<c>wikidata</c>, <c>official homepage</c>).</param>
/// <param name="ReleaseGroups">Every album, single and the rest the artist is credited on, in the order MusicBrainz gives.</param>
public sealed record MusicBrainzArtist(
    Guid Id,
    string Name,
    string? SortName,
    string? Type,
    string? Disambiguation,
    string? Country,
    string? Area,
    string? Begin,
    string? End,
    bool Ended,
    IReadOnlyList<MusicBrainzAlias> Aliases,
    IReadOnlyList<MusicBrainzLink> Links,
    IReadOnlyList<MusicBrainzArtistRelation> Relations,
    IReadOnlyList<MusicBrainzReleaseGroup> ReleaseGroups,
    string? Gender = null,
    string? BeginArea = null,
    IReadOnlyList<string>? Ipis = null,
    MusicBrainzRating? Rating = null,
    IReadOnlyList<MusicBrainzTag>? Tags = null,
    IReadOnlyList<MusicBrainzTag>? Genres = null,
    IReadOnlyList<MusicBrainzLabelRelation>? LabelRelations = null);

/// <param name="Value">Out of 5.</param>
public sealed record MusicBrainzRating(double Value, int Votes);

public sealed record MusicBrainzTag(string Name, int Count);

/// <summary>An artist's tie to a label: founded it, is published by it.</summary>
public sealed record MusicBrainzLabelRelation(
    string Type,
    string Direction,
    Guid LabelId,
    string LabelName,
    string? Begin,
    string? End,
    IReadOnlyList<string>? Attributes = null);

public sealed record MusicBrainzAlias(string Name, string? SortName, string? Locale, string? Type, bool IsPrimary);

/// <param name="Ended">MusicBrainz marks the address as no longer in use.</param>
public sealed record MusicBrainzLink(string Type, string Url, bool Ended = false);

/// <summary>
/// Another artist: a member of a group, a composer of a work. <see cref="Direction"/> is MusicBrainz's, <c>forward</c> or
/// <c>backward</c>. <see cref="Attributes"/> are the qualifiers it states (<c>electric guitar</c>, <c>original</c>).
/// </summary>
public sealed record MusicBrainzArtistRelation(
    string Type,
    string Direction,
    Guid ArtistId,
    string ArtistName,
    string? Begin,
    string? End,
    IReadOnlyList<string>? Attributes = null);

/// <param name="PrimaryType">Album, Single, EP, Broadcast, Other; null where MusicBrainz has not typed it.</param>
/// <param name="SecondaryTypes">Live, Compilation, Soundtrack and the rest.</param>
/// <param name="FirstReleaseDate">Partial as stated: never made a full date.</param>
public sealed record MusicBrainzReleaseGroup(
    Guid Id,
    string Title,
    string? PrimaryType,
    IReadOnlyList<string> SecondaryTypes,
    string? FirstReleaseDate);

/// <param name="ArtistCredit">As printed, joined: <c>Simon &amp; Garfunkel</c>.</param>
public sealed record MusicBrainzRelease(
    Guid Id,
    string Title,
    Guid? ReleaseGroupId,
    string? ReleaseGroupType,
    string? ArtistCredit,
    string? Status,
    string? Date,
    string? Country,
    string? Barcode,
    IReadOnlyList<MusicBrainzMedium> Media);

public sealed record MusicBrainzMedium(int Position, string? Format, string? Title, IReadOnlyList<MusicBrainzTrack> Tracks);

/// <param name="Position">1-based within the medium.</param>
/// <param name="Number">As printed, so <c>A1</c> on a vinyl.</param>
/// <param name="LengthMilliseconds">Null where MusicBrainz does not know it.</param>
public sealed record MusicBrainzTrack(int Position, string? Number, string Title, int? LengthMilliseconds, Guid? RecordingId);

public sealed record MusicBrainzWork(
    Guid Id,
    string Title,
    string? Type,
    IReadOnlyList<string> Languages,
    IReadOnlyList<MusicBrainzArtistRelation> Writers,
    IReadOnlyList<MusicBrainzWorkRecording> Recordings);

public sealed record MusicBrainzWorkRecording(Guid Id, string Title, int? LengthMilliseconds);

public sealed record MusicBrainzReleaseHit(
    Guid Id,
    string Title,
    string? ArtistCredit,
    string? Date,
    string? Country,
    int? TrackCount,
    int Score,
    Guid? ReleaseGroupId);
