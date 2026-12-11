namespace Fonoteca.Host;

public sealed class SystemOptions
{
    /// <summary>
    /// Whether the server may change files. Off, a write is a dry run. Nothing writes files yet, so
    /// nothing reads it but the screen that says so.
    /// </summary>
    public bool FileWritesAllowed { get; set; }

    /// <summary>Whether the whole flow runs after every scan that nobody asked the flow for. Off, only a person starts it.</summary>
    public bool RunFlowAfterScan { get; set; } = true;
}
