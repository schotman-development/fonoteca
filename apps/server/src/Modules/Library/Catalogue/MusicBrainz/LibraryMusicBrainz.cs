using Fonoteca.Library.Browsing;
using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Catalogue.MusicBrainz;

internal sealed class LibraryMusicBrainz(ILibraryCatalogue catalogue, IMusicBrainz musicBrainz) : ILibraryMusicBrainz
{
    public async Task<ArtistFactsAnswer?> FindArtistFactsAsync(string artistId, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await catalogue.FindArtistAsync(artistId, scope, cancellationToken).ConfigureAwait(false) is not { } details)
        {
            return null;
        }

        var (state, artist) = await AskAsync(details.Artist.MusicBrainzId, cancellationToken).ConfigureAwait(false);
        return new ArtistFactsAnswer(state, details.Artist.MusicBrainzId, artist is null ? null : ToFacts(artist));
    }

    public async Task<DiscographyAnswer?> FindDiscographyAsync(
        string artistId,
        MusicScope scope,
        IReadOnlyCollection<WantedRelease> wanted,
        CancellationToken cancellationToken)
    {
        if (await catalogue.FindArtistAsync(artistId, scope, cancellationToken).ConfigureAwait(false) is not { } details)
        {
            return null;
        }

        var (state, artist) = await AskAsync(details.Artist.MusicBrainzId, cancellationToken).ConfigureAwait(false);
        return new DiscographyAnswer(
            state,
            artist is null ? [] : Discography.Group(artist.ReleaseGroups, details.Albums, ByThisArtist(wanted, details.Artist)));
    }

    public async Task<EditionsAnswer?> FindEditionsAsync(string albumId, MusicScope scope, CancellationToken cancellationToken)
    {
        if (await catalogue.FindAlbumAsync(albumId, scope, cancellationToken).ConfigureAwait(false) is not { } details)
        {
            return null;
        }

        var album = details.Album;
        var (state, release) = Guid.TryParse(album.MusicBrainzId, out var id)
            ? await FindReleaseAsync(id, cancellationToken).ConfigureAwait(false)
            : (MusicBrainzState.NoId, null);
        var stated = album.ReleaseDate ?? (album.Year is { } year ? new PartialDate(year) : null);
        var held = new Edition(
            album.MusicBrainzId,
            release?.Date ?? Stated(stated),
            album.Year,
            album.RecordLabels,
            release?.Country,
            release?.Barcode,
            release?.Status,
            release is null ? null : MediumText.Of(release.Media),
            release?.Media.Sum(medium => medium.Tracks.Count),
            details.Songs.Count,
            IsHeld: true);
        return new EditionsAnswer(state, [held], OtherEditionsKnown: false);
    }

    private static IEnumerable<string> ByThisArtist(IReadOnlyCollection<WantedRelease> wanted, ArtistSummary artist) =>
        wanted.Where(release => Text.Fold(release.Artist) == Text.Fold(artist.Name)).Select(release => release.Title);

    private static string? Stated(PartialDate? date) =>
        date is null ? null
        : date.Month is null ? $"{date.Year:0000}"
        : date.Day is null ? $"{date.Year:0000}-{date.Month:00}"
        : $"{date.Year:0000}-{date.Month:00}-{date.Day:00}";

    private async Task<(MusicBrainzState State, MusicBrainzArtist? Artist)> AskAsync(string? musicBrainzId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(musicBrainzId, out var id))
        {
            return (MusicBrainzState.NoId, null);
        }

        try
        {
            return await musicBrainz.FindArtistAsync(id, cancellationToken).ConfigureAwait(false) is { } artist
                ? (MusicBrainzState.Known, artist)
                : (MusicBrainzState.NotFound, null);
        }
        catch (MusicBrainzUnavailableException)
        {
            return (MusicBrainzState.Unavailable, null);
        }
    }

    private async Task<(MusicBrainzState State, MusicBrainzRelease? Release)> FindReleaseAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            return await musicBrainz.FindReleaseAsync(id, cancellationToken).ConfigureAwait(false) is { } release
                ? (MusicBrainzState.Known, release)
                : (MusicBrainzState.NotFound, null);
        }
        catch (MusicBrainzUnavailableException)
        {
            return (MusicBrainzState.Unavailable, null);
        }
    }

    private static ArtistFacts ToFacts(MusicBrainzArtist artist) =>
        new(
            artist.Name,
            artist.SortName,
            artist.Type,
            artist.Gender,
            artist.Disambiguation,
            artist.Country,
            artist.Area,
            artist.Begin,
            artist.BeginArea,
            artist.End,
            artist.Ended,
            [.. artist.Aliases.Select(alias => alias.Name).Distinct()],
            artist.Ipis ?? [],
            artist.Rating is { Votes: > 0 } rating ? new ArtistRating(rating.Value, rating.Votes) : null,
            [.. (artist.Genres ?? []).Select(genre => genre.Name)],
            [.. (artist.Tags ?? []).Select(tag => tag.Name)],
            [.. artist.Links.Select(ArtistLinks.Of)],
            ArtistRelationships.Group(artist.Relations, artist.LabelRelations ?? []));
}
