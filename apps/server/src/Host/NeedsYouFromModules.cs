using Fonoteca.Kernel.NeedsYou;

namespace Fonoteca.Host;

/// <summary>What every module says needs a person, added up.</summary>
internal sealed class NeedsYouFromModules(IEnumerable<INeedsYouSource> sources) : INeedsYou
{
    public async Task<NeedsYouCounts> CountAsync(CancellationToken cancellationToken)
    {
        var reports = new List<NeedCount>();
        foreach (var source in sources)
        {
            reports.AddRange(await source.CountAsync(cancellationToken).ConfigureAwait(false));
        }

        return NeedsYouCounts.Sum(reports);
    }
}
