namespace Fonoteca.Library.Catalogue;

/// <summary>One page of a list that has <paramref name="Total"/> entries however the page is cut.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

public static class Paging
{
    public const int DefaultCount = 50;
    public const int MostPerPage = 200;

    /// <summary>A count a client may ask for: at least 1, at most <see cref="MostPerPage"/>.</summary>
    public static int ClampCount(int? count) => Math.Clamp(count ?? DefaultCount, 1, MostPerPage);
}
