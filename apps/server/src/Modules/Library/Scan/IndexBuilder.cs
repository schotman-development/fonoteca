using System.Globalization;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;

namespace Fonoteca.Library.Scan;

/// <summary>The whole index, made from what the files say and the images beside them.</summary>
internal sealed record LibraryIndex(
    IReadOnlyList<SongRow> Songs,
    IReadOnlyList<AlbumRow> Albums,
    IReadOnlyList<FolderRow> Folders,
    IReadOnlyList<ArtistRow> Artists);

/// <summary>Images by the directory they lie in, per root.</summary>
internal sealed record FolderImages(
    IReadOnlyDictionary<(int RootId, string Directory), string> Covers,
    IReadOnlyDictionary<(int RootId, string Directory), string> Portraits)
{
    /// <summary>
    /// These images and, where no image is known for a directory, the one the stored rows hold. For
    /// an index built before the whole library is read: rows not yet read again sit where they sat,
    /// and a folder that has since moved has no images in this walk.
    /// </summary>
    public FolderImages Keeping(LibraryIndex stored)
    {
        var covers = new Dictionary<(int, string), string>(Covers);
        foreach (var (rootId, image) in stored.Songs.Select(row => (row.RootId, row.CoverPath))
            .Concat(stored.Albums.Select(row => (row.RootId, row.CoverPath)))
            .Concat(stored.Folders.Select(row => (row.RootId, row.CoverPath))))
        {
            if (image is not null)
            {
                covers.TryAdd((rootId, LibraryPath.ParentOf(image)), image);
            }
        }

        var portraits = new Dictionary<(int, string), string>(Portraits);
        foreach (var artist in stored.Artists.Where(row => row.ImagePath is not null))
        {
            portraits.TryAdd((artist.ImageRootId!.Value, LibraryPath.ParentOf(artist.ImagePath!)), artist.ImagePath!);
        }

        return new FolderImages(covers, portraits);
    }
}

