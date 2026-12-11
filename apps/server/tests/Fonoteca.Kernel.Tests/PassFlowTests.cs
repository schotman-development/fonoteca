using Fonoteca.Kernel.Jobs;

namespace Fonoteca.Kernel.Tests;

public sealed class PassFlowTests
{
    [Fact]
    public void TheFlowIsSevenStepsInOrderAndEveryOneUnreportedIsNotAvailable()
    {
        var flow = PassFlow.Build([]);

        Assert.Equal(
            ["Scan", "Identify", "Enrich", "Attribute", "Probe", "Analyze", "Write tags"],
            flow.Steps.Select(step => step.Pass));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], flow.Steps.Select(step => step.Step));
        Assert.All(flow.Steps, step =>
        {
            Assert.Equal(7, step.Steps);
            Assert.Equal(PassState.NotAvailable, step.State);
            Assert.Null(step.Progress);
        });
        Assert.Null(flow.Running);
    }

    [Fact]
    public void AReportedPassIsAvailableWithItsProgress()
    {
        var analysing = new JobProgress("Analyze", JobState.Running, ItemsDone: 62, ItemsTotal: 100, CanCancel: true);

        var flow = PassFlow.Build([new JobProgress("Scan", JobState.Idle), analysing]);

        Assert.Equal(PassState.Idle, flow.Steps[0].State);
        Assert.Equal(PassState.NotAvailable, flow.Steps[1].State);
        Assert.Equal(PassState.Running, flow.Steps[5].State);
        Assert.Same(analysing, flow.Steps[5].Progress);
        Assert.Equal("Analyze", flow.Running?.Pass);
        Assert.Equal(6, flow.Running?.Step);
    }

    [Fact]
    public void ARunningReportWinsOverAnIdleOneForTheSamePass()
    {
        var running = new JobProgress("Probe", JobState.Running);

        var flow = PassFlow.Build([new JobProgress("Probe", JobState.Finished), running, new JobProgress("Probe", JobState.Idle)]);

        Assert.Same(running, flow.Steps[4].Progress);
    }

    [Fact]
    public void AReportOfAPassThatIsNotAStepIsLeftOut()
    {
        var flow = PassFlow.Build([new JobProgress("Similarity", JobState.Running)]);

        Assert.All(flow.Steps, step => Assert.Equal(PassState.NotAvailable, step.State));
        Assert.Null(flow.Running);
    }

    [Fact]
    public void AFinishedPassIsFinished()
    {
        var flow = PassFlow.Build([new JobProgress("Scan", JobState.Finished, FinishedUtc: DateTimeOffset.UnixEpoch)]);

        Assert.Equal(PassState.Finished, flow.Steps[0].State);
        Assert.Null(flow.Running);
    }
}
