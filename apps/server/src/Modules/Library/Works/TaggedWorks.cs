using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Works;

/// <summary>One work a song's tags name, with who its tags say wrote it.</summary>
internal sealed class WorkSongRow
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? MusicBrainzId { get; set; }
    public string SongId { get; set; } = "";
    public string? AlbumId { get; set; }
    public string[] Composers { get; set; } = [];
    public string[] Lyricists { get; set; } = [];
}

/// <summary>A work once, however many songs and spellings name it.</summary>
internal sealed record TaggedWork(
    string Id,
    string Name,
    string? MusicBrainzId,
    IReadOnlyList<string> Composers,
    IReadOnlyList<string> Lyricists,
    IReadOnlySet<string> SongIds,
    IReadOnlySet<string> AlbumIds);

internal static class TaggedWorks
{
    private const int MostCovers = 4;

    /// <summary>
    /// Every work the songs in the scope name. A work is its MusicBrainz id where a tag states one, else its
    /// name in lower case, as the search and the home page count them.
    /// </summary>
    public static async Task<List<TaggedWork>> ListAsync(this LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken)
    {
        var roots = RootFilter.Of(scope);
        var rows = await context.Database.SqlQuery<WorkSongRow>($"""
            select coalesce(w ->> 'MusicBrainzId', lower(w ->> 'Name')) as "Key",
                   w ->> 'Name' as "Name",
                   w ->> 'MusicBrainzId' as "MusicBrainzId",
                   s."SongId" as "SongId",
                   s."AlbumId" as "AlbumId",
                   array(select jsonb_array_elements_text(
                       case when jsonb_typeof(s."Facts" -> 'Composers') = 'array' then s."Facts" -> 'Composers' else '[]'::jsonb end)) as "Composers",
                   array(select c -> 'Artist' ->> 'Name'
                       from jsonb_array_elements(
                           case when jsonb_typeof(s."Song" -> 'Credits') = 'array' then s."Song" -> 'Credits' else '[]'::jsonb end) c
                       where c ->> 'Role' = 'lyricist') as "Lyricists"
            from library."Songs" s
            cross join lateral jsonb_array_elements(
                case when jsonb_typeof(s."Song" -> 'Works') = 'array' then s."Song" -> 'Works' else '[]'::jsonb end) w
            where ({roots.All} or s."RootId" = any({roots.Ids})) and coalesce(w ->> 'Name', '') <> ''
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.GroupBy(row => row.Key).Select(Group)];
    }

    /// <summary>A work as the list shows it; covers are the first albums holding it that have one.</summary>
    public static async Task<List<WorkListEntry>> EntriesAsync(
        this LibraryDbContext context,
        IReadOnlyList<TaggedWork> works,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        var albumIds = works.SelectMany(work => work.AlbumIds).Distinct().ToArray();
        var covered = (await context.Albums.Within(scope)
            .Where(album => albumIds.Contains(album.Id) && (album.CoverPath != null || album.PicturePath != null))
            .Select(album => album.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet();
        return
        [
            .. works.Select(work => new WorkListEntry
            {
                Id = work.Id,
                Title = work.Name,
                Kind = WorkKind.Of(work.Name),
                MusicBrainzId = work.MusicBrainzId,
                Writers = [.. work.Composers.Concat(work.Lyricists).DistinctBy(Text.Fold)],
                Covers = [.. work.AlbumIds.Where(covered.Contains).Order(StringComparer.Ordinal).Take(MostCovers)],
                RecordingCount = work.SongIds.Count,
            }),
        ];
    }

    private static TaggedWork Group(IGrouping<string, WorkSongRow> rows) =>
        new(
            "wk-" + Text.Hash(rows.Key),
            rows.GroupBy(row => row.Name).OrderByDescending(name => name.Count()).ThenBy(name => name.Key, StringComparer.Ordinal).First().Key,
            rows.Select(row => row.MusicBrainzId).FirstOrDefault(id => id is not null),
            Names(rows.SelectMany(row => row.Composers)),
            Names(rows.SelectMany(row => row.Lyricists)),
            rows.Select(row => row.SongId).ToHashSet(),
            rows.Select(row => row.AlbumId).OfType<string>().ToHashSet());

    private static string[] Names(IEnumerable<string> names) =>
        [.. names.Where(name => name.Length > 0).DistinctBy(Text.Fold).Order(StringComparer.Ordinal)];
}
