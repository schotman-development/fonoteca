using System.Text.Json.Serialization;

namespace Fonoteca.Kernel.Jobs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PassState
{
    /// <summary>No module implements it yet.</summary>
    NotAvailable,
    Idle,
    Running,
    Finished,
}

/// <param name="Step">From 1.</param>
/// <param name="Progress">Null while the pass is not available.</param>
public sealed record PassStatus(string Pass, int Step, int Steps, PassState State, JobProgress? Progress);

/// <param name="Running">The first step under way, for the places that show only one.</param>
public sealed record FlowStatus(IReadOnlyList<PassStatus> Steps, PassStatus? Running);

/// <summary>The one seven-step flow every screen shows, and what each step is doing.</summary>
public static class PassFlow
{
    public static readonly IReadOnlyList<string> Passes =
        ["Scan", "Identify", "Enrich", "Attribute", "Probe", "Analyze", "Write tags"];

    /// <summary>
    /// A pass reported by several sources shows the one that is running, else the first. A report
    /// of a pass that is not a step of the flow is left out, since no screen has a place for it.
    /// </summary>
    public static FlowStatus Build(IEnumerable<JobProgress> reports)
    {
        var reported = reports.ToLookup(report => report.Pass, StringComparer.Ordinal);
        var steps = Passes
            .Select((pass, index) => Status(pass, index + 1, reported[pass]))
            .ToList();
        return new FlowStatus(steps, steps.FirstOrDefault(step => step.State == PassState.Running));
    }

    private static PassStatus Status(string pass, int step, IEnumerable<JobProgress> reports)
    {
        var all = reports.ToList();
        var chosen = all.FirstOrDefault(report => report.State == JobState.Running) ?? all.FirstOrDefault();
        return new PassStatus(pass, step, Passes.Count, StateOf(chosen), chosen);
    }

    private static PassState StateOf(JobProgress? report) =>
        report?.State switch
        {
            null => PassState.NotAvailable,
            JobState.Idle => PassState.Idle,
            JobState.Running => PassState.Running,
            _ => PassState.Finished,
        };
}
