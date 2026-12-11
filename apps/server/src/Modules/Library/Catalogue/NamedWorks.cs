using Fonoteca.Library.Browsing;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Catalogue;

/// <summary>A work the tags of songs name, once however many songs and spellings name it.</summary>
internal sealed class NamedWork
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? MusicBrainzId { get; set; }
    public string? Composer { get; set; }
    public int Songs { get; set; }
}

internal static class NamedWorks
{
    /// <summary>
    /// Every work named in the scope, in one query that reads no song whole. A work is its MusicBrainz id where
    /// a tag states one, else its name in lower case; the composer is one a song of it names.
    /// </summary>
    public static async Task<List<NamedWork>> NamedWorksAsync(this LibraryDbContext context, MusicScope scope, CancellationToken cancellationToken)
    {
        var roots = RootFilter.Of(scope);
        return await context.Database.SqlQuery<NamedWork>($"""
            select coalesce(w ->> 'MusicBrainzId', lower(w ->> 'Name')) as "Key",
                   max(w ->> 'Name') as "Name",
                   max(w ->> 'MusicBrainzId') as "MusicBrainzId",
                   max(s."Song" ->> 'Composer') as "Composer",
                   count(distinct s."SongId")::integer as "Songs"
            from library."Songs" s
            cross join lateral jsonb_array_elements(
                case when jsonb_typeof(s."Song" -> 'Works') = 'array' then s."Song" -> 'Works' else '[]'::jsonb end) w
            where ({roots.All} or s."RootId" = any({roots.Ids})) and coalesce(w ->> 'Name', '') <> ''
            group by 1
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
