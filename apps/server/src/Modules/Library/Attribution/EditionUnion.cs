using System.Globalization;

namespace Fonoteca.Library.Attribution;

/// <param name="On">Every edition that carries the recording, in the order the editions were given.</param>
internal sealed record CombinedTrack(PrintedTrack Slot, bool Held, IReadOnlyList<Guid> On);

/// <summary>
/// What an album's editions say together. An album is a release group, and its files are held to it rather than to one
/// pressing unless a pressing is proven, so its track list is every edition's at once, keyed on the recording and not
/// the position: a bonus track inserted mid-album moves every number after it and changes nothing about which songs it has.
/// </summary>
internal static class EditionUnion
{
    /// <param name="editions">
    /// The first sets the running order and each later one adds only recordings not seen yet. A later edition sharing no
    /// recording with the first is another performance of the album, so a song the list has by title is not a track
    /// the library is missing. Pass the claimed edition first, else the one the files are nearest to.
    /// </param>
    /// <param name="held">The recordings the album's files hold.</param>
    /// <param name="firstIsClaimed">The first edition is the proven pressing and is kept whole: a recording it prints twice keeps both places. Otherwise every recording is one row.</param>
    public static IReadOnlyList<CombinedTrack> Combine(IReadOnlyList<Pressing> editions, IReadOnlySet<Guid> held, bool firstIsClaimed = false)
    {
        var rows = new List<(PrintedTrack Slot, List<Guid> On)>();
        var seen = new Dictionary<Guid, int>();
        var lead = editions.Take(1).SelectMany(edition => edition.Tracks).Where(track => !track.IsPlaceholder).Select(track => track.Recording).OfType<Guid>().ToHashSet();
        var songs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < editions.Count; index++)
        {
            var edition = editions[index];
            var another = index > 0 && !edition.Tracks.Any(track => track.Recording is { } recording && lead.Contains(recording));

            foreach (var track in edition.Tracks.Where(track => track.Recording is not null))
            {
                var recording = track.Recording!.Value;

                // Not a song, so a row would read as a track to buy, unless a file holds it.
                if (track.IsPlaceholder && !held.Contains(recording))
                {
                    continue;
                }

                // One row per recording at its first place: an unclaimed edition printing one twice is usually a box carrying the album on two media.
                if (seen.TryGetValue(recording, out var row))
                {
                    if (!rows[row].On.Contains(edition.Id))
                    {
                        rows[row].On.Add(edition.Id);
                    }

                    if (!(firstIsClaimed && index == 0))
                    {
                        continue;
                    }
                }

                if (another && songs.Contains(track.Title.Trim()))
                {
                    continue;
                }

                seen.TryAdd(recording, rows.Count);
                rows.Add((track, [edition.Id]));
                songs.Add(track.Title.Trim());
            }
        }

        return [.. rows.Select(row => new CombinedTrack(row.Slot, held.Contains(row.Slot.Recording!.Value), row.On))];
    }

    /// <summary>
    /// The edition a set of files is most plausibly a rip of, for measuring what it lacks: fewest held recordings left
    /// off it, then the shortest (a folder of the ten-track album is not told it lacks the deluxe's bonus tracks), then
    /// one with lengths and numbered rather than sided tracks. Not a claim that the files are that edition.
    /// </summary>
    public static Pressing? Nearest(IReadOnlyList<Pressing> editions, IReadOnlySet<Guid> held) =>
        editions
            .OrderBy(edition => held.Count(recording => !edition.Tracks.Any(track => track.Recording == recording)))
            .ThenBy(edition => edition.Tracks.Count(track => !track.IsPlaceholder || (track.Recording is { } recording && held.Contains(recording))))
            .ThenByDescending(edition => edition.Tracks.All(track => track.Length is not null))
            .ThenByDescending(edition => edition.Tracks.All(track => int.TryParse(track.Number, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            .ThenBy(edition => edition.Id)
            .FirstOrDefault();
}
