using Fonoteca.Library.Browsing;
using Fonoteca.Library.Lists;
using Fonoteca.Library.Search;

namespace Fonoteca.OpenSubsonic.Tests;

/// <summary>One album by one artist in two roots' worth of folders, with a loose file in the first.</summary>
internal sealed class SampleLibrary : ILibraryFolders, ILibraryCatalogue, ILibraryLists, ILibrarySearch
{
    public static readonly DateTimeOffset Changed = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000);

    private static readonly DateTimeOffset Added = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static readonly ArtistReference Beatles = new("ar-1", "The Beatles");

    private static readonly Folder BeatlesFolder = new()
    {
        Id = "fo-1",
        Name = "The Beatles",
        Added = Added,
        HasCover = true,
    };

    private static readonly Folder RevolverFolder = new()
    {
        Id = "fo-2",
        ParentId = "fo-1",
        Name = "Revolver",
        Added = Added,
    };

    private static readonly Song Taxman = new()
    {
        Id = "so-1",
        Title = "Taxman",
        Added = Added,
        FolderId = "fo-2",
        Path = "The Beatles/Revolver/01 Taxman.flac",
        Size = 5_000_000_000,
        Suffix = "flac",
        ContentType = "audio/flac",
        Duration = TimeSpan.FromSeconds(159.6),
        BitRateKbps = 900,
        BitDepth = 16,
        SamplingRate = 44100,
        ChannelCount = 2,
        AlbumId = "al-1",
        Album = "Revolver",
        Artist = "The Beatles",
        ArtistId = "ar-1",
        Artists = [Beatles],
        AlbumArtist = "The Beatles",
        AlbumArtists = [Beatles],
        Composer = "George Harrison",
        Credits = [new Credit("performer", new ArtistReference("ar-2", "Paul McCartney"), "bass")],
        Track = 1,
        Disc = 2,
        Year = 1966,
        Bpm = 132,
        Comment = "mono",
        SortName = "taxman",
        Moods = ["wry"],
        Groupings = ["side one"],
        Genres = ["Rock", "Pop"],
        Isrcs = ["GBAYE0601498"],
        Works = [new SongWork("Taxman", "mb-work")],
        Movements = [new SongMovement("Allegro", 1, 4)],
        Loudness = new Loudness(-6.5, -7, 0.98, 0.99),
        Explicit = ExplicitStatus.Clean,
        MusicBrainzId = "mb-song",
        HasCover = true,
    };

    private static readonly Song Loose = new()
    {
        Id = "so-2",
        Title = "Loose",
        Added = Added,
        Path = "loose.mp3",
        Size = 100,
        Suffix = "mp3",
        ContentType = "audio/mpeg",
    };

    private static readonly AlbumSummary Revolver = new()
    {
        Id = "al-1",
        Name = "Revolver",
        SongCount = 1,
        Duration = TimeSpan.FromSeconds(159.6),
        Added = Added,
        Artist = "The Beatles",
        ArtistId = "ar-1",
        Artists = [Beatles],
        Year = 1966,
        ReleaseDate = new PartialDate(1966, 8),
        OriginalReleaseDate = new PartialDate(1966, 8, 5),
        Explicit = ExplicitStatus.Explicit,
        Genres = ["Rock"],
        RecordLabels = ["Parlophone"],
        DiscNames = [new DiscName(1, "Side one")],
        ReleaseTypes = ["Album"],
        IsCompilation = true,
        Version = "Mono",
        SortName = "revolver",
        Moods = ["bright"],
        MusicBrainzId = "mb-album",
        HasCover = true,
        Folder = new AlbumFolder("fo-2", "fo-1"),
    };

    /// <summary>An album whose files lie directly under a root.</summary>
    private static readonly AlbumSummary Rootless = new()
    {
        Id = "al-2",
        Name = "Rootless",
        SongCount = 1,
        Duration = TimeSpan.Zero,
        Added = Added,
    };

    private static readonly ArtistSummary BeatlesArtist = new()
    {
        Id = "ar-1",
        Name = "The Beatles",
        AlbumCount = 1,
        Roles = ["albumartist"],
        SortName = "Beatles, The",
        Disambiguation = "UK band",
        MusicBrainzId = "mb-artist",
    };

    /// <summary>An artist and an album the library knows nothing about beyond what it has to.</summary>
    private static readonly ArtistDetails Bare = new(
        new ArtistSummary { Id = "ar-bare", Name = "Bare", AlbumCount = 1 },
        [new AlbumSummary { Id = "al-bare", Name = "Bare", SongCount = 0, Duration = TimeSpan.Zero, Added = Added }]);

    /// <summary>The album's own folder, null where its folder holds other music too.</summary>
    public AlbumFolder? AlbumFolder { get; init; } = Revolver.Folder;

    private AlbumSummary Album => Revolver with { Folder = AlbumFolder };

    /// <summary>
    /// Makes everything here lie in the first root, so a scope without it finds nothing. Otherwise
    /// every scope finds everything, and only what was asked is noted.
    /// </summary>
    public bool LivesInFirstRoot { get; init; }

    /// <summary>The scope each list of roots' calls was given, in the order asked.</summary>
    public List<MusicScope> AskedScopes { get; } = [];

    public Task<IReadOnlyList<MusicRoot>> GetRootsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MusicRoot>>([new MusicRoot(1, "Music"), new MusicRoot(2, "More")]);

    public Task<DateTimeOffset> GetLastChangedAsync(CancellationToken cancellationToken) => Task.FromResult(Changed);

    public Task<FolderContents> GetRootContentsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        AskedScopes.Add(scope);
        return Task.FromResult(Holds(scope)
            ? new FolderContents([BeatlesFolder], [Loose])
            : new FolderContents([], []));
    }

    public Task<FolderListing?> FindFolderAsync(string folderId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(!Holds(scope) ? null : folderId switch
        {
            "fo-1" => new FolderListing(BeatlesFolder, new FolderContents([RevolverFolder], [Loose])),
            "fo-2" => new FolderListing(RevolverFolder, new FolderContents([], [Taxman])),
            _ => null,
        });

    public Task<IReadOnlyList<ArtistSummary>> GetArtistsAsync(MusicScope scope, CancellationToken cancellationToken)
    {
        AskedScopes.Add(scope);
        return Held(scope, BeatlesArtist);
    }

    public Task<ArtistDetails?> FindArtistAsync(string artistId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(!Holds(scope) ? null : artistId switch
        {
            "ar-1" => new ArtistDetails(BeatlesArtist, [Revolver]),
            "ar-bare" => Bare,
            _ => null,
        });

    public Task<AlbumDetails?> FindAlbumAsync(string albumId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(albumId == "al-1" && Holds(scope) ? new AlbumDetails(Album, [Taxman]) : null);

    public Task<Song?> FindSongAsync(string songId, MusicScope scope, CancellationToken cancellationToken) =>
        Task.FromResult(songId == "so-1" && Holds(scope) ? Taxman : null);

    public Task<IReadOnlyList<GenreCount>> GetGenresAsync(MusicScope scope, CancellationToken cancellationToken) =>
        Held(scope, new GenreCount("Rock", 12, 2));

    /// <summary>Every list query, in the order asked.</summary>
    public List<object> Queries { get; } = [];

    // Honours the selection by ids, a folder's id included; other selections give both albums.
    // The rootless album is given to the folder views too, so the surface's own filter shows.
    public Task<IReadOnlyList<AlbumSummary>> GetAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        IReadOnlyList<AlbumSummary> all = [Album, Rootless];
        var picked = query.Selection is AlbumSelection.Among among
            ? among.Ids.SelectMany(id => all.Where(album =>
                album.Id == id || (query.ForFolderViews && album.Folder?.Id == id)))
            : all;
        return Task.FromResult<IReadOnlyList<AlbumSummary>>(Holds(query.Scope) ? picked.Distinct().ToList() : []);
    }

    public Task<IReadOnlyList<Song>> GetRandomSongsAsync(RandomSongQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        return Held(query.Scope, Taxman);
    }

    public Task<IReadOnlyList<Song>> GetSongsByGenreAsync(GenreSongQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        return Held(query.Scope, Taxman);
    }

    public Task<IReadOnlyList<ArtistSummary>> FindArtistsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) => Found(ids, scope, id => id == "ar-1" ? BeatlesArtist : null);

    public Task<IReadOnlyList<Song>> FindSongsAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        Found(ids, scope, id => id switch
        {
            "so-1" when !Dropped.Contains(id) => Taxman,
            "so-2" when !Dropped.Contains(id) => Loose,
            _ => null,
        });

    /// <summary>Songs the library no longer holds.</summary>
    public HashSet<string> Dropped { get; } = [];

    public Task<IReadOnlyList<string>> GetSongIdsByArtistAsync(
        string artistId,
        MusicScope scope,
        CancellationToken cancellationToken) => SongsOf(artistId == "ar-1", scope);

    public Task<IReadOnlyList<string>> GetSongIdsByArtistNameAsync(
        string artistName,
        MusicScope scope,
        CancellationToken cancellationToken) => SongsOf(artistName == "The Beatles", scope);

    private Task<IReadOnlyList<string>> SongsOf(bool isBeatles, MusicScope scope)
    {
        AskedScopes.Add(scope);
        return Task.FromResult<IReadOnlyList<string>>(isBeatles && Holds(scope) ? ["so-1", "so-2"] : []);
    }

    public Task<IReadOnlyList<FoundFolder>> FindFoldersAsync(
        IReadOnlyList<string> ids,
        MusicScope scope,
        CancellationToken cancellationToken) => Found(ids, scope, id => id switch
        {
            "fo-1" => new FoundFolder(BeatlesFolder, IsAlbum: false),
            "fo-2" => new FoundFolder(RevolverFolder, IsAlbum: AlbumFolder?.Id == "fo-2"),
            _ => null,
        });

    private bool Holds(MusicScope scope) => !LivesInFirstRoot || scope.Holds(1);

    private Task<IReadOnlyList<T>> Held<T>(MusicScope scope, T found) =>
        Task.FromResult<IReadOnlyList<T>>(Holds(scope) ? [found] : []);

    private Task<IReadOnlyList<T>> Found<T>(IReadOnlyList<string> ids, MusicScope scope, Func<string, T?> find)
        where T : class
    {
        AskedScopes.Add(scope);
        return Task.FromResult<IReadOnlyList<T>>(Holds(scope) ? ids.Select(find).OfType<T>().ToList() : []);
    }

    // Searches record the query and give what there is, whatever the text.
    public Task<IReadOnlyList<ArtistSummary>> SearchArtistsAsync(SearchQuery query, CancellationToken stop) =>
        Searched(query, BeatlesArtist);

    public Task<IReadOnlyList<Song>> SearchSongsAsync(SearchQuery query, CancellationToken stop) =>
        Searched(query, Taxman);

    public Task<IReadOnlyList<Folder>> SearchArtistFoldersAsync(SearchQuery query, CancellationToken stop) =>
        Searched(query, BeatlesFolder);

    private Task<IReadOnlyList<T>> Searched<T>(SearchQuery query, T found)
    {
        Queries.Add(query);
        return Held(query.Scope, found);
    }
}
