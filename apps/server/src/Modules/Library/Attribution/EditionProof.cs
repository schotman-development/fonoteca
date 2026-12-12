namespace Fonoteca.Library.Attribution;

/// <summary>
/// Whether a folder of files is, beyond contradiction, one particular edition. The same recordings in the same order
/// are on the CD, the remaster and three regional pressings, so the bar is proof and each clause is something a wrong
/// pressing fails: the track count is the folder's file count; every file seats on its own track; every track (not
/// the mean) is within <see cref="Tolerance"/> of the printed length, and a list of whole seconds is typed from a
/// sleeve, not measured from a disc, so it proves nothing; the audio does not contradict the medium.
/// </summary>
internal static class EditionProof
{
    /// <summary>A correct rip sits under 100 ms on every track; the headroom is for lossy encoders' padding.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(100);

    private const int CompactDiscSamplingRate = 44_100;
    private const int CompactDiscSectorSamples = 588;

    /// <summary>The seating that proves <paramref name="edition"/>, or null when it is not proven.</summary>
    /// <param name="files">Every file in the folder; one without a recording proves nothing.</param>
    public static IReadOnlyList<SlotMatch>? Seat(Pressing edition, IReadOnlyList<FolderSong> files)
    {
        var held = files.Select(file => file.Recording).OfType<Guid>().ToHashSet();
        var songs = edition.Tracks
            .Where(track => !track.IsPlaceholder || (track.Recording is { } recording && held.Contains(recording)))
            .ToList();

        if (files.Count == 0 || songs.Count != files.Count || files.Any(file => file.Recording is null))
        {
            return null;
        }

        var lengths = songs.Select(track => track.Length).ToList();
        if (lengths.Any(length => length is null) || lengths.All(length => length!.Value.Ticks % TimeSpan.TicksPerSecond == 0))
        {
            return null;
        }

        var fit = ReleaseFit.For(edition, files);
        if (fit is null || fit.FilesExplained != files.Count || fit.Matches.Any(match => match.Drift is not { } drift || drift > Tolerance))
        {
            return null;
        }

        var byId = files.ToDictionary(file => file.Id);
        var contradicted = fit.Matches.Any(match =>
            MayBeCompactDisc(edition.Media.FirstOrDefault(disc => disc.Position == match.Slot.Disc)?.Format)
            && ContradictsCompactDisc(byId[match.File].Audio));
        return contradicted ? null : fit.Matches;
    }

    /// <summary>
    /// An unknown format may be a CD, the side that claims less. The CD family counts (HDCD, Enhanced CD); a hybrid
    /// SACD does not, since its other layer is where a hi-res rip honestly comes from, unless it is the CD layer alone.
    /// </summary>
    public static bool MayBeCompactDisc(string? format) =>
        format is null
        || format.Contains("(CD layer)", StringComparison.Ordinal)
        || (format.Contains("CD", StringComparison.Ordinal) && !format.Contains("SACD", StringComparison.Ordinal));

    /// <summary>
    /// A CD holds 16-bit 44.1 kHz audio in sectors of 588 samples, so lossless audio at another depth or rate is not a
    /// straight rip, nor is 16/44.1 whose length is not a whole number of sectors. Only ever evidence against: lossy
    /// audio carries padding, an unprobed file says nothing and aligned audio may be a download of the disc's master.
    /// </summary>
    public static bool ContradictsCompactDisc(FileAudio? audio)
    {
        if (audio is not { IsLossless: true })
        {
            return false;
        }

        if (audio.BitDepth is { } depth && depth != 16)
        {
            return true;
        }

        if (audio.SamplingRate is { } rate && rate != CompactDiscSamplingRate)
        {
            return true;
        }

        if (audio.Duration is not { } duration)
        {
            return false;
        }

        var samples = duration.TotalSeconds * CompactDiscSamplingRate;
        var whole = Math.Round(samples);

        // Judged only where the length is a whole number of samples, as a lossless container's is.
        return Math.Abs(samples - whole) < 0.2 && (long)whole % CompactDiscSectorSamples != 0;
    }
}
