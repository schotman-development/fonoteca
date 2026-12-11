using System.Globalization;
using Fonoteca.Library.Playlists;

namespace Fonoteca.WebApi.Playlists;

internal sealed record ImprovementItem(string Sentence, int? Position, string? HeldAlbumId, string? ProviderId, string? OfferedAlbumId);

/// <param name="Sentence">What the group found, ready to show; the items say it song by song.</param>
internal sealed record ImprovementGroup(int Count, string Sentence, IReadOnlyList<ImprovementItem> Items);

/// <param name="Total">The three counts added: the figure on the Improve button.</param>
internal sealed record ImprovementsView(int Total, ImprovementGroup MissingFiles, ImprovementGroup BetterQuality, ImprovementGroup Duplicates)
{
    public static ImprovementsView Of(PlaylistImprovements found)
    {
        var missing = new ImprovementGroup(
            found.MissingFiles.Count,
            found.MissingFiles.Count == 0
                ? "No missing line has a copy in the library."
                : $"{Songs(found.MissingFiles.Count)} listed as a file that is gone, held in another file.",
            [.. found.MissingFiles.Select(each => new ImprovementItem($"{Name(each.Artist, each.Title)}: listed as {each.ListedFormat}; now {each.FoundFormat} in the library.", each.Position, null, null, null))]);
        var better = new ImprovementGroup(
            found.BetterQuality.Count,
            found.BetterQuality.Count == 0
                ? "No album of these songs is sold in better quality."
                : $"{Albums(found.BetterQuality.Count)} sold in better quality; fetching one is a download.",
            [.. found.BetterQuality.Select(each => new ImprovementItem($"{Name(each.Artist, each.Title)}: {each.HeldFormat} here, {each.OfferedFormat} on {each.ProviderId}.", null, each.HeldAlbumId, each.ProviderId, each.OfferedAlbumId))]);
        var duplicates = new ImprovementGroup(
            found.Duplicates.Count,
            found.Duplicates.Count == 0
                ? "No recording appears twice."
                : $"{Recordings(found.Duplicates.Count)} in the playlist more than once.",
            [.. found.Duplicates.Select(each => new ImprovementItem($"{Name(each.Artist, each.Title)}: at {string.Join(", ", each.Positions.Select(position => (position + 1).ToString(CultureInfo.InvariantCulture)))}.", each.Positions[0], null, null, null))]);
        return new ImprovementsView(missing.Count + better.Count + duplicates.Count, missing, better, duplicates);
    }

    private static string Name(string? artist, string? title) => artist is null ? title ?? "A song" : $"{artist}, {title}";

    private static string Songs(int count) => count == 1 ? "1 song is" : $"{count} songs are";

    private static string Albums(int count) => count == 1 ? "1 album is" : $"{count} albums are";

    private static string Recordings(int count) => count == 1 ? "1 recording is" : $"{count} recordings are";
}

/// <param name="Count">How many lines changed.</param>
internal sealed record ImprovedView(int Count, PlaylistView Playlist);
