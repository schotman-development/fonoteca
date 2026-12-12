using Fonoteca.Library.Quality;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Attribution;

/// <summary>What the index holds of one file that attribution reads.</summary>
internal sealed record StoredSong(
    string Key,
    string Path,
    long Size,
    DateTimeOffset Modified,
    int Disc,
    int Track,
    string? RecordingId,
    FileFacts Facts)
{
    public Guid? Recording => Guid.TryParse(RecordingId, out var id) ? id : null;

    /// <summary>The release the file's own tags name, which is where candidates come from.</summary>
    public Guid? TaggedRelease => Guid.TryParse(Facts.ReleaseId, out var id) ? id : null;

    /// <param name="groupsOf">The release groups of the candidates that print each recording.</param>
    public FolderSong ToFolderSong(IReadOnlyDictionary<Guid, HashSet<Guid>> groupsOf) =>
        new(
            Key,
            Path,
            Recording,
            Recording is { } recording && groupsOf.TryGetValue(recording, out var groups) ? groups : [],
            new HashSet<Guid>(),
            Facts.Duration,
            new FileAudio(AudioQuality.IsLossless(Facts.Codec), Facts.BitDepth, Facts.SamplingRate, Facts.Duration),
            Disc > 0 ? Disc : null,
            Track > 0 ? Track : null);
}