internal static class IndexBuilder
{
    private const string VariousArtists = "Various Artists";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aac"] = "audio/aac",
        ["aif"] = "audio/aiff",
        ["aiff"] = "audio/aiff",
        ["ape"] = "audio/ape",
        ["dsf"] = "audio/dsf",
        ["flac"] = "audio/flac",
        ["m4a"] = "audio/mp4",
        ["mp3"] = "audio/mpeg",
        ["oga"] = "audio/ogg",
        ["ogg"] = "audio/ogg",
        ["opus"] = "audio/ogg",
        ["wav"] = "audio/wav",
        ["wma"] = "audio/x-ms-wma",
        ["wv"] = "audio/wavpack",
    };

    public static LibraryIndex Build(IEnumerable<IndexedFile> files, FolderImages images)
    {
        var ordered = files.OrderBy(file => file.RootId).ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        var names = new ArtistNames(ordered.SelectMany(file => Everybody(file.Facts)));
        var albums = ordered
            .Where(file => file.Facts.Album is not null)
            .GroupBy(AlbumKey)
            .Select(group => new Album(group.Key, group.ToList()))
            .ToList();

        var albumRows = new List<AlbumRow>();
        var albumByFile = new Dictionary<IndexedFile, Album>(ReferenceEqualityComparer.Instance);
        var filesUnder = CountFilesUnder(ordered);
        foreach (var album in albums)
        {
            foreach (var file in album.Files)
            {
                albumByFile[file] = album;
            }

            albumRows.Add(ToAlbumRow(album, names, filesUnder, images));
        }

        var rowById = albumRows.ToDictionary(row => row.Id);
        var songs = ordered
            .Select(file => ToSongRow(
                file,
                albumByFile.GetValueOrDefault(file) is { } album ? rowById[album.Id] : null,
                names,
                images))
            .ToList();

        return new LibraryIndex(
            songs,
            albumRows,
            ToFolderRows(ordered, albumRows, images),
            ToArtistRows(ordered, albums, albumRows, names, images));
    }

    public static string FolderId(int rootId, string directory) => "fo-" + Text.Hash(rootId.ToString(CultureInfo.InvariantCulture), directory);

    private static (int RootId, string Directory, string Title) AlbumKey(IndexedFile file) =>
        (file.RootId, LibraryPath.AlbumDirectoryOf(file.Directory), Text.Fold(file.Facts.Album!));

    private static IEnumerable<NamedArtist> Everybody(FileFacts facts) =>
        facts.Artists
            .Concat(facts.AlbumArtists)
            .Concat(facts.Composers.Select(name => new NamedArtist(name)))
            .Concat(facts.Credits.Select(credit => new NamedArtist(credit.Name)));

    /// <summary>The billing of an album, and the artists it names.</summary>
    private static (string? Printed, IReadOnlyList<NamedArtist> Artists) AlbumBilling(List<IndexedFile> files)
    {
        var stated = files.Where(file => file.Facts.AlbumArtists.Count > 0).ToList();
        if (stated.Count > 0)
        {
            var billing = MostCommon(stated.Select(file => file.Facts.AlbumArtist ?? file.Facts.AlbumArtists[0].Name))!;
            var first = stated.First(file => (file.Facts.AlbumArtist ?? file.Facts.AlbumArtists[0].Name) == billing);
            return (billing, first.Facts.AlbumArtists);
        }

        return files.Select(file => file.Facts.Artist).Distinct().Count() == 1
            ? (files[0].Facts.Artist, files[0].Facts.Artists)
            : (VariousArtists, [new NamedArtist(VariousArtists)]);
    }

    private static AlbumRow ToAlbumRow(
        Album album,
        ArtistNames names,
        Dictionary<(int, string), int> filesUnder,
        FolderImages images)
    {
        var (rootId, directory, _) = album.Key;
        var facts = album.Files.Select(file => file.Facts).ToList();
        var songs = album.Files.DistinctBy(file => file.SongId).ToList();
        var name = MostCommon(facts.Select(each => each.Album))!;
        var (billing, artists) = AlbumBilling(album.Files);
        var references = References(artists, names);
        var sortName = MostCommon(facts.Select(each => each.AlbumSort));

        var own = LibraryPath.CommonDirectory(album.Files.Select(file => file.Directory));
        var isOwnFolder = own.Length > 0 && filesUnder[(rootId, own)] == album.Files.Count;
        var parent = LibraryPath.ParentOf(own);

        var cover = images.Covers.GetValueOrDefault((rootId, directory)) ?? images.Covers.GetValueOrDefault((rootId, own));
        var picture = album.Files.FirstOrDefault(file => file.Facts.HasPicture)?.Path;
        var releaseIds = facts.Select(each => each.ReleaseId).Distinct().ToList();
        var year = MostCommon(facts.Select(each => each.Date?.Year));
        var genres = Union(facts.SelectMany(each => each.Genres));

        var summary = new AlbumSummary
        {
            Id = album.Id,
            Name = name,
            SortName = sortName,
            SongCount = songs.Count,
            Duration = TimeSpan.FromTicks(songs.Sum(file => file.Facts.Duration?.Ticks ?? 0)),
            Added = album.Files.Min(file => file.Added),
            Version = MostCommon(facts.Select(each => each.Version)),
            Artist = billing,
            ArtistId = references.FirstOrDefault()?.Id,
            Artists = references,
            Year = year,
            ReleaseDate = MostCommon(facts.Select(each => each.ReleaseDate)),
            OriginalReleaseDate = MostCommon(facts.Select(each => each.OriginalReleaseDate)),
            Genres = genres,
            Moods = Union(facts.SelectMany(each => each.Moods)),
            ReleaseTypes = Union(facts.SelectMany(each => each.ReleaseTypes)),
            RecordLabels = Union(facts.SelectMany(each => each.RecordLabels)),
            DiscNames = facts
                .Where(each => each.DiscName is not null)
                .Select(each => new DiscName(each.Disc ?? 1, each.DiscName!))
                .DistinctBy(disc => disc.Disc)
                .OrderBy(disc => disc.Disc)
                .ToList(),
            IsCompilation = facts.Any(each => each.IsCompilation == true) ? true
                : facts.Any(each => each.IsCompilation == false) ? false
                : null,
            Explicit = facts.Any(each => each.Explicit == ExplicitStatus.Explicit) ? ExplicitStatus.Explicit
                : facts.Any(each => each.Explicit == ExplicitStatus.Clean) ? ExplicitStatus.Clean
                : null,
            MusicBrainzId = releaseIds is [{ } only] ? only : null,
            HasCover = cover is not null || picture is not null,
            Folder = isOwnFolder
                ? new AlbumFolder(FolderId(rootId, own), parent.Length == 0 ? null : FolderId(rootId, parent))
                : null,
        };

        return new AlbumRow
        {
            Id = album.Id,
            RootId = rootId,
            FolderId = summary.Folder?.Id,
            SortKey = Text.Fold(sortName ?? name),
            ArtistSortKey = Text.Fold(MostCommon(facts.Select(each => each.AlbumArtistSort)) ?? billing ?? ""),
            SearchText = Text.Fold($"{name} {billing}"),
            Year = year,
            Added = summary.Added,
            GenreKeys = genres.Select(Text.Fold).ToArray(),
            ArtistIds = references.Select(reference => reference.Id).ToArray(),
            CoverPath = cover,
            PicturePath = picture,
            Summary = summary,
        };
    }

    private static SongRow ToSongRow(IndexedFile file, AlbumRow? album, ArtistNames names, FolderImages images)
    {
        var facts = file.Facts;
        var directory = file.Directory;
        var cover = images.Covers.GetValueOrDefault((file.RootId, directory))
            ?? images.Covers.GetValueOrDefault((file.RootId, LibraryPath.AlbumDirectoryOf(directory)));
        var fileName = LibraryPath.NameOf(file.Path);
        var suffix = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var title = facts.Title ?? Path.GetFileNameWithoutExtension(fileName);
        var artists = References(facts.Artists, names);
        var albumArtists = album?.Summary.Artists ?? References(facts.AlbumArtists, names);
        var albumArtist = album?.Summary.Artist ?? facts.AlbumArtist;
        var folderId = directory.Length == 0 ? null : FolderId(file.RootId, directory);

        var song = new Song
        {
            Id = file.SongId,
            Title = title,
            SortName = facts.TitleSort,
            Added = file.Added,
            FolderId = folderId,
            Path = file.Path,
            Size = file.Size,
            Suffix = suffix,
            ContentType = ContentTypes.GetValueOrDefault(suffix, "application/octet-stream"),
            Duration = facts.Duration,
            BitRateKbps = facts.BitRateKbps,
            BitDepth = facts.BitDepth,
            SamplingRate = facts.SamplingRate,
            ChannelCount = facts.ChannelCount,
            AlbumId = album?.Id,
            Album = album?.Summary.Name,
            Artist = facts.Artist,
            ArtistId = artists.FirstOrDefault()?.Id,
            Artists = artists,
            AlbumArtist = albumArtist,
            AlbumArtists = albumArtists,
            Composer = facts.Composers.Count == 0 ? null : string.Join(", ", facts.Composers),
            Credits = facts.Credits
                .Select(credit => new Credit(
                    credit.Role,
                    References([new NamedArtist(credit.Name)], names)[0],
                    credit.SubRole))
                .ToList(),
            Track = facts.Track,
            Disc = facts.Disc,
            Year = facts.Date?.Year,
            Bpm = facts.Bpm,
            Comment = facts.Comment,
            Genres = facts.Genres,
            Moods = facts.Moods,
            Groupings = facts.Groupings,
            Isrcs = facts.Isrcs,
            Works = facts.Works,
            Movements = facts.Movements,
            Loudness = facts.Loudness,
            Explicit = facts.Explicit,
            MusicBrainzId = facts.RecordingId,
            HasCover = facts.HasPicture || cover is not null,
        };

        return new SongRow
        {
            Key = Text.Hash(file.RootId.ToString(CultureInfo.InvariantCulture), file.Path),
            RootId = file.RootId,
            Path = file.Path,
            SongId = file.SongId,
            AlbumId = album?.Id,
            FolderId = folderId,
            Size = file.Size,
            Modified = file.Modified,
            Added = file.Added,
            Disc = facts.Disc ?? 1,
            Track = facts.Track ?? 0,
            Year = facts.Date?.Year,
            Genres = facts.Genres.ToArray(),
            GenreKeys = facts.Genres.Select(Text.Fold).ToArray(),
            ArtistIds = Everybody(facts)
                .Select(names.IdOf)
                .Concat(albumArtists.Select(reference => reference.Id))
                .Distinct()
                .ToArray(),
            TitleKey = Text.Fold(title),
            ArtistKey = Text.Fold(facts.Artist ?? ""),
            SearchText = Text.Fold($"{title} {album?.Summary.Name} {facts.Artist} {albumArtist}"),
            CoverPath = cover,
            Song = song,
            Facts = facts,
        };
    }

    private static List<FolderRow> ToFolderRows(
        List<IndexedFile> files,
        List<AlbumRow> albums,
        FolderImages images)
    {
        var added = new Dictionary<(int RootId, string Directory), DateTimeOffset>();
        foreach (var file in files)
        {
            for (var directory = file.Directory; directory.Length > 0; directory = LibraryPath.ParentOf(directory))
            {
                var key = (file.RootId, directory);
                added[key] = added.TryGetValue(key, out var earlier) && earlier < file.Added ? earlier : file.Added;
            }
        }

        var albumByFolder = albums.Where(album => album.FolderId is not null).ToDictionary(album => album.FolderId!);
        return added
            .Select(folder =>
            {
                var (rootId, directory) = folder.Key;
                var id = FolderId(rootId, directory);
                var parent = LibraryPath.ParentOf(directory);
                var name = LibraryPath.NameOf(directory);
                var album = albumByFolder.GetValueOrDefault(id);
                return new FolderRow
                {
                    Id = id,
                    RootId = rootId,
                    ParentId = parent.Length == 0 ? null : FolderId(rootId, parent),
                    Path = directory,
                    Name = name,
                    SortKey = Text.Fold(name),
                    Added = folder.Value,
                    IsAlbum = album is not null,
                    CoverPath = images.Covers.GetValueOrDefault(folder.Key) ?? album?.CoverPath,
                    PicturePath = album?.PicturePath,
                };
            })
            .ToList();
    }

    private static List<ArtistRow> ToArtistRows(
        List<IndexedFile> files,
        List<Album> albums,
        List<AlbumRow> albumRows,
        ArtistNames names,
        FolderImages images)
    {
        var seen = new List<(string Id, int RootId, NamedArtist Artist, string? Role, string? SortName)>();
        void See(int rootId, IReadOnlyList<NamedArtist> artists, string? role, string? sortName) =>
            seen.AddRange(artists.Select(artist =>
                (names.IdOf(artist), rootId, artist, role, artists.Count == 1 ? sortName : null)));

        foreach (var file in files)
        {
            See(file.RootId, file.Facts.Artists, "artist", file.Facts.ArtistSort);
            See(file.RootId, file.Facts.AlbumArtists, "albumartist", file.Facts.AlbumArtistSort);
            See(file.RootId, file.Facts.Composers.Select(name => new NamedArtist(name)).ToList(), "composer", null);
            See(file.RootId, file.Facts.Credits.Select(credit => new NamedArtist(credit.Name)).ToList(), null, null);
        }

        // An album without an album artist tag still has somebody it is filed under.
        foreach (var album in albums)
        {
            See(album.Key.RootId, AlbumBilling(album.Files).Artists, "albumartist", null);
        }

        var portraits = new Dictionary<string, (int RootId, string Path)>();
        foreach (var (album, row) in albums.Zip(albumRows))
        {
            // The artist's own folder is the one the album's lies in.
            var folder = LibraryPath.ParentOf(album.Key.Directory);
            if (folder.Length > 0 && images.Portraits.GetValueOrDefault((row.RootId, folder)) is { } portrait
                && row.ArtistIds is [var only])
            {
                portraits.TryAdd(only, (row.RootId, portrait));
            }
        }

        return seen
            .GroupBy(each => each.Id)
            .Select(artist =>
            {
                var name = MostCommon(artist.Select(each => each.Artist.Name))!;
                var sortName = MostCommon(artist.Select(each => each.SortName));
                var hasPortrait = portraits.TryGetValue(artist.Key, out var portrait);
                return new ArtistRow
                {
                    Id = artist.Key,
                    SortKey = Text.Fold(sortName ?? name),
                    SearchText = Text.Fold(name),
                    ImageRootId = hasPortrait ? portrait.RootId : null,
                    ImagePath = hasPortrait ? portrait.Path : null,
                    Parts = artist
                        .GroupBy(each => each.RootId)
                        .OrderBy(root => root.Key)
                        .Select(root => new ArtistPart(
                            root.Key,
                            MostCommon(root.Select(each => each.Artist.Name))!,
                            MostCommon(root.Select(each => each.SortName)),
                            MostCommon(root.Select(each => each.Artist.MusicBrainzId?.ToLowerInvariant())),
                            root.Select(each => each.Role).OfType<string>().Distinct().Order().ToList(),
                            root.Count()))
                        .ToList(),
                    Summary = new ArtistSummary
                    {
                        Id = artist.Key,
                        Name = name,
                        AlbumCount = 0,
                        SortName = sortName,
                        MusicBrainzId = names.MusicBrainzIdOf(artist.First().Artist),
                        Roles = artist.Select(each => each.Role).OfType<string>().Distinct().Order().ToList(),
                        HasCover = hasPortrait,
                    },
                };
            })
            .ToList();
    }

    private static List<ArtistReference> References(IReadOnlyList<NamedArtist> artists, ArtistNames names) =>
        artists
            .Select(artist => new ArtistReference(names.IdOf(artist), artist.Name))
            .DistinctBy(reference => reference.Id)
            .ToList();

    private static Dictionary<(int, string), int> CountFilesUnder(List<IndexedFile> files)
    {
        var counts = new Dictionary<(int, string), int>();
        foreach (var file in files)
        {
            for (var directory = file.Directory; directory.Length > 0; directory = LibraryPath.ParentOf(directory))
            {
                counts[(file.RootId, directory)] = counts.GetValueOrDefault((file.RootId, directory)) + 1;
            }
        }

        return counts;
    }

    /// <summary>Of the values stated, the one most files state; the first among equals.</summary>
    private static T? MostCommon<T>(IEnumerable<T?> values) =>
        values.Where(value => value is not null)
            .GroupBy(value => value)
            .OrderByDescending(group => group.Count())
            .Select(group => group.Key)
            .FirstOrDefault();

    private static List<string> Union(IEnumerable<string> values) =>
        values.GroupBy(value => value).OrderByDescending(group => group.Count()).Select(group => group.Key).ToList();

    private sealed record Album((int RootId, string Directory, string Title) Key, List<IndexedFile> Files)
    {
        public string Id { get; } = "al-" + Text.Hash(Key.RootId.ToString(CultureInfo.InvariantCulture), Key.Directory, Key.Title);
    }
}
