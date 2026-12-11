using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Catalogue.MusicBrainz;
using Fonoteca.Library.Insights;
using Fonoteca.Library.Statistics;

namespace Fonoteca.WebApi.Tests;

/// <summary>
/// Every catalogue read at once. It knows one artist, "ar-1", and answers every list empty, so a test sees
/// what the endpoint asked for in <see cref="Scopes"/> and the queries, not what a library would answer.
/// </summary>
internal sealed class FakeCatalogue :
    ILibraryArtists, ILibraryAlbums, ILibrarySongs, ILibraryFiles, ILibraryFind,
    ILibraryStatistics, ILibraryMusicBrainz, ILibraryBiographies, ILibraryReleaseCalendar
{
    public ReleaseCalendarQuery? CalendarAsked { get; private set; }

    public List<MusicScope> Scopes { get; } = [];

    public ArtistListQuery? ArtistQuery { get; private set; }

    public AlbumListQuery? AlbumQuery { get; private set; }

    public SongListQuery? SongQuery { get; private set; }

    public FindQuery? Search { get; private set; }

    public IReadOnlyCollection<string>? FollowedAsked { get; private set; }

    public IReadOnlyCollection<WantedRelease>? WantedAsked { get; private set; }

    private static ArtistListEntry Artist(bool isFollowed) =>
        new(new ArtistSummary { Id = "ar-1", Name = "Björk", AlbumCount = 2 }, ["Electronic"], isFollowed);

    public Task<Page<ArtistListEntry>> GetListAsync(ArtistListQuery query, CancellationToken cancellationToken)
    {
        ArtistQuery = query;
        Scopes.Add(query.Scope);
        return Task.FromResult(new Page<ArtistListEntry>([Artist(query.FollowedNames.Contains("Björk"))], 1));
    }

    public Task<ArtistRecord?> FindAsync(string artistId, MusicScope scope, IReadOnlyCollection<string> followedNames, CancellationToken cancellationToken)
    {
        Scopes.Add(scope);
        FollowedAsked = followedNames;
        return Task.FromResult(artistId == "ar-1" ? new ArtistRecord(Artist(followedNames.Contains("Björk")), []) : null);
    }

    public Task<Page<AlbumListEntry>> GetListAsync(AlbumListQuery query, CancellationToken cancellationToken)
    {
        AlbumQuery = query;
        Scopes.Add(query.Scope);
        return Task.FromResult(new Page<AlbumListEntry>([], 0));
    }

    Task<AlbumRecord?> ILibraryAlbums.FindAsync(string albumId, MusicScope scope, CancellationToken cancellationToken)
    {
        Scopes.Add(scope);
        return Task.FromResult<AlbumRecord?>(null);
    }

    public Task<Page<SongListEntry>> GetListAsync(SongListQuery query, CancellationToken cancellationToken)
    {
        SongQuery = query;
        Scopes.Add(query.Scope);
        return Task.FromResult(new Page<SongListEntry>([], 0));
    }

    public Task<FolderPage?> FindFolderAsync(string? folderId, MusicScope scope, CancellationToken cancellationToken)
    {
        Scopes.Add(scope);
        return Task.FromResult<FolderPage?>(folderId is null or "fo-1" ? new FolderPage(folderId ?? "", "Music", "", [], true, []) : null);
    }

    public Task<FileRecord?> FindFileAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        Scopes.Add(scope);
        return Task.FromResult<FileRecord?>(null);
    }

    public Task<IReadOnlyList<SearchHit>> SearchAsync(FindQuery query, CancellationToken cancellationToken)
    {
        Search = query;
        Scopes.Add(query.Scope);
        return Task.FromResult<IReadOnlyList<SearchHit>>([]);
    }

    public Task<LibraryFigures> GetAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        Scopes.Add(scope);
        return Task.FromResult(new LibraryFigures(1, 2, 3, 4, 5, 6, 7, new QualitySplit(1, 1, 0), new LibraryHealth(new(1, 2), new(1, 2), new(1, 2))));
    }

    public Task<ArtistFactsAnswer?> FindArtistFactsAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(artistId == "ar-1" ? new ArtistFactsAnswer(MusicBrainzState.Unavailable, null, null) : null);

    public Task<DiscographyAnswer?> FindDiscographyAsync(string artistId, MusicScope scope, IReadOnlyCollection<WantedRelease> wanted, CancellationToken cancellationToken)
    {
        WantedAsked = wanted;
        return Task.FromResult(artistId == "ar-1" ? new DiscographyAnswer(MusicBrainzState.Known, []) : null);
    }

    public Task<EditionsAnswer?> FindEditionsAsync(string albumId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult<EditionsAnswer?>(null);

    Task<ArtistBiography?> ILibraryBiographies.FindAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(artistId == "ar-1" ? new ArtistBiography("Icelandic.", "https://en.wikipedia.org/wiki/Bj%C3%B6rk") : null);

    public Task<ReleaseCalendarAnswer> GetAsync(ReleaseCalendarQuery query, CancellationToken cancellationToken)
    {
        CalendarAsked = query;
        Scopes.Add(query.Scope);
        return Task.FromResult(new ReleaseCalendarAnswer(
            [new CalendarRelease("rg-1", "Debut", "Album", query.From, "ar-1", "Björk", false, true, false, null, false)],
            ArtistsNotYetAsked: 2));
    }
}
