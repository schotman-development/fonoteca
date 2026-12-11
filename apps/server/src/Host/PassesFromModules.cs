using Fonoteca.Kernel.Jobs;

namespace Fonoteca.Host;

/// <summary>Every module's passes as the one flow.</summary>
internal sealed class PassesFromModules(IEnumerable<IJobSource> sources) : IPasses
{
    public async Task<FlowStatus> GetAsync(CancellationToken cancellationToken)
    {
        var reports = new List<JobProgress>();
        foreach (var source in sources)
        {
            reports.AddRange(await source.GetProgressAsync(cancellationToken).ConfigureAwait(false));
        }

        return PassFlow.Build(reports);
    }

    public async Task<bool> CancelAsync(string pass, CancellationToken cancellationToken)
    {
        foreach (var source in sources)
        {
            if (await source.CancelAsync(pass, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }
}
