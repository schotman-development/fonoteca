using Fonoteca.Sdk.MusicBrainz;

namespace Fonoteca.Library.Attribution;

/// <param name="Disc">The medium's position.</param>
/// <param name="Position">1-based within the disc.</param>
internal sealed record PrintedTrack(int Disc, int Position, string? Number, string Title, TimeSpan? Length, Guid? Recording)
{
    /// <summary>A position holding no song, see <see cref="TrackTitles"/>.</summary>
    public bool IsPlaceholder => TrackTitles.IsPlaceholder(Title);
}

internal sealed record PrintedMedium(int Position, string? Format);

/// <summary>One edition of an album as MusicBrainz prints it, with its track list flattened disc by disc.</summary>
internal sealed record Pressing(
    Guid Id,
    Guid? ReleaseGroupId,
    string? Status,
    IReadOnlyList<PrintedMedium> Media,
    IReadOnlyList<PrintedTrack> Tracks)
{
    public bool IsOfficial => string.Equals(Status, "Official", StringComparison.OrdinalIgnoreCase);

    /// <summary>A transliteration of another release that prints its lengths: not a pressing.</summary>
    public bool IsPseudo => string.Equals(Status, "Pseudo-Release", StringComparison.OrdinalIgnoreCase);

    public static Pressing Of(MusicBrainzRelease release) =>
        new(
            release.Id,
            release.ReleaseGroupId,
            release.Status,
            [.. release.Media.Select(medium => new PrintedMedium(medium.Position, medium.Format))],
            [.. release.Media
                .OrderBy(medium => medium.Position)
                .SelectMany(medium => medium.Tracks
                    .OrderBy(track => track.Position)
                    .Select(track => new PrintedTrack(
                        medium.Position,
                        track.Position,
                        track.Number,
                        track.Title,
                        track.LengthMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null,
                        track.RecordingId)))]);
}
