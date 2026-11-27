using System.Globalization;
using Fonoteca.Data;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Domain.Catalogue;
using Fonoteca.Ingest;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fonoteca.Api.Subsonic;

/// <summary>
/// The booklets that sit beside an album's music: Fonoteca's own
/// <c>fonotecaBooklets</c> extension, version 1 (client issue #116), since the
/// protocol has no such call.
/// </summary>
/// <remarks>
/// A booklet is a file in the album's folder (or one of its disc folders) that
/// <see cref="BookletFiles"/> recognises — the PDFs and scans the tag write puts
/// there (ADR 0015) and any a person added. Its id (<c>bk-</c>) carries the
/// library-relative path like a folder id does, so the three calls take an id
/// and never a path; the path is believed only where it is a booklet by name
/// and an album folder (<c>Artist/Album</c>) the catalogue holds music in, which keeps the id
/// from naming any other file of the library. <c>getBookletPage</c> draws a PDF's
/// page as a JPEG so no client needs a renderer; an image is scaled the same
/// way. <c>getBookletFile</c> is the file as it is, under the download role.
/// </remarks>
public static partial class SubsonicEndpoints
{
    private const int DefaultBookletPageSize = 1200;
    private const int LargestBookletPageSize = 4000;

    private static readonly TimeSpan BookletPageCountStaysFor = TimeSpan.FromHours(1);

    private static async Task<IResult> GetAlbumBooklets(
        HttpContext http,
        FonotecaDbContext db,
        FileSystemAudioFileStore store,
        PdfPageRenderer renderer,
        IMemoryCache cache,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsAlbum(Text(http, "id")) is not { } album) return SubsonicResult.Error(70, "No such album.");

        var paths = await db.MediaFiles
            .AsNoTracking()
            .Where(file => file.ReleaseGroupId == album)
            .Select(file => file.Path)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (paths.Count == 0 && !await db.ReleaseGroups.AnyAsync(group => group.Id == album, cancellationToken).ConfigureAwait(false))
        {
            return SubsonicResult.Error(70, "No such album.");
        }

        var folders = paths
            .SelectMany(path => new[] { AlbumFolder.Of(path), DirectoryOf(path) })
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var booklets = BookletFiles.In(folders.SelectMany(folder => FilesIn(store, folder)));

        var shown = new List<(FolderBooklet File, long Size, int? Pages)>();

        foreach (var booklet in booklets)
        {
            if (Facts(store, booklet.Path) is not { } info) continue;

            var pages = BookletFiles.IsPdf(booklet)
                ? await PagesOfAsync(cache, renderer, info, cancellationToken).ConfigureAwait(false)
                : null;

            shown.Add((booklet, info.Length, pages));
        }

