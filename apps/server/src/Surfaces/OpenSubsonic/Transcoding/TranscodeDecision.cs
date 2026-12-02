namespace Fonoteca.OpenSubsonic.Transcoding;

public sealed record TranscodeDecision
{
    public required bool CanDirectPlay { get; init; }
    public required bool CanTranscode { get; init; }
    public IReadOnlyList<string>? TranscodeReason { get; init; }
    public string? ErrorReason { get; init; }
    public string? TranscodeParams { get; init; }
    public StreamDetails? SourceStream { get; init; }
    public StreamDetails? TranscodeStream { get; init; }
}

public sealed record StreamDetails
{
    public required string Protocol { get; init; }
    public required string Container { get; init; }
    public required string Codec { get; init; }
    public int? AudioChannels { get; init; }
    public int? AudioBitrate { get; init; }
    public string? AudioProfile { get; init; }
    public int? AudioSamplerate { get; init; }
    public int? AudioBitdepth { get; init; }
}
