using System.Diagnostics.CodeAnalysis;
using Fonoteca.OpenSubsonic.Media;

namespace Fonoteca.OpenSubsonic.PlayQueues;

[SuppressMessage("Naming", "CA1711", Justification = "The spec's name.")]
public sealed record PlayQueue
{
    public string? Current { get; init; }
    public long? Position { get; init; }
    public required string Username { get; init; }
    public required DateTimeOffset Changed { get; init; }
    public required string ChangedBy { get; init; }
    public IReadOnlyList<Child>? Entry { get; init; }
}

public sealed record PlayQueueByIndex
{
    public int? CurrentIndex { get; init; }
    public long? Position { get; init; }
    public required string Username { get; init; }
    public required DateTimeOffset Changed { get; init; }
    public required string ChangedBy { get; init; }
    public IReadOnlyList<Child>? Entry { get; init; }
}