        return SubsonicResult.Ok("albumBooklets", result =>
        {
            result.Attr("albumId", SubsonicIds.Album(album));
            result.Children("item", shown, (item, entry) =>
            {
                item.Attr("id", SubsonicIds.Booklet(entry.File.Path));
                item.Attr("name", entry.File.Name);
                item.Attr("kind", entry.File.Kind.ToString().ToLowerInvariant());
                item.Attr("contentType", entry.File.MediaType);
                item.Attr("size", entry.Size);
                item.Attr("pages", entry.Pages);
            });
        });
    }

    private static async Task<IResult> GetBookletFile(
        HttpContext http,
        FonotecaDbContext db,
        FileSystemAudioFileStore store,
        CancellationToken cancellationToken)
    {
        if (!May(http, AccountRoles.Download)) return NotAuthorized();

        if (await HeldBookletAsync(http, db, store, cancellationToken).ConfigureAwait(false) is not { } held)
        {
            return SubsonicResult.Error(70, "No such booklet.");
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";

        return TypedResults.PhysicalFile(
            held.Info.FullName,
            held.Booklet.MediaType,
            fileDownloadName: held.Info.Name,
            lastModified: new DateTimeOffset(held.Info.LastWriteTimeUtc),
            entityTag: null,
            enableRangeProcessing: true);
    }

    private static async Task<IResult> GetBookletPage(
        HttpContext http,
        FonotecaDbContext db,
        FileSystemAudioFileStore store,
        PdfPageRenderer renderer,
        FfmpegCoverScaler scaler,
        IMemoryCache cache,
        CancellationToken cancellationToken)
    {
        if (await HeldBookletAsync(http, db, store, cancellationToken).ConfigureAwait(false) is not { } held)
        {
            return SubsonicResult.Error(70, "No such booklet.");
        }

        var size = Number(http, "size", DefaultBookletPageSize, LargestBookletPageSize);

        if (size == 0) size = DefaultBookletPageSize;

        var modified = new DateTimeOffset(held.Info.LastWriteTimeUtc);

        if (!BookletFiles.IsPdf(held.Booklet))
        {
            var scaled = await scaler
                .ScaleAsync(await File.ReadAllBytesAsync(held.Info.FullName, cancellationToken).ConfigureAwait(false), size, cancellationToken)
                .ConfigureAwait(false);

            return scaled is null
                ? TypedResults.PhysicalFile(held.Info.FullName, held.Booklet.MediaType, lastModified: modified)
                : TypedResults.File(scaled, "image/jpeg", lastModified: modified);
        }

        var page = Number(http, "page", 1, int.MaxValue);

        if (page < 1) return SubsonicResult.Error(70, "No such page.");

        if (await PagesOfAsync(cache, renderer, held.Info, cancellationToken).ConfigureAwait(false) is { } pages && page > pages)
        {
            return SubsonicResult.Error(70, "No such page.");
        }

        var drawn = await renderer.RenderAsync(held.Info.FullName, page, size, cancellationToken).ConfigureAwait(false);

        return drawn is null
            ? SubsonicResult.Error(0, "The page could not be drawn.")
            : TypedResults.File(drawn, "image/jpeg", lastModified: modified);
    }

    /// <summary>The booklet an id names: a booklet by its name, in an album folder the catalogue holds music in, on disk.</summary>
    private static async Task<(FolderBooklet Booklet, FileInfo Info)?> HeldBookletAsync(
        HttpContext http,
        FonotecaDbContext db,
        FileSystemAudioFileStore store,
        CancellationToken cancellationToken)
    {
        if (SubsonicIds.AsBooklet(Text(http, "id")) is not { } path || BookletFiles.Of(path) is not { } booklet) return null;

        if (path.Split('/').Any(segment => segment is "" or "." or "..")) return null;

        var folder = AlbumFolder.Of(path);
        var prefix = folder + "/";

        if (folder.Count(letter => letter == '/') != 1 || !await db.MediaFiles.AnyAsync(file => file.Path.StartsWith(prefix), cancellationToken).ConfigureAwait(false)) return null;

        return Facts(store, path) is { } info ? (booklet, info) : null;
    }

    /// <summary>The file on disk, or null where it is not there or the path leaves the library.</summary>
    private static FileInfo? Facts(FileSystemAudioFileStore store, string path)
    {
        try
        {
            var info = new FileInfo(store.AbsolutePathFor(new LibraryPath(path)));

            return info.Exists ? info : null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The files directly in a library folder, as library-relative paths; none where it cannot be read.</summary>
    private static IEnumerable<string> FilesIn(FileSystemAudioFileStore store, string folder)
    {
        try
        {
            var directory = new DirectoryInfo(store.AbsolutePathFor(new LibraryPath(folder)));

            return directory.Exists
                ? [.. directory.EnumerateFiles().Select(file => $"{folder}/{file.Name}")]
                : [];
        }
        catch (Exception cause) when (cause is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    private static string DirectoryOf(string path) => path[..Math.Max(path.LastIndexOf('/'), 0)];

    private static Task<int?> PagesOfAsync(IMemoryCache cache, PdfPageRenderer renderer, FileInfo pdf, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            string.Create(CultureInfo.InvariantCulture, $"booklet-pages|{pdf.FullName}|{pdf.Length}|{pdf.LastWriteTimeUtc.Ticks}"),
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = BookletPageCountStaysFor;

                return await renderer.CountPagesAsync(pdf.FullName, cancellationToken).ConfigureAwait(false);
            });
}
