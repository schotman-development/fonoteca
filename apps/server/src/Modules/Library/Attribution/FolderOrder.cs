using System.Text;

namespace Fonoteca.Library.Attribution;

/// <summary>
/// The order an album folder's files run in, checked against the album's editions. Order, not track numbers: a bonus
/// track or a second disc renumbers everything after it and changes nothing about what comes before what.
/// Evidence against comes from one side only: the order is contradicted when a pair the tags put one way is printed
/// the other way by every official edition holding both, and only on the strength of tags (a numbered name is a weaker
/// claim) and a complete gather (a cut-off one has not seen every edition).
/// </summary>
internal static class FolderOrder
{
    private const int NumberWidth = 20;

    /// <param name="files">The folder's files; those without a recording still take a place.</param>
    /// <param name="officialEditions">The album's official editions.</param>
    /// <param name="gatherComplete">False when some editions were never seen.</param>
    /// <returns>The outcome and the file ids in running order, empty where nobody can vouch for an order.</returns>
    public static (FolderOrderOutcome Outcome, IReadOnlyList<string> Order) Check(
        IReadOnlyList<FolderSong> files,
        IReadOnlyList<Pressing> officialEditions,
        bool gatherComplete)
    {
        var (own, fromTags) = OwnOrder(files);
        var sequences = officialEditions.Select(edition => Positions(edition.Tracks.Select(track => track.Recording))).ToList();

        if (own is null)
        {
            var taken = TakenFromEditions(files, officialEditions, sequences);
            return taken is null ? (FolderOrderOutcome.Uncorroborated, []) : (FolderOrderOutcome.TakenFromEditions, taken);
        }

        var ids = own.Select(file => file.Id).ToList();
        var recordings = Distinct(own.Select(file => file.Recording));

        if (sequences.Exists(edition => Agrees(recordings, edition)))
        {
            return (FolderOrderOutcome.Corroborated, ids);
        }

        return gatherComplete && fromTags && Reversed(recordings, sequences)
            ? (FolderOrderOutcome.Contradicted, ids)
            : (FolderOrderOutcome.Uncorroborated, ids);
    }

    /// <summary>A key that orders paths as a person numbers files, <c>2</c> before <c>10</c>; ties are the caller's to break by path.</summary>
    public static string SortKey(string path)
    {
        var key = new StringBuilder(path.Length + 16);
        for (var index = 0; index < path.Length;)
        {
            if (!char.IsAsciiDigit(path[index]))
            {
                key.Append(path[index++]);
                continue;
            }

            var start = index;
            while (index < path.Length && char.IsAsciiDigit(path[index]))
            {
                index++;
            }

            var digits = path.AsSpan(start, index - start).TrimStart('0');
            key.Append('0', Math.Max(0, NumberWidth - digits.Length)).Append(digits);
        }

        return key.ToString();
    }

    /// <summary>
    /// Tags first, but only when every file has a track number and no two land on one place (two files both saying "1"
    /// are two rips or a mistake). Then numbered names across the whole path, so disc folders count. Then nothing:
    /// alphabetical is not an order anybody chose.
    /// </summary>
    private static (IReadOnlyList<FolderSong>? Order, bool FromTags) OwnOrder(IReadOnlyList<FolderSong> files)
    {
        if (files.All(file => file.TaggedTrack is not null)
            && files.Select(file => (file.TaggedDisc ?? 1, file.TaggedTrack)).Distinct().Count() == files.Count)
        {
            return ([.. files.OrderBy(file => file.TaggedDisc ?? 1).ThenBy(file => file.TaggedTrack)], true);
        }

        if (files.All(file => NameOf(file.Path) is [var first, ..] && char.IsAsciiDigit(first)))
        {
            return ([.. files.OrderBy(file => SortKey(file.Path), StringComparer.Ordinal).ThenBy(file => file.Path, StringComparer.Ordinal)], false);
        }

        return (null, false);
    }

    /// <summary>With no order of their own: the one every edition agrees on, laid out as the edition holding most of the folder prints it; null if two editions disagree about a pair.</summary>
    private static List<string>? TakenFromEditions(
        IReadOnlyList<FolderSong> files,
        IReadOnlyList<Pressing> editions,
        List<Dictionary<Guid, int>> sequences)
    {
        var held = Distinct(files.Select(file => file.Recording));
        if (held.Count < 2 || editions.Count == 0)
        {
            return null;
        }

        for (var first = 0; first < held.Count; first++)
        {
            for (var second = first + 1; second < held.Count; second++)
            {
                var ways = sequences
                    .Where(edition => edition.ContainsKey(held[first]) && edition.ContainsKey(held[second]))
                    .Select(edition => edition[held[first]] < edition[held[second]])
                    .Distinct()
                    .Count();
                if (ways > 1)
                {
                    return null;
                }
            }
        }

        var fullest = sequences.OrderByDescending(edition => held.Count(edition.ContainsKey)).First();
        if (held.Count(fullest.ContainsKey) < 2)
        {
            return null;
        }

        return
        [
            .. files
                .OrderBy(file => file.Recording is { } recording && fullest.TryGetValue(recording, out var at) ? at : int.MaxValue)
                .ThenBy(file => SortKey(file.Path), StringComparer.Ordinal)
                .Select(file => file.Id),
        ];
    }

    /// <summary>Does this edition print the recordings it shares with the files in the files' order? Two shared are needed to say.</summary>
    private static bool Agrees(List<Guid> recordings, Dictionary<Guid, int> edition)
    {
        var shared = recordings.Where(edition.ContainsKey).Select(recording => edition[recording]).ToList();
        return shared.Count >= 2 && shared.Zip(shared.Skip(1)).All(pair => pair.First < pair.Second);
    }

    /// <summary>Is some pair the files order one way printed the other way by every edition that holds both, and held by at least one?</summary>
    private static bool Reversed(List<Guid> recordings, List<Dictionary<Guid, int>> sequences)
    {
        for (var first = 0; first < recordings.Count; first++)
        {
            for (var second = first + 1; second < recordings.Count; second++)
            {
                var holding = sequences.Where(edition => edition.ContainsKey(recordings[first]) && edition.ContainsKey(recordings[second])).ToList();
                if (holding.Count > 0 && holding.TrueForAll(edition => edition[recordings[second]] < edition[recordings[first]]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Each recording's first place in an edition's running order.</summary>
    private static Dictionary<Guid, int> Positions(IEnumerable<Guid?> running)
    {
        var at = new Dictionary<Guid, int>();
        var place = 0;
        foreach (var recording in running)
        {
            if (recording is { } known)
            {
                at.TryAdd(known, place);
            }

            place++;
        }

        return at;
    }

    private static List<Guid> Distinct(IEnumerable<Guid?> recordings) => [.. recordings.OfType<Guid>().Distinct()];

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
}
