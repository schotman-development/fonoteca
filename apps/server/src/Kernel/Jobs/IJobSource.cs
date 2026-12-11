namespace Fonoteca.Kernel.Jobs;

/// <summary>What a module tells the host about the passes it runs.</summary>
public interface IJobSource
{
    Task<IReadOnlyList<JobProgress>> GetProgressAsync(CancellationToken cancellationToken);

    /// <summary>False where the pass is not this source's, is not running or cannot be stopped.</summary>
    Task<bool> CancelAsync(string pass, CancellationToken cancellationToken);
}
