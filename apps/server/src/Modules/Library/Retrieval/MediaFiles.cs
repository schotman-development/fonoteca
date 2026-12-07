using ATL;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Fonoteca.Library.Radio;
using Fonoteca.Library.Scan;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Retrieval;

internal sealed class MediaFiles(LibraryOptions options, IDbContextFactory<LibraryDbContext> database)
    : IMediaFiles, IDisposable
{
    private readonly SemaphoreSlim _scaling = new(Environment.ProcessorCount);

    public async Task<SongFile?> FindSongFileAsync(
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (await FindRowAsync(songId, scope, cancellationToken).ConfigureAwait(false) is not { } row
            || FullPath(row.RootId, row.Path) is not { } path)
        {
            return null;
        }

        return new SongFile(path, row.Song.Suffix, row.Song.ContentType, row.Song.BitRateKbps, row.Song.Duration)
        {
            Codec = row.Facts.Codec,
            Profile = row.Facts.Profile,
            Channels = row.Facts.ChannelCount,
            SampleRate = row.Facts.SamplingRate,
            BitDepth = row.Facts.BitDepth,
        };
    }

    public async Task<CoverImage?> FindCoverAsync(
        string coverId,
        int? size,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (await FindSourceAsync(coverId, scope, cancellationToken).ConfigureAwait(false) is not { } source
            || FullPath(source.RootId, source.Path) is not { } path)
        {
            return null;
        }

        var content = source.IsEmbedded ? ReadEmbedded(path) : ReadImage(path);
        if (content is null || Images.ContentTypeOf(content) is not { } contentType)
        {
            return null;
        }

        var changed = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
        if (size is not > 0)
        {
            return new CoverImage(content, contentType, changed);
        }

        await _scaling.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var scaled = await Images
                .ScaleAsync(options.FfmpegPath, content, contentType, size.Value, cancellationToken)
                .ConfigureAwait(false);
            return scaled is { } smaller
                ? new CoverImage(smaller.Content, smaller.ContentType, changed)
                : new CoverImage(content, contentType, changed);
        }
        finally
        {
            _scaling.Release();
        }
    }

    public async Task<SongLyrics?> FindLyricsAsync(
        string? artist,
        string? title,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var titleKey = Text.Fold(title);
        var songs = context.FirstCopies(scope).Where(song => song.TitleKey == titleKey);
        if (!string.IsNullOrWhiteSpace(artist))
        {
            var artistKey = Text.Fold(artist);
            songs = songs.Where(song => song.ArtistKey == artistKey);
        }

        foreach (var row in await songs.InLibraryOrder().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await ReadLyricsAsync(row, cancellationToken).ConfigureAwait(false) is [var first, ..])
            {
                return new SongLyrics(
                    row.Song.Artist ?? "",
                    row.Song.Title,
                    string.Join('\n', first.Lines.Select(line => line.Text)));
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<LyricsTrack>?> FindSongLyricsAsync(
        string songId,
        MusicScope scope,
        CancellationToken cancellationToken) =>
        await FindRowAsync(songId, scope, cancellationToken).ConfigureAwait(false) is { } row
            ? await ReadLyricsAsync(row, cancellationToken).ConfigureAwait(false)
            : null;

    public void Dispose() => _scaling.Dispose();

    private async Task<SongRow?> FindRowAsync(string songId, MusicScope scope, CancellationToken cancellationToken)
    {
        songId = Text.Askable(songId);
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await context.FirstCopies(scope)
            .AsNoTracking()
            .SingleOrDefaultAsync(song => song.SongId == songId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<LyricsTrack>> ReadLyricsAsync(SongRow row, CancellationToken cancellationToken)
    {
        if (FullPath(row.RootId, row.Path) is not { } path)
        {
            return [];
        }

        try
        {
            var audio = await Ffprobe.DescribeAsync(options.FfprobePath, path, cancellationToken).ConfigureAwait(false);
            return LyricsReader.Read(path, audio.Tags);
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like; a file they cannot read has no lyrics.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return [];
        }
    }

    /// <summary>The file's place on disk, null where it is not there.</summary>
    private string? FullPath(int rootId, string path)
    {
        var root = options.Roots.FirstOrDefault(each => each.Id == rootId);
        var full = root is null ? null : Path.GetFullPath(Path.Combine(root.Path, path));
        return File.Exists(full) ? full : null;
    }

    /// <summary>
    /// Where the picture of a cover id lies. Ids say by their start what they name, and a scope that
    /// does not hold the thing finds nothing.
    /// </summary>
    private async Task<Source?> FindSourceAsync(string id, MusicScope scope, CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        id = Text.Askable(id);
        switch (id.Split('-')[0])
        {
            case "so":
                var song = await FindRowAsync(id, scope, cancellationToken).ConfigureAwait(false);
                return song is null ? null
                    : song.Facts.HasPicture ? new Source(song.RootId, song.Path, true)
                    : From(song.RootId, song.CoverPath, null);
            case "al":
                var album = await context.Albums.Within(scope)
                    .AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
                    .ConfigureAwait(false);
                return album is null ? null : From(album.RootId, album.CoverPath, album.PicturePath);
            case "fo":
                var folder = await context.Folders.Within(scope)
                    .AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
                    .ConfigureAwait(false);
                return folder is null ? null : From(folder.RootId, folder.CoverPath, folder.PicturePath);
            case "ar":
                var artist = await context.Artists.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
                    .ConfigureAwait(false);
                return artist?.ImageRootId is { } rootId && scope.Holds(rootId)
                    ? From(rootId, artist.ImagePath, null)
                    : null;
            case "ir":
                // Stations lie in no scope, as the stations themselves do.
                return options.Roots is [var first, ..] && XspfRadioStations.LogoPathOf(id) is { } logo
                    ? new Source(first.Id, logo, false)
                    : null;
            default:
                return null;
        }
    }

    private static Source? From(int rootId, string? imagePath, string? songPath) =>
        imagePath is not null ? new Source(rootId, imagePath, false)
        : songPath is not null ? new Source(rootId, songPath, true)
        : null;

    private static byte[]? ReadImage(string path) =>
        new FileInfo(path).Length <= Images.LargestBytes ? File.ReadAllBytes(path) : null;

    private static byte[]? ReadEmbedded(string path)
    {
        try
        {
            var pictures = new Track(path).EmbeddedPictures;
            var picture = pictures.FirstOrDefault(each => each.PicType == PictureInfo.PIC_TYPE.Front)
                ?? pictures.FirstOrDefault();
            return picture?.PictureData is { Length: <= Images.LargestBytes } data ? data : null;
        }
#pragma warning disable CA1031 // Tag parsers throw whatever they like; a file they cannot read has no picture.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private sealed record Source(int RootId, string Path, bool IsEmbedded);
}
