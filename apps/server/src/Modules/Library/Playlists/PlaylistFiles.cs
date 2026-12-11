using System.Text;
using Fonoteca.Library.Organise;

namespace Fonoteca.Library.Playlists;

/// <param name="IsWritable">False for a file that is not UTF-8: it is read as Latin-1 and never written, so another program's text is not damaged.</param>
internal sealed record StoredPlaylist(
    string Id,
    string FileName,
    PlaylistDocument Document,
    bool IsWritable,
    DateTimeOffset Created,
    DateTimeOffset Changed)
{
    public string Name => Document.Name ?? Path.GetFileNameWithoutExtension(FileName);
}

/// <summary>
/// The playlist files in the folder at the top of the first music root. A playlist is its file, so
/// whatever wrote it is believed; its id is <c>pl-</c> and the file's name without the extension. A
/// write is whole or not at all, and nothing is written while the root looks unmounted.
/// </summary>
internal sealed class PlaylistFiles(PlaylistPlaces places, LibraryOptions options)
{
    public const string IdPrefix = "pl-";
    private const string Extension = ".m3u8";
    private static readonly string[] Extensions = [Extension, ".m3u"];
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public async Task<IReadOnlyList<StoredPlaylist>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (places.FolderPath is not { } folder || !Directory.Exists(folder))
        {
            return [];
        }

        var playlists = new List<StoredPlaylist>();
        foreach (var path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var stem = Path.GetFileNameWithoutExtension(path);
            if (Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                && IsPlaylistName(stem)
                && playlists.TrueForAll(each => Path.GetFileNameWithoutExtension(each.FileName) != stem))
            {
                playlists.Add(await ReadAsync(path, cancellationToken).ConfigureAwait(false));
            }
        }

        return playlists;
    }

    public async Task<StoredPlaylist?> FindAsync(string id, CancellationToken cancellationToken)
    {
        if (PathOf(id) is not { } path)
        {
            return null;
        }

        return await ReadAsync(path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The playlist as it was written, under the name its file has now.</summary>
    public async Task<StoredPlaylist> WriteAsync(string fileName, PlaylistDocument document, CancellationToken cancellationToken)
    {
        var folder = places.FolderPath ?? throw new InvalidOperationException("Playlists are kept in the first music root, and there is none.");
        Directory.CreateDirectory(folder);

        // A dot hides it from the scan until it is whole.
        var temporary = Path.Combine(folder, "." + Guid.NewGuid().ToString("n") + ".tmp");
        await File.WriteAllTextAsync(temporary, PlaylistText.Render(document), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, Path.Combine(folder, fileName), overwrite: true);
        return await ReadAsync(Path.Combine(folder, fileName), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A name for a new file in the folder, which no other file has.</summary>
    public string FreeFileName(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(FileNames.Sanitised(name + Extension));
        var folder = places.FolderPath!;
        var candidate = stem;
        for (var number = 2; Extensions.Any(extension => File.Exists(Path.Combine(folder, candidate + extension))); number++)
        {
            candidate = $"{stem} ({number})";
        }

        return candidate + Extension;
    }

    public string Rename(StoredPlaylist playlist, string newFileName)
    {
        var folder = places.FolderPath!;
        File.Move(Path.Combine(folder, playlist.FileName), Path.Combine(folder, newFileName));
        return newFileName;
    }

    /// <summary>A move to the trash, never a delete.</summary>
    /// <exception cref="FileManagerRefusedException">No trash folder is set.</exception>
    public void Trash(StoredPlaylist playlist)
    {
        var target = TrashFolder.PlaceFor(options, playlist.FileName);
        DiskMoves.Move(Path.Combine(places.FolderPath!, playlist.FileName), target);
    }

    /// <summary>
    /// A root with nothing in it but the playlists is a mount point with nothing behind it: writing
    /// then would make a folder on the wrong disk.
    /// </summary>
    public bool IsMounted() =>
        places.FolderPath is { } folder
        && Directory.GetParent(folder) is { Exists: true } root
        && root.EnumerateFileSystemInfos().Any(entry => entry.Name != PlaylistPlaces.Folder);

    // The id comes from a client: nothing but a file's own name may get through to the disk.
    private string? PathOf(string id)
    {
        if (places.FolderPath is not { } folder || !id.StartsWith(IdPrefix, StringComparison.Ordinal) || !IsPlaylistName(id[IdPrefix.Length..]))
        {
            return null;
        }

        return Extensions
            .Select(extension => Path.Combine(folder, id[IdPrefix.Length..] + extension))
            .FirstOrDefault(File.Exists);
    }

    private static bool IsPlaylistName(string name) =>
        name.Length > 0 && FileNames.Refusal(name) is null;

    private static async Task<StoredPlaylist> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var isWritable = TryDecode(bytes, out var text);
        var file = new FileInfo(path);
        return new StoredPlaylist(
            IdPrefix + Path.GetFileNameWithoutExtension(path),
            file.Name,
            PlaylistText.Parse(text),
            isWritable,
            file.CreationTimeUtc,
            file.LastWriteTimeUtc);
    }

    private static bool TryDecode(byte[] bytes, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(bytes);
            return false;
        }
    }
}
