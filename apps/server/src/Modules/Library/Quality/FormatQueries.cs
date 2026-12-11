using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Quality;

internal static class FormatQueries
{
    /// <summary>
    /// What each album is, in one grouped query however many songs: by album id, or by folder id for songs
    /// with no album. The group is the format, so the rows read are about as many as albums.
    /// </summary>
    public static async Task<Dictionary<string, AlbumFormatFacts>> FormatsAsync(
        this IQueryable<SongRow> songs,
        CancellationToken cancellationToken)
    {
        var groups = await songs
            .GroupBy(song => new { Key = song.AlbumId ?? song.FolderId, song.Codec, song.BitDepth, song.SamplingRate })
            .Select(group => new
            {
                group.Key.Key,
                group.Key.Codec,
                group.Key.BitDepth,
                group.Key.SamplingRate,
                Files = group.Count(),
                BitRate = group.Average(song => (double?)song.BitRateKbps),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return groups
            .Where(group => group.Key is not null)
            .GroupBy(group => group.Key!)
            .ToDictionary(
                each => each.Key,
                each => AlbumFormat.Of([.. each.Select(group => new FormatGroup(
                    group.Codec, group.BitDepth, group.SamplingRate, group.BitRate, group.Files))])!);
    }
}
