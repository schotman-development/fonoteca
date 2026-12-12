namespace Fonoteca.Library.Attribution;

/// <summary>
/// How well one release explains a set of files. Coverage asks whether the release is accounted for (twelve of
/// twelve is a rip of the album, three of forty is three songs that also appear on a compilation); mean drift asks
/// whether the audio matches (two masterings of one track list differ only in running time). Neither suffices alone.
/// </summary>
internal sealed record ReleaseFit
{
    private ReleaseFit(Pressing release, IReadOnlyList<SlotMatch> matches, int slotCount, TimeSpan? meanDrift)
    {
        Release = release;
        Matches = matches;
        SlotCount = slotCount;
        MeanDrift = meanDrift;
    }

    public Pressing Release { get; }

    /// <summary>Which file landed on which track, in track order.</summary>
    public IReadOnlyList<SlotMatch> Matches { get; }

    /// <summary>Tracks on the release, a placeholder only where a file holds it.</summary>
    public int SlotCount { get; }

    /// <summary>Null, not zero, where nothing could be compared: no evidence is not perfect evidence.</summary>
    public TimeSpan? MeanDrift { get; }

    public Guid ReleaseId => Release.Id;

    public int FilesExplained => Matches.Count;

    public double Coverage => SlotCount == 0 ? 0 : (double)Matches.Count / SlotCount;

    public bool IsOfficial => Release.IsOfficial;

    /// <summary>
    /// Walks the track list in order and gives each track the closest-lasting unclaimed file of its recording, so
    /// five encodings of one song cannot fill one slot five times. Greedy per track: two files of one recording on a
    /// release printing it twice may swap, which is invisible. Null when the release explains nothing.
    /// </summary>
    public static ReleaseFit? For(Pressing release, IEnumerable<FolderSong> available)
    {
        var byRecording = available
            .Where(file => file.Recording is not null)
            .GroupBy(file => file.Recording!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());
        var claimed = new HashSet<string>();
        var matches = new List<SlotMatch>();

        foreach (var track in release.Tracks)
        {
            if (track.Recording is not { } recording || !byRecording.TryGetValue(recording, out var pool))
            {
                continue;
            }

            FolderSong? best = null;
            TimeSpan? bestDrift = null;
            foreach (var file in pool.Where(file => !claimed.Contains(file.Id)))
            {
                var drift = DriftBetween(file.Duration, track.Length);
                if (best is null || Closer(drift, file, bestDrift, best))
                {
                    best = file;
                    bestDrift = drift;
                }
            }

            if (best is null)
            {
                continue;
            }

            claimed.Add(best.Id);
            matches.Add(new SlotMatch(new TrackSlot(track.Disc, track.Position), best.Id, recording, bestDrift));
        }

        if (matches.Count == 0)
        {
            return null;
        }

        var measured = matches.Where(match => match.Drift is not null).ToList();
        TimeSpan? meanDrift = measured.Count == 0
            ? null
            : TimeSpan.FromTicks(measured.Sum(match => match.Drift!.Value.Ticks) / measured.Count);
        var slots = release.Tracks.Count(track => !track.IsPlaceholder || (track.Recording is { } recording && byRecording.ContainsKey(recording)));
        return new ReleaseFit(release, matches, slots, meanDrift);
    }

    /// <summary>Null where either side is unknown: many older releases print no lengths, and zero drift would let the least documented win every tie.</summary>
    private static TimeSpan? DriftBetween(TimeSpan? measured, TimeSpan? printed) =>
        measured is { } left && printed is { } right ? (left - right).Duration() : null;

    /// <summary>A measured drift beats an unmeasured one; ties go to the lower id so the same input gives the same seating.</summary>
    private static bool Closer(TimeSpan? drift, FolderSong file, TimeSpan? bestDrift, FolderSong best) =>
        (drift, bestDrift) switch
        {
            ({ } left, { } right) when left != right => left < right,
            (not null, null) => true,
            (null, not null) => false,
            _ => string.CompareOrdinal(file.Id, best.Id) < 0,
        };
}
