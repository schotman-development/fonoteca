namespace Fonoteca.Library.Attribution;

/// <summary>
/// Decides which album an album folder is, and whether any one pressing of it is proven. The folder is the album: its
/// boundary is believed, its name never is (a folder named for 1979 holds the 2015 remaster's audio). The album is the
/// release group of the candidate that explains the folder best and is claimed on a majority of the folder; the
/// pressing only on <see cref="EditionProof"/>, and two pressings proving alike leave only the album. Without a proven
/// pressing no track numbers are claimed; <see cref="FolderOrder"/> checks the order instead, and an order every
/// edition contradicts is a question. A pure rule: files and candidates in, one decision out.
/// </summary>
internal static class ReleaseAttribution
{
    /// <summary>Pressings of one album share a track list to the tick; this is for lengths re-entered by hand a frame apart.</summary>
    private static readonly TimeSpan TieTolerance = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// How far a substituted file may sit from the printed length. Measured: one album's tracks sit 1.4 to 2.8 s off,
    /// while a different performance sharing the cluster was 6.2 s out against siblings at 0.05 s.
    /// </summary>
    private static readonly TimeSpan SubstitutionDrift = TimeSpan.FromSeconds(3);

    /// <param name="files">Every file in the folder; unidentified ones count towards its size and get no decision.</param>
    /// <param name="albumByHand">The release group a person named for the folder, which the rule keeps.</param>
    /// <param name="gatherComplete">False when the candidates are known to be a part of what exists.</param>
    /// <param name="minimumCoverage">How much of itself the best candidate must explain before its album is considered.</param>
    public static FolderDecision Decide(
        IReadOnlyList<FolderSong> files,
        IReadOnlyCollection<Pressing> candidates,
        Guid? albumByHand,
        bool gatherComplete,
        double minimumCoverage)
    {
        var identified = files.Where(file => file.Recording is not null).ToList();
        var fits = candidates.Select(release => ReleaseFit.For(release, identified)).OfType<ReleaseFit>().ToList();
        var best = fits
            .OrderByDescending(Weight)
            .ThenByDescending(fit => fit.Coverage)
            .ThenBy(fit => fit.MeanDrift ?? TimeSpan.MaxValue)
            .ThenByDescending(fit => fit.IsOfficial)
            .ThenBy(fit => fit.ReleaseId)
            .FirstOrDefault();

        Guid album;
        if (albumByHand is { } named)
        {
            album = named;
        }
        else
        {
            // Two different albums explaining the folder equally well is two answers; choosing is a coin flip.
            if (best is not { Release.ReleaseGroupId: { } group }
                || best.Coverage < minimumCoverage
                || fits.Exists(fit => fit.Release.ReleaseGroupId != group && Indistinguishable(fit, best)))
            {
                return Refused(identified, best?.Release.ReleaseGroupId, best?.Release);
            }

            album = group;
        }

        var editions = candidates.Where(release => release.ReleaseGroupId == album).ToList();
        var printed = editions
            .SelectMany(edition => edition.Tracks)
            .Where(track => track.Recording is not null)
            .GroupBy(track => track.Recording!.Value)
            .ToDictionary(group => group.Key, group => group.Select(track => track.Length).ToList());
        var effective = Substituted(files, album, printed);

        bool OnAlbum(FolderSong file) =>
            file.Recording is { } recording && (file.Groups.Contains(album) || printed.ContainsKey(recording));

        // More than half of every file in the folder, the unidentified included: a folder mostly something else is a
        // compilation or a mix. A person's answer is theirs and is not held to it.
        if (albumByHand is null && effective.Count(OnAlbum) * 2 <= files.Count)
        {
            return Refused(identified, album, best?.Release);
        }

        var proven = editions
            .Where(edition => !edition.IsPseudo)
            .Select(edition => (Edition: edition, Seats: EditionProof.Seat(edition, effective)))
            .Where(proof => proof.Seats is not null)
            .ToList();
        var claimed = proven.Count == 1 ? proven[0].Edition : null;
        var seats = proven.Count == 1 ? proven[0].Seats!.ToDictionary(match => match.File, match => match.Slot) : [];

        var (order, running) = FolderOrder.Check(effective, [.. editions.Where(edition => edition.IsOfficial)], gatherComplete);
        var place = running.Select((id, index) => (id, index)).ToDictionary(entry => entry.id, entry => entry.index + 1);
        int? PlaceOf(string id) => place.TryGetValue(id, out var at) ? at : null;
        var recorded = effective.Where(file => file.Recording is not null).ToList();

        // A contradicted order beside a proven pressing is the tags being wrong, not the album. Without one it is a question.
        if (order == FolderOrderOutcome.Contradicted && claimed is null && albumByHand is null)
        {
            return new FolderDecision(
                null,
                album,
                null,
                0,
                order,
                [.. recorded.Select(file => new FileDecision(file.Id, AttributionOutcome.OrderContradicted, file.Recording, null, PlaceOf(file.Id)))],
                best?.Release);
        }

        return new FolderDecision(
            album,
            album,
            claimed,
            proven.Count,
            order,
            [.. recorded.Select(file => new FileDecision(
                file.Id,
                seats.ContainsKey(file.Id) ? AttributionOutcome.Attributed : OnAlbum(file) ? AttributionOutcome.GroupOnly : AttributionOutcome.OnNoEdition,
                file.Recording,
                seats.TryGetValue(file.Id, out var slot) ? slot : null,
                PlaceOf(file.Id)))],
            best?.Release);
    }

