namespace Fonoteca.Library.Transcoding;

/// <summary>What a player says it can play. Bitrates are in bits per second, 0 for no limit.</summary>
public sealed record ClientCapabilities
{
    public long MaximumBitRate { get; init; }
    public long MaximumTranscodedBitRate { get; init; }
    public IReadOnlyList<DirectPlayProfile> DirectPlay { get; init; } = [];

    /// <summary>What it can be sent instead of the file, the one it likes best first.</summary>
    public IReadOnlyList<TranscodeProfile> Transcodes { get; init; } = [];

    public IReadOnlyList<CodecLimitations> Codecs { get; init; } = [];
}

/// <summary>An empty list takes anything, and a channel count of 0 is no limit.</summary>
public sealed record DirectPlayProfile(
    IReadOnlyList<string> Containers,
    IReadOnlyList<string> Codecs,
    IReadOnlyList<string> Protocols,
    int MaximumChannels);

/// <summary>An empty name is one not given, and a channel count of 0 is no limit.</summary>
public sealed record TranscodeProfile(string Container, string Codec, string Protocol, int MaximumChannels);

public sealed record CodecLimitations(string Codec, IReadOnlyList<Limitation> Limitations);

public enum AudioProperty
{
    Channels,
    BitRate,
    Profile,
    SampleRate,
    BitDepth,
}

public enum LimitComparison
{
    EqualTo,
    NotEqualTo,
    AtMost,
    AtLeast,
}

/// <summary>
/// <see cref="Names"/> holds the values of a <see cref="AudioProperty.Profile"/> limit,
/// <see cref="Numbers"/> those of any other; the one in use is never empty.
/// </summary>
public sealed record Limitation(AudioProperty Property, LimitComparison Comparison, bool IsRequired)
{
    public IReadOnlyList<long> Numbers { get; init; } = [];
    public IReadOnlyList<string> Names { get; init; } = [];
}

/// <summary>The audio of a file, or of what is made from it. Null is not known.</summary>
public sealed record AudioDetails(string Container, string Codec)
{
    public long? BitRate { get; init; }
    public int? Channels { get; init; }
    public int? SampleRate { get; init; }
    public int? BitDepth { get; init; }
    public string? Profile { get; init; }
}
