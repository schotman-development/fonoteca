using System.Linq.Expressions;
using Fonoteca.Library.Browsing;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Index;

/// <summary>The questions several readers of the index ask.</summary>
internal static class Queries
{
    public static IQueryable<TRow> Within<TRow>(this IQueryable<TRow> rows, MusicScope scope)
        where TRow : class, IRooted
    {
        if (scope.RootIds is null)
        {
            return rows;
        }

        var roots = scope.RootIds.ToArray();
        return rows.Where(row => roots.Contains(row.RootId));
    }

    /// <summary>Each song once: the copy first by root and path among those in the scope.</summary>
    public static IQueryable<SongRow> FirstCopies(this LibraryDbContext context, MusicScope scope)
    {
        var copies = context.Songs.Within(scope);
        return copies.Where(song => !copies.Any(other =>
            other.SongId == song.SongId
            && (other.RootId < song.RootId
                || (other.RootId == song.RootId && other.Path.CompareTo(song.Path) < 0))));
    }

    /// <summary>By artist, album and track: the order songs are paged through in.</summary>
    public static IQueryable<SongRow> InLibraryOrder(this IQueryable<SongRow> songs) =>
        songs.OrderBy(song => song.ArtistKey)
            .ThenBy(song => song.AlbumId)
            .ThenBy(song => song.Disc)
            .ThenBy(song => song.Track)
            .ThenBy(song => song.RootId)
            .ThenBy(song => song.Path);

    /// <summary>Every word is a query parameter, and PostgreSQL takes 65,535 of them.</summary>
    private const int MostWords = 1000;

    /// <summary>Rows whose text holds every word, of the first <see cref="MostWords"/>.</summary>
    public static IQueryable<TRow> Matching<TRow>(
        this IQueryable<TRow> rows,
        string text,
        Expression<Func<TRow, string>> searched)
    {
        var contains = Text.Words(text).Distinct().Take(MostWords)
            .Select(word => (Expression)Expression.Call(
                searched.Body,
                nameof(string.Contains),
                Type.EmptyTypes,
                Expression.Property(Expression.Constant(new Word(word)), nameof(Word.Value))))
            .ToArray();
        return contains.Length == 0
            ? rows
            : rows.Where(Expression.Lambda<Func<TRow, bool>>(AllOf(contains), searched.Parameters));
    }

    /// <summary>
    /// Halved again and again, so the tree is as deep as the logarithm of the words: a chain of
    /// ANDs, or a Where per word, is as deep as they are many and overflows the stack in the
    /// thousands.
    /// </summary>
    private static Expression AllOf(ReadOnlySpan<Expression> conditions) =>
        conditions.Length == 1
            ? conditions[0]
            : Expression.AndAlso(
                AllOf(conditions[..(conditions.Length / 2)]),
                AllOf(conditions[(conditions.Length / 2)..]));

    /// <summary>The artists as one reader sees them: their albums counted within the scope.</summary>
    public static async Task<IReadOnlyList<ArtistSummary>> ToSummariesAsync(
        this LibraryDbContext context,
        IReadOnlyList<ArtistRow> artists,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (artists.Count == 0)
        {
            return [];
        }

        var ids = artists.Select(artist => artist.Id).ToArray();
        var billed = await context.Albums.Within(scope)
            .Where(album => album.ArtistIds.Any(id => ids.Contains(id)))
            .Select(album => album.ArtistIds)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ToSummaries(artists, billed, scope);
    }

    /// <summary>The artists with their albums counted from the billing of the albums in the scope.</summary>
    public static IReadOnlyList<ArtistSummary> ToSummaries(
        IReadOnlyList<ArtistRow> artists,
        IEnumerable<string[]> billed,
        MusicScope scope)
    {
        var counts = billed.SelectMany(each => each).CountBy(id => id).ToDictionary();
        return artists
            .Select(artist => artist.Summary with
            {
                AlbumCount = counts.GetValueOrDefault(artist.Id),
                HasCover = artist.ImageRootId is { } root && scope.Holds(root),
            })
            .ToList();
    }

    /// <summary>The artists a song in the scope names; null where the scope is everything.</summary>
    public static async Task<HashSet<string>?> FindVisibleArtistIdsAsync(
        this LibraryDbContext context,
        MusicScope scope,
        CancellationToken cancellationToken)
    {
        if (scope.RootIds is null)
        {
            return null;
        }

        var named = await context.Songs.Within(scope)
            .Select(song => song.ArtistIds)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return named.SelectMany(ids => ids).ToHashSet();
    }

    /// <summary>Holds a word where EF reads it as a parameter rather than writing it into the SQL.</summary>
    private sealed record Word(string Value);
}
