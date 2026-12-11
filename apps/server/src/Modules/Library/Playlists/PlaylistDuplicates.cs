using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Playlists;

/// <summary>Which lines of a playlist are the same recording. Pure.</summary>
internal static class PlaylistDuplicates
{
    /// <summary>
    /// Songs of one recording id, else of one folded title and artist: two songs that share a title are by
    /// different singers, and a song with no recording id is only ever a repeat of one billed alike.
    /// </summary>
    public static IReadOnlyList<DuplicateSuggestion> In(IReadOnlyList<PlaylistLine> lines) =>
        [.. lines.Select((line, position) => (line.Song, Position: position))
            .Where(each => each.Song is not null)
            .GroupBy(each => KeyOf(each.Song!))
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateSuggestion(group.First().Song!.Title, group.First().Song!.Artist, [.. group.Select(each => each.Position)]))
            .OrderBy(suggestion => suggestion.Positions[0])];

    private static string KeyOf(Song song) =>
        song.MusicBrainzId is { Length: > 0 } recording
            ? "recording:" + recording
            : $"title:{Text.Fold(song.Title)}\0{Text.Fold(song.Artist ?? "")}";
}
