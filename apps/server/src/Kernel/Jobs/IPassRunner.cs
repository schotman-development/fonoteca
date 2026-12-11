namespace Fonoteca.Kernel.Jobs;

/// <summary>A pass that can be started by hand or by the flow, and waited for.</summary>
public interface IPassRunner
{
    /// <summary>One of <see cref="PassFlow.Passes"/>.</summary>
    string Pass { get; }

    /// <summary>Completes when the pass has ended; joins one that is running already.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
