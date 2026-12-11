using System.Text.Json;
using Fonoteca.Acquisition.Storage;
using Fonoteca.Acquisition.Upgrade;

namespace Fonoteca.Acquisition.Download;

/// <summary>A file the library held, under a music root, to be archived when its replacement arrives.</summary>
internal sealed record ReplacedFile(int RootId, string Path);

/// <summary>
/// The held album a download replaces, as the library held it when the download was asked for. The
/// files are kept here rather than asked for again, since by the time they are archived a scan may
/// have changed what the library says.
/// </summary>
/// <param name="RootId">The music root of <see cref="Folder"/>, where the new album is filed.</param>
/// <param name="Folder">The folder holding most of the old files, under the root, with forward slashes.</param>
internal sealed record ReplacedAlbum(string AlbumId, string Format, int RootId, string Folder, IReadOnlyList<ReplacedFile> Files)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ReplacedAlbum? Of(DownloadRow row) =>
        row.ReplacesJson is null ? null : JsonSerializer.Deserialize<ReplacedAlbum>(row.ReplacesJson, Json);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null where the album has no files to replace.</summary>
    public static ReplacedAlbum? From(HeldAlbum album, IReadOnlyList<HeldSong> songs)
    {
        if (songs.Count == 0)
        {
            return null;
        }

        var main = songs
            .GroupBy(song => (song.RootId, Folder: FolderOf(song.Path)))
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key.RootId)
            .ThenBy(group => group.Key.Folder, StringComparer.Ordinal)
            .First()
            .Key;
        return new ReplacedAlbum(album.AlbumId, album.Format, main.RootId, main.Folder, [.. songs.Select(song => new ReplacedFile(song.RootId, song.Path))]);
    }

    private static string FolderOf(string path) => path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";
}
