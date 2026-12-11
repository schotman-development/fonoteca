using System.Text.Json.Serialization;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

/// <summary>Whether MusicBrainz was asked and what it said; a library page shows what it has either way.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MusicBrainzState
{
    Known,

    /// <summary>The files state no MusicBrainz id, so there is nothing to ask.</summary>
    NoId,

    /// <summary>MusicBrainz has no such thing; asked again after a week.</summary>
    NotFound,

    /// <summary>MusicBrainz could not be asked, which is not kept.</summary>
    Unavailable,
}

/// <param name="Begin">Born or formed, partial as stated.</param>
/// <param name="BeginPlace">Where born or formed, as MusicBrainz names the area.</param>
/// <param name="Rating">Out of 5; null where nobody voted.</param>
/// <param name="Tags">Most voted first.</param>
public sealed record ArtistFacts(
    string Name,
    string? SortName,
    string? Type,
    string? Gender,
    string? Disambiguation,
    string? Country,
    string? Area,
    string? Begin,
    string? BeginPlace,
    string? End,
    bool Ended,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> Ipis,
    ArtistRating? Rating,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<ArtistLink> Links,
    IReadOnlyList<RelationshipGroup> Relationships);

public sealed record ArtistRating(double Value, int Votes);

/// <param name="Kind">Where a link goes, as the biography groups them: Official, Social, Streaming, Buy, Databases, Lyrics, Concerts, Images, Other.</param>
/// <param name="Type">MusicBrainz's own name of the relation.</param>
/// <param name="Ended">The address is no longer in use; shown, never offered as a link.</param>
public sealed record ArtistLink(string Kind, string Type, string Url, bool Ended);

public sealed record ArtistFactsAnswer(MusicBrainzState State, string? MusicBrainzId, ArtistFacts? Facts);
