namespace Fonoteca.Kernel.Jobs;

/// <param name="Status">Each step of the flow and how far it is.</param>
/// <param name="IsFlowRunning">The chain is under way, or one step was started through it by hand.</param>
/// <param name="LastFullRunFinishedUtc">The last time every available step ran to its end; null before the first.</param>
/// <param name="FileWritesAllowed">Off, the flow's writing steps are a dry run.</param>
/// <param name="RunsAfterScan">Whether the whole flow starts when a scan ends by itself.</param>
public sealed record FlowView(
    FlowStatus Status,
    bool IsFlowRunning,
    DateTimeOffset? LastFullRunFinishedUtc,
    bool FileWritesAllowed,
    bool RunsAfterScan);

public enum FlowStart
{
    Started,

    /// <summary>The flow is under way: one run at a time.</summary>
    AlreadyRunning,

    /// <summary>The step is not one of the seven.</summary>
    UnknownStep,

    /// <summary>No module implements the step.</summary>
    NotAvailable,
}

/// <summary>Runs the seven steps in order, or one of them, in the background.</summary>
public interface IFlow
{
    Task<FlowView> GetAsync(CancellationToken cancellationToken);

    /// <summary>Starts the whole flow, or only <paramref name="pass"/> where one is named. Returns without waiting.</summary>
    Task<FlowStart> StartAsync(string? pass, CancellationToken cancellationToken);
}
