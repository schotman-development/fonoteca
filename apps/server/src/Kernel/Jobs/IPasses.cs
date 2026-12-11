namespace Fonoteca.Kernel.Jobs;

/// <summary>The passes of every module as one flow; the host implements it over the sources.</summary>
public interface IPasses
{
    Task<FlowStatus> GetAsync(CancellationToken cancellationToken);

    /// <summary>False where no source could stop the pass.</summary>
    Task<bool> CancelAsync(string pass, CancellationToken cancellationToken);
}
