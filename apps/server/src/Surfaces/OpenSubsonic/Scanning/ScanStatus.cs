namespace Fonoteca.OpenSubsonic.Scanning;

public sealed record ScanStatus
{
    public required bool Scanning { get; init; }
    public long? Count { get; init; }
}
