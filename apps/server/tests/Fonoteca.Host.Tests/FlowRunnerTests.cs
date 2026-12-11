using Fonoteca.Kernel.Events;
using Fonoteca.Kernel.Facts;
using Fonoteca.Kernel.Jobs;
using Fonoteca.Library.Browsing;
using Fonoteca.Library.Scan;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fonoteca.Host.Tests;

public sealed class FlowRunnerTests
{
    private sealed class Step(string pass, Func<Task>? body = null) : IPassRunner
    {
        public string Pass { get; } = pass;

        public Task RunAsync(CancellationToken cancellationToken) => body?.Invoke() ?? Task.CompletedTask;
    }

    internal sealed class Log : IEventLog
    {
        public List<NewEvent> Events { get; } = [];

        public Task AppendAsync(NewEvent newEvent, CancellationToken cancellationToken)
        {
            Events.Add(newEvent);
            return Task.CompletedTask;
        }
    }

    internal sealed class LastRun(DateTimeOffset? last) : IActivity
    {
        public Task<ActivityPage> GetPageAsync(ActivityQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ActivityUndo> UndoAsync(string eventId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastAsync(string source, CancellationToken cancellationToken) =>
            Task.FromResult(source == FlowRunner.FullRunSource ? last : null);
    }

    internal sealed class Nothing : IPasses
    {
        public Task<FlowStatus> GetAsync(CancellationToken cancellationToken) => Task.FromResult(PassFlow.Build([]));

        public Task<bool> CancelAsync(string pass, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    internal sealed class Facts : ISystemFacts
    {
        public Task<SystemFacts> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new SystemFacts(false, []));
    }

    internal sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

    private static readonly DateTimeOffset Yesterday = new(2026, 12, 9, 3, 42, 0, TimeSpan.Zero);

    private static (FlowRunner Flow, Log Log) Build(bool runsAfterScan, DateTimeOffset? last, params Step[] steps)
    {
        var log = new Log();
        var flow = new FlowRunner(
            steps, new Nothing(), log, new LastRun(last), new Facts(),
            new SystemOptions { RunFlowAfterScan = runsAfterScan }, new Lifetime(), NullLogger<FlowRunner>.Instance);
        return (flow, log);
    }

    private static async Task WaitUntilIdleAsync(FlowRunner flow)
    {
        var token = TestContext.Current.CancellationToken;
        for (var tries = 0; tries < 400 && (await flow.GetAsync(token)).IsFlowRunning; tries++)
        {
            await Task.Delay(10, token);
        }

        Assert.False((await flow.GetAsync(token)).IsFlowRunning);
    }

    [Fact]
    public async Task TheWholeFlowRunsTheAvailableStepsInOrderAndSkipsTheRest()
    {
        var order = new List<string>();
        var (flow, log) = Build(true, null, new Step("Probe", () => { order.Add("Probe"); return Task.CompletedTask; }), new Step("Scan", () => { order.Add("Scan"); return Task.CompletedTask; }));

        var started = await flow.StartAsync(null, TestContext.Current.CancellationToken);
        await WaitUntilIdleAsync(flow);

        Assert.Equal(FlowStart.Started, started);
        Assert.Equal(["Scan", "Probe"], order);
        var told = Assert.Single(log.Events);
        Assert.Equal(FlowRunner.FullRunSource, told.Source);
        Assert.Equal(2, told.Counts["steps"]);
    }

    [Fact]
    public async Task AFlowUnderWayRefusesASecondRun()
    {
        var release = new TaskCompletionSource();
        var (flow, _) = Build(true, null, new Step("Scan", () => release.Task));

        await flow.StartAsync(null, TestContext.Current.CancellationToken);
        var second = await flow.StartAsync(null, TestContext.Current.CancellationToken);
        var byHand = await flow.StartAsync("Scan", TestContext.Current.CancellationToken);
        var running = (await flow.GetAsync(TestContext.Current.CancellationToken)).IsFlowRunning;
        release.SetResult();
        await WaitUntilIdleAsync(flow);

        Assert.Equal(FlowStart.AlreadyRunning, second);
        Assert.Equal(FlowStart.AlreadyRunning, byHand);
        Assert.True(running);
    }

    [Fact]
    public async Task OneStepByHandRunsOnlyThatStepAndIsNotAFullRun()
    {
        var order = new List<string>();
        var (flow, log) = Build(true, null, new Step("Scan", () => { order.Add("Scan"); return Task.CompletedTask; }), new Step("Probe", () => { order.Add("Probe"); return Task.CompletedTask; }));

        await flow.StartAsync("Probe", TestContext.Current.CancellationToken);
        await WaitUntilIdleAsync(flow);

        Assert.Equal(["Probe"], order);
        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task AStepNobodyImplementsOrNobodyKnowsIsRefused()
    {
        var (flow, _) = Build(true, null, new Step("Scan"));

        Assert.Equal(FlowStart.NotAvailable, await flow.StartAsync("Identify", TestContext.Current.CancellationToken));
        Assert.Equal(FlowStart.UnknownStep, await flow.StartAsync("Dance", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailingStepStopsTheFlowAndItIsNotRecordedAsAFullRun()
    {
        var order = new List<string>();
        var (flow, log) = Build(
            true, null,
            new Step("Scan", () => throw new InvalidOperationException("no")),
            new Step("Probe", () => { order.Add("Probe"); return Task.CompletedTask; }));

        await flow.StartAsync(null, TestContext.Current.CancellationToken);
        await WaitUntilIdleAsync(flow);

        Assert.Empty(order);
        Assert.Equal(FlowRunner.StoppedSource, Assert.Single(log.Events).Source);
    }

    [Fact]
    public async Task AScanThatEndedByItselfIsFollowedByTheStepsAfterIt()
    {
        var order = new List<string>();
        var (flow, log) = Build(true, null, new Step("Scan", () => { order.Add("Scan"); return Task.CompletedTask; }), new Step("Probe", () => { order.Add("Probe"); return Task.CompletedTask; }));

        flow.StartAfterScan();
        await WaitUntilIdleAsync(flow);

        Assert.Equal(["Probe"], order);
        Assert.Equal(FlowRunner.FullRunSource, Assert.Single(log.Events).Source);
    }

    [Fact]
    public async Task NoFlowFollowsAScanWhereThatIsSwitchedOffOrTheFlowIsAlreadyRunning()
    {
        var ran = 0;
        var (off, _) = Build(false, null, new Step("Probe", () => { ran++; return Task.CompletedTask; }));
        off.StartAfterScan();
        await WaitUntilIdleAsync(off);

        var release = new TaskCompletionSource();
        var (busy, _) = Build(true, null, new Step("Scan", () => release.Task), new Step("Probe", () => { ran++; return Task.CompletedTask; }));
        await busy.StartAsync(null, TestContext.Current.CancellationToken);
        busy.StartAfterScan();
        release.SetResult();
        await WaitUntilIdleAsync(busy);

        Assert.Equal(1, ran);
    }

    [Fact]
    public async Task TheViewCarriesTheLastFullRunTheDryRunAndTheAfterScanSetting()
    {
        var (flow, _) = Build(true, Yesterday);

        var view = await flow.GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Yesterday, view.LastFullRunFinishedUtc);
        Assert.False(view.FileWritesAllowed);
        Assert.True(view.RunsAfterScan);
        Assert.All(view.Status.Steps, step => Assert.Equal(PassState.NotAvailable, step.State));
    }

    private sealed class ScanListeningToTheFlow(IEnumerable<IScanFinished> finished) : ILibraryScan
    {
        public int Listeners { get; } = finished.Count();

        public Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(new ScanState(false, 0));

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task TheScanCanBeBuiltWhileTheFlowRunsTheScan()
    {
        // The scan is built with every listener, the flow with every pass runner, and the scan is one of them.
        var services = new ServiceCollection();
        services.AddSingleton<ILibraryScan, ScanListeningToTheFlow>();
        services.AddSingleton<ScanAsPass>();
        services.AddSingleton<IPassRunner>(provider => provider.GetRequiredService<ScanAsPass>());
        services.AddSingleton<IScanFinished, FlowAfterScan>();
        services.AddSingleton<FlowRunner>();
        services.AddSingleton<IPasses, Nothing>();
        services.AddSingleton<IEventLog, Log>();
        services.AddSingleton<IActivity>(new LastRun(null));
        services.AddSingleton<ISystemFacts, Facts>();
        services.AddSingleton(new SystemOptions());
        services.AddSingleton<IHostApplicationLifetime, Lifetime>();
        services.AddLogging();
        using var provider = services.BuildServiceProvider();

        var scan = await Task.Run(() => provider.GetRequiredService<ILibraryScan>()).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, ((ScanListeningToTheFlow)scan).Listeners);
    }
}
