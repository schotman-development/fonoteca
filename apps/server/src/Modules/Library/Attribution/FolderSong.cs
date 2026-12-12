using System.Text.Json.Serialization;

namespace Fonoteca.Library.Attribution;

/// <summary>What the audio could say against a compact disc; unknown parts say nothing.</summary>
internal sealed record FileAudio(bool IsLossless, int? BitDepth, int? SamplingRate, TimeSpan? Duration);

/// <summary>One file in an album folder, as the folder's rules read it.</summary>
/// <param name="Id">The song row's key.</param>
/// <param name="Recording">The recording the file's tags state; null for a file with none.</param>
/// <param name="Groups">The release groups of the candidates that print the recording.</param>
/// <param name="Linked">Every other recording the file's fingerprint cluster is linked to; empty until a source says.</param>
/// <param name="Duration">The probe's decoded length.</param>
internal sealed record FolderSong(
    string Id,
    string Path,
    Guid? Recording,
    IReadOnlySet<Guid> Groups,
    IReadOnlySet<Guid> Linked,
    TimeSpan? Duration,
    FileAudio? Audio,
    int? TaggedDisc,
    int? TaggedTrack);

internal readonly record struct TrackSlot(int Disc, int Position);

internal sealed record SlotMatch(TrackSlot Slot, string File, Guid Recording, TimeSpan? Drift);

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum AttributionOutcome
{
    /// <summary>The album is known and exactly one pressing of it is proven.</summary>
    Attributed,

    /// <summary>The album is known; no pressing is proven, or more than one is.</summary>
    GroupOnly,

    /// <summary>The album is known and none of its editions prints this file.</summary>
    OnNoEdition,

    /// <summary>The tagged order is reversed by every official edition and no pressing is proven: a question.</summary>
    OrderContradicted,

    /// <summary>No candidate prints the recording at all.</summary>
    NoCandidate,

    /// <summary>Candidates print it, but none explains the folder well enough or two explain it alike.</summary>
    NoConfidentFit,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum FolderOrderOutcome
{
    NotChecked,
    Corroborated,
    Uncorroborated,
    TakenFromEditions,
    Contradicted,
}

/// <param name="Slot">Where the proven pressing prints the file; null without one.</param>
/// <param name="Position">Its place in the folder's order from 1; null where the folder has none.</param>
internal sealed record FileDecision(string File, AttributionOutcome Outcome, Guid? Recording, TrackSlot? Slot, int? Position);

/// <param name="Album">The release group claimed; null when the folder is a question.</param>
/// <param name="Proposed">The album that was considered, claimed or not.</param>
/// <param name="Edition">The one pressing proven; null when none is, or more than one.</param>
/// <param name="EditionsProven">Above one means none is claimed.</param>
internal sealed record FolderDecision(
    Guid? Album,
    Guid? Proposed,
    Pressing? Edition,
    int EditionsProven,
    FolderOrderOutcome Order,
    IReadOnlyList<FileDecision> Files,
    Pressing? Best);
