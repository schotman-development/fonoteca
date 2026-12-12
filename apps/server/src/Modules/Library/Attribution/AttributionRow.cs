using System.Security.Cryptography;
using System.Text;

namespace Fonoteca.Library.Attribution;

/// <summary>
/// What the attribute pass decided of one album folder, and the basis it decided on. The row is the "we asked" stamp:
/// it is written for a refusal too, so a folder no album fits is not asked again until its files change.
/// </summary>
internal sealed class AttributionRow
{
    public required string FolderId { get; init; }

    /// <summary>What the folder's files were when decided; a different one means the answer is stale.</summary>
    public required string Basis { get; init; }

    /// <summary>The release group claimed; null where the folder is a question.</summary>
    public Guid? AlbumGroupId { get; init; }

    /// <summary>The release group considered, claimed or not.</summary>
    public Guid? ProposedGroupId { get; init; }

    /// <summary>The release of the one proven pressing; null without one.</summary>
    public Guid? ReleaseId { get; init; }

    public required int EditionsProven { get; init; }
    public required FolderOrderOutcome Order { get; init; }
    public required IReadOnlyList<FileAttribution> Files { get; init; }
    public required DateTimeOffset AskedUtc { get; init; }
}

/// <summary>One file's place on its folder's album.</summary>
internal sealed record FileAttribution(string SongKey, AttributionOutcome Outcome, Guid? RecordingId, int? Disc, int? Track, int? Position);

/// <summary>What a folder's files and the releases they name were when the pass decided, as one comparable string.</summary>
internal static class AttributionBasis
{
    public static string Of(IEnumerable<StoredSong> songs)
    {
        var text = new StringBuilder();
        foreach (var song in songs.OrderBy(song => song.Key, StringComparer.Ordinal))
        {
            text.Append(song.Key).Append('|').Append(song.Size).Append('|').Append(song.Modified.UtcTicks).Append('|')
                .Append(song.RecordingId).Append('|').Append(song.Facts.ReleaseId).Append('|').Append(song.Disc).Append('|').Append(song.Track).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
