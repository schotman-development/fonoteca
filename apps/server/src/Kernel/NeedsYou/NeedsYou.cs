using System.Text.Json.Serialization;

namespace Fonoteca.Kernel.NeedsYou;

/// <summary>What the library cannot settle alone, one kind of question each.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NeedKind
{
    Unidentified,
    Duplicates,
    Incomplete,
    Upgrades,
    Damaged,
}

public sealed record NeedCount(NeedKind Kind, int Count);

/// <param name="Kinds">Every kind, in order, zero where nobody reports it.</param>
public sealed record NeedsYouCounts(IReadOnlyList<NeedCount> Kinds)
{
    public int Total => Kinds.Sum(kind => kind.Count);

    /// <summary>Adds the reports up by kind; a kind nobody reports, or a negative count, is zero.</summary>
    public static NeedsYouCounts Sum(IEnumerable<NeedCount> reports)
    {
        var totals = reports
            .GroupBy(report => report.Kind)
            .ToDictionary(group => group.Key, group => group.Sum(report => Math.Max(0, report.Count)));
        return new([.. Enum.GetValues<NeedKind>().Select(kind => new NeedCount(kind, totals.GetValueOrDefault(kind)))]);
    }
}

/// <summary>What a module reports; a kind it does not implement yet it leaves out or reports as zero.</summary>
public interface INeedsYouSource
{
    Task<IReadOnlyList<NeedCount>> CountAsync(CancellationToken cancellationToken);
}

/// <summary>The counts of every source added together; the host implements it.</summary>
public interface INeedsYou
{
    Task<NeedsYouCounts> CountAsync(CancellationToken cancellationToken);
}
