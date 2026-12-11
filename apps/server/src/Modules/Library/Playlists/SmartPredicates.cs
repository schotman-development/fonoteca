using System.Linq.Expressions;
using Fonoteca.Library.Index;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Library.Playlists;

/// <summary>Smart rules as one <c>WHERE</c> over the songs of the index. The rules are checked first (<see cref="SmartRulesCheck"/>).</summary>
internal static class SmartPredicates
{
    private static readonly Expression<Func<SongRow, bool>> Anything = _ => true;

    public static Expression<Func<SongRow, bool>> Of(SmartGroup group, LibraryDbContext context, DateTimeOffset now)
    {
        var parts = group.Conditions.Select(condition => Of(condition, context, now))
            .Concat(group.Groups.Select(inner => Of(inner, context, now)))
            .ToList();
        return parts.Count == 0 ? Anything : Combine(parts, group.Match == SmartMatch.All);
    }

    private static Expression<Func<SongRow, bool>> Of(SmartCondition condition, LibraryDbContext context, DateTimeOffset now)
    {
        var values = condition.Values;
        var first = values[0];
        return condition.Field switch
        {
            SmartFields.Title => Text(song => song.TitleKey, condition.Operator, Text(first)),
            SmartFields.ArtistName => Text(song => song.ArtistKey, condition.Operator, Text(first)),
            SmartFields.Path => Path(condition.Operator, first),
            SmartFields.Album => Album(context, condition.Operator, Text(first)),
            SmartFields.Genre => OneOf(condition.Operator, values.Select(value => Text(value)).Select<string, Expression<Func<SongRow, bool>>>(key => song => song.GenreKeys.Contains(key))),
            SmartFields.Artist => OneOf(condition.Operator, values.Select<string, Expression<Func<SongRow, bool>>>(id => song => song.ArtistIds.Contains(id))),
            SmartFields.Format => OneOf(condition.Operator, values.Select(value => value.ToLowerInvariant()).Select<string, Expression<Func<SongRow, bool>>>(codec => song => song.Codec == codec)),
            SmartFields.Year => Number(song => song.Year, condition.Operator, Whole(first)),
            SmartFields.BitDepth => Number(song => song.BitDepth, condition.Operator, Whole(first)),
            SmartFields.SamplingRate => Number(song => song.SamplingRate, condition.Operator, Whole(first)),
            SmartFields.BitRate => Number(song => song.BitRateKbps, condition.Operator, Whole(first)),
            SmartFields.Added => AddedWithin(now - TimeSpan.FromDays(Whole(first))),
            _ => throw new ArgumentException($"No such field: {condition.Field}", nameof(condition)),
        };
    }

    private static string Text(string value) => Library.Text.Fold(value);

    private static int Whole(string value) => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static Expression<Func<SongRow, bool>> Text(Expression<Func<SongRow, string>> text, string op, string value) =>
        TextTest(text, op, value);

    /// <summary>Paths are not folded in the index, so they are matched without case by the database.</summary>
    private static Expression<Func<SongRow, bool>> Path(string op, string value)
    {
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        var pattern = new Holder<string>(op is SmartOperators.Contains or SmartOperators.DoesNotContain ? $"%{escaped}%" : escaped);
        Expression<Func<SongRow, bool>> like = song => EF.Functions.ILike(song.Path, pattern.Value);
        return op is SmartOperators.Is or SmartOperators.Contains
            ? like
            : Expression.Lambda<Func<SongRow, bool>>(Expression.Not(like.Body), like.Parameters);
    }

    private static Expression<Func<SongRow, bool>> AddedWithin(DateTimeOffset since) =>
        song => song.Added >= since;

    /// <summary>A song with no album matches no title, so "is not" and "does not contain" take it in.</summary>
    private static Expression<Func<SongRow, bool>> Album(LibraryDbContext context, string op, string value)
    {
        var isNegative = op is SmartOperators.IsNot or SmartOperators.DoesNotContain;
        var matching = TextTest<AlbumRow>(album => album.SortKey, isNegative ? Positive(op) : op, value);
        var albumIds = context.Albums.Where(matching).Select(album => album.Id);
        return isNegative
            ? song => song.AlbumId == null || !albumIds.Contains(song.AlbumId)
            : song => song.AlbumId != null && albumIds.Contains(song.AlbumId);
    }

    private static string Positive(string op) => op == SmartOperators.IsNot ? SmartOperators.Is : SmartOperators.Contains;

    private static Expression<Func<TRow, bool>> TextTest<TRow>(Expression<Func<TRow, string>> text, string op, string value)
    {
        // A value read from a holder is a query parameter; a constant would be written into the SQL.
        var parameter = Expression.Property(Expression.Constant(new Holder<string>(value)), nameof(Holder<string>.Value));
        Expression contains() => Expression.Call(text.Body, nameof(string.Contains), Type.EmptyTypes, parameter);
        Expression body = op switch
        {
            SmartOperators.Is => Expression.Equal(text.Body, parameter),
            SmartOperators.IsNot => Expression.NotEqual(text.Body, parameter),
            SmartOperators.Contains => contains(),
            _ => Expression.Not(contains()),
        };
        return Expression.Lambda<Func<TRow, bool>>(body, text.Parameters);
    }

    private static Expression<Func<SongRow, bool>> Number(Expression<Func<SongRow, int?>> number, string op, int value)
    {
        var parameter = Expression.Convert(
            Expression.Property(Expression.Constant(new Holder<int>(value)), nameof(Holder<int>.Value)),
            typeof(int?));
        Expression body = op switch
        {
            SmartOperators.Is => Expression.Equal(number.Body, parameter),
            SmartOperators.IsNot => Expression.NotEqual(number.Body, parameter),
            SmartOperators.AtLeast => Expression.GreaterThanOrEqual(number.Body, parameter),
            _ => Expression.LessThanOrEqual(number.Body, parameter),
        };
        return Expression.Lambda<Func<SongRow, bool>>(body, number.Parameters);
    }

    private static Expression<Func<SongRow, bool>> OneOf(string op, IEnumerable<Expression<Func<SongRow, bool>>> choices)
    {
        var any = Combine([.. choices], all: false);
        return op == SmartOperators.IsAnyOf ? any : Expression.Lambda<Func<SongRow, bool>>(Expression.Not(any.Body), any.Parameters);
    }

    /// <summary>Joined in halves, so the tree is as deep as the logarithm of the parts, not as many as they are.</summary>
    private static Expression<Func<SongRow, bool>> Combine(List<Expression<Func<SongRow, bool>>> parts, bool all)
    {
        var song = parts[0].Parameters[0];
        return Expression.Lambda<Func<SongRow, bool>>(Join(parts.Select(part => Unified(part, song)).ToArray(), all), song);
    }

    private static Expression Join(ReadOnlySpan<Expression> parts, bool all) =>
        parts.Length == 1
            ? parts[0]
            : all
                ? Expression.AndAlso(Join(parts[..(parts.Length / 2)], all), Join(parts[(parts.Length / 2)..], all))
                : Expression.OrElse(Join(parts[..(parts.Length / 2)], all), Join(parts[(parts.Length / 2)..], all));

    private static Expression Unified(Expression<Func<SongRow, bool>> part, ParameterExpression song) =>
        new ParameterReplacer(part.Parameters[0], song).Visit(part.Body);

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private sealed record Holder<TValue>(TValue Value);
}
