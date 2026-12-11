using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Microsoft.Extensions.Logging;

namespace Fonoteca.Host;

/// <summary>
/// Runs the seven steps in order, each once the one before has ended, and skips a step no module
/// implements. One run at a time, whether of the chain or of a step by hand: two passes over one
/// library write the same rows.
/// </summary>
internal sealed partial class FlowRunner(
    IEnumerable<IPassRunner> runners,
    IPasses passes,
    IEventLog log,
    IActivity activity,
    ISystemFacts facts,
    SystemOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<FlowRunner> logger) : IFlow
{
    /// <summary>The source of the event that says the whole flow ran; its time is "the last full run".</summary>
    internal const string FullRunSource = "Flow";
    internal const string StoppedSource = "Flow.Stopped";

    private readonly Lock _lock = new();
    private Task _run = Task.CompletedTask;

    public async Task<FlowView> GetAsync(CancellationToken cancellationToken)
    {
        bool isRunning;
        lock (_lock)
        {
            isRunning = !_run.IsCompleted;
        }

        return new FlowView(
            await passes.GetAsync(cancellationToken).ConfigureAwait(false),
            isRunning,
            await activity.GetLastAsync(FullRunSource, cancellationToken).ConfigureAwait(false),
            (await facts.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed,
            options.RunFlowAfterScan);
    }

    public Task<FlowStart> StartAsync(string? pass, CancellationToken cancellationToken)
    {
        if (pass is null)
        {
            return Task.FromResult(Begin(PassFlow.Passes, isWholeFlow: true));
        }

        if (!PassFlow.Passes.Contains(pass))
        {
            return Task.FromResult(FlowStart.UnknownStep);
        }

        return Task.FromResult(IsAvailable(pass) ? Begin([pass], isWholeFlow: false) : FlowStart.NotAvailable);
    }

    /// <summary>
    /// A scan ended that the flow did not run: the rest of the flow follows it. Nothing starts where
    /// the flow is under way, which is how a scan the flow began is not followed by a second flow.
    /// </summary>
    public void StartAfterScan()
    {
        if (options.RunFlowAfterScan)
        {
            Begin([.. PassFlow.Passes.Skip(1)], isWholeFlow: true);
        }
    }

    private bool IsAvailable(string pass) => runners.Any(runner => runner.Pass == pass);

    private FlowStart Begin(IReadOnlyList<string> steps, bool isWholeFlow)
    {
        lock (_lock)
        {
            if (!_run.IsCompleted)
            {
                return FlowStart.AlreadyRunning;
            }

            _run = Task.Run(() => RunStepsAsync(steps, isWholeFlow, lifetime.ApplicationStopping));
            return FlowStart.Started;
        }
    }

    private async Task RunStepsAsync(IReadOnlyList<string> steps, bool isWholeFlow, CancellationToken cancellationToken)
    {
        var ran = new List<string>();
        try
        {
            foreach (var pass in steps)
            {
                if (runners.FirstOrDefault(runner => runner.Pass == pass) is not { } runner)
                {
                    continue;
                }

                await runner.RunAsync(cancellationToken).ConfigureAwait(false);
                ran.Add(pass);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
#pragma warning disable CA1031 // Nobody waits for the flow, so this is where a step's failure is said.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
            await TellAsync(StoppedSource, $"The flow stopped after {(ran.Count == 0 ? "no step" : ran[^1])}: a step failed", ran, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (isWholeFlow)
        {
            await TellAsync(FullRunSource, $"Ran the whole flow: {string.Join(", ", ran)}", ran, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task TellAsync(string source, string sentence, List<string> ran, CancellationToken cancellationToken) =>
        log.AppendAsync(
            new NewEvent(source, sentence, new Dictionary<string, long> { ["steps"] = ran.Count }),
            cancellationToken);

    [LoggerMessage(LogLevel.Error, "A step of the flow failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
