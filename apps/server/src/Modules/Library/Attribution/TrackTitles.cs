namespace Fonoteca.Library.Attribution;

/// <summary>
/// The titles MusicBrainz gives a position that holds no song: the silent run before a hidden track and an
/// enhanced CD's data session. They count towards a pressing only where a file holds one, because a rip that
/// kept the silent tracks has a file on every position. Matched exactly, since a song really called "Silence" is a song.
/// </summary>
internal static class TrackTitles
{
    public const string Silence = "[silence]";
    public const string DataTrack = "[data track]";

    public static bool IsPlaceholder(string? title) => title is Silence or DataTrack;
}