    /// <summary>
    /// A recording the album does not print, swapped for the one of its own fingerprint cluster that the album does.
    /// The commonest way one song goes missing: a cluster links a dozen recordings (master, take, remaster) and
    /// identification names the most-submitted. The cluster says which audio it is, the album which recording is
    /// meant. Only one: a file whose cluster names two of the album's recordings, a recording another file already
    /// holds, or one another file also wants is left as it is.
    /// </summary>
    private static List<FolderSong> Substituted(IReadOnlyList<FolderSong> files, Guid album, Dictionary<Guid, List<TimeSpan?>> printed)
    {
        var held = files.Where(file => file.Recording is { } recording && printed.ContainsKey(recording)).Select(file => file.Recording!.Value).ToHashSet();
        var single = files
            .Where(file => file.Recording is { } recording && !file.Groups.Contains(album) && !printed.ContainsKey(recording))
            .Select(file => (File: file, Targets: file.Linked.Where(linked => printed.TryGetValue(linked, out var lengths) && lengths.Exists(length => Close(file.Duration, length))).ToList()))
            .Where(want => want.Targets.Count == 1 && !held.Contains(want.Targets[0]))
            .GroupBy(want => want.Targets[0])
            .Where(claim => claim.Count() == 1)
            .ToDictionary(claim => claim.Single().File.Id, claim => claim.Key);

        return [.. files.Select(file => single.TryGetValue(file.Id, out var recording) ? file with { Recording = recording } : file)];
    }

    private static bool Close(TimeSpan? measured, TimeSpan? printed) =>
        measured is not { } left || printed is not { } right || (left - right).Duration() <= SubstitutionDrift;

    /// <summary>A recording MusicBrainz lists on no candidate is a fact about the database; one it lists on candidates none of which is this folder is a fact about this library.</summary>
    private static FolderDecision Refused(IReadOnlyList<FolderSong> identified, Guid? proposed, Pressing? best) =>
        new(
            null,
            proposed,
            null,
            0,
            FolderOrderOutcome.NotChecked,
            [.. identified.Select(file => new FileDecision(
                file.Id,
                file.Groups.Count == 0 ? AttributionOutcome.NoCandidate : AttributionOutcome.NoConfidentFit,
                file.Recording,
                null,
                null))],
            best);

    /// <summary>
    /// How much of itself a fit explains times how much of ours it explains. A box set holding two of the library's
    /// albums covers 0.26 of itself and a files-first ranking would take them; coverage alone lets a two-track single
    /// cover itself perfectly. The product asks both questions at once.
    /// </summary>
    private static double Weight(ReleaseFit fit) => fit.Coverage * fit.FilesExplained;

    /// <summary>The same answer as the winner arriving again, not a different one that scores alike: two five-track albums held whole score identically on every number while explaining different music, so the file set must match.</summary>
    private static bool Indistinguishable(ReleaseFit fit, ReleaseFit winner) =>
        fit.FilesExplained == winner.FilesExplained
        && fit.Matches.Select(match => match.File).ToHashSet().SetEquals(winner.Matches.Select(match => match.File))
        && Math.Abs(fit.Coverage - winner.Coverage) < 1e-9
        && (fit.MeanDrift, winner.MeanDrift) switch
        {
            ({ } left, { } right) => (left - right).Duration() <= TieTolerance,
            (null, null) => true,
            _ => false,
        };
}
