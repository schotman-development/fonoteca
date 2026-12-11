using Fonoteca.Library.Playlists;
using Fonoteca.Library.Quality;

namespace Fonoteca.WebApi.Playlists;

/// <param name="Path">Under the first music root: <c>Playlists/Soprano.m3u8</c>.</param>
/// <param name="SongCount">Songs the library holds; <paramref name="MissingCount"/> are lines it does not.</param>
/// <param name="CoverIds">At most four albums', each different, for the mosaic; served by <c>/api/media/covers/{id}</c>.</param>
internal sealed record PlaylistItem(
    string Id,
    string Name,
    string Path,
    bool IsSmart,
    int SongCount,
    int DurationSeconds,
    int MissingCount,
    DateTimeOffset Changed,
    IReadOnlyList<string> CoverIds,
    string? Comment,
    bool IsPublic)
{
    public static PlaylistItem Of(PlaylistSummary summary) => new(
        summary.Id,
        summary.Name,
        summary.Path,
        summary.IsSmart,
        summary.SongCount,
        (int)summary.Duration.TotalSeconds,
        summary.MissingCount,
        summary.Changed,
        summary.CoverIds,
        summary.Comment,
        summary.IsPublic);
}

internal sealed record PlaylistList(int Count, IReadOnlyList<PlaylistItem> Playlists);

/// <param name="Position">From zero, among every line, the missing ones too.</param>
/// <param name="Key">The song's id, or <c>missing:</c> and the line where the library holds none.</param>
/// <param name="IsHeld">False for a line whose song the library does not hold: then only the text the file keeps is set.</param>
internal sealed record PlaylistLineView(
    int Position,
    string Key,
    string Location,
    bool IsHeld,
    string? Title,
    string? Artist,
    string? Album,
    int? Seconds,
    string? SongId,
    string? CoverId,
    string? Format)
{
    public static PlaylistLineView Of(PlaylistLine line, int position) => new(
        position,
        line.Key,
        line.Location,
        line.Song is not null,
        line.Title,
        line.Artist,
        line.Song?.Album,
        line.Seconds,
        line.Song?.Id,
        line.Song is { HasCover: true, AlbumId: { } albumId } ? albumId : null,
        line.Song is { } song ? FileFormat.Text(song.Suffix, song.BitDepth, song.SamplingRate, song.BitRateKbps) : null);
}

/// <param name="Rules">Set for a smart playlist, whose lines are the songs its rules choose now.</param>
/// <param name="IsWritable">False for a file that is not UTF-8, which is never written.</param>
internal sealed record PlaylistView(PlaylistItem Playlist, IReadOnlyList<PlaylistLineView> Lines, SmartRules? Rules, bool IsWritable)
{
    public static PlaylistView Of(PlaylistRecord record) =>
        new(PlaylistItem.Of(record.Summary), [.. record.Lines.Select(PlaylistLineView.Of)], record.Rules, record.IsWritable);
}

/// <param name="Written">False for a dry run: file writes are off and nothing was saved.</param>
internal sealed record SmartSaveView(bool Written, int SongCount, int DurationSeconds, PlaylistView? Playlist);

internal sealed record SmartPreviewView(int SongCount, int DurationSeconds, IReadOnlyList<PlaylistLineView> Songs)
{
    public static SmartPreviewView Of(SmartPreview preview) => new(
        preview.Songs.Count,
        (int)preview.Duration.TotalSeconds,
        [.. preview.Songs.Select((song, position) => PlaylistLineView.Of(new PlaylistLine(song.Id, song.Path, song.Title, song.Artist, null, song), position))]);
}
