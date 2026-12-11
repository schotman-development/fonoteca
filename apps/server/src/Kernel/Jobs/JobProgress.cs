using System.Text.Json.Serialization;

namespace Fonoteca.Kernel.Jobs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum JobState
{
    Idle,
    Running,
    Finished,
}

/// <summary>
/// How far one pass is. A module reports a pass it implements even when it is idle; a pass nobody
/// reports is not available. What it does not know it leaves null: a scan that cannot say how many
/// files it has to read reports no total, and no time left.
/// </summary>
/// <param name="Pass">One of <see cref="PassFlow.Passes"/>.</param>
/// <param name="CanCancel">Whether <see cref="IJobSource.CancelAsync"/> can stop it now.</param>
public sealed record JobProgress(
    string Pass,
    JobState State,
    DateTimeOffset? StartedUtc = null,
    DateTimeOffset? FinishedUtc = null,
    long? ItemsDone = null,
    long? ItemsTotal = null,
    TimeSpan? EstimatedRemaining = null,
    bool CanCancel = false);
