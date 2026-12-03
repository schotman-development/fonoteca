namespace Fonoteca.Library.Browsing;

/// <summary>
/// The roots a read looks in. What lies in no root of it does not exist for that read: it is not
/// listed, found, counted or served, and what only holds such things is left out with them.
/// </summary>
/// <param name="RootIds">Null for every root; empty for none.</param>
public sealed record MusicScope(IReadOnlyList<int>? RootIds)
{
    public static readonly MusicScope Everything = new((IReadOnlyList<int>?)null);

    public bool Holds(int rootId) => RootIds is null || RootIds.Contains(rootId);

    public bool Equals(MusicScope? other) =>
        other is not null
        && (RootIds is null || other.RootIds is null
            ? RootIds == other.RootIds
            : RootIds.SequenceEqual(other.RootIds));

    public override int GetHashCode() => RootIds?.Count ?? -1;
}
