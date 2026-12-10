namespace Fonoteca.Sdk.Downloads;

// Contract v1 as docs/download-providers.md states it: the vocabulary of every provider.

/// <summary>What a provider says of itself: <c>GET /v1/provider</c>.</summary>
public sealed record ProviderInfo(
    string Id,
    string Name,
    string Version,
    bool DescribesAlbums,
    bool Configured,
    bool CanDownload,
    string? Problem = null);

/// <summary>What a provider claims the audio is: a ceiling, never a measurement.</summary>
public sealed record OfferedQuality(
    bool Lossless,
    int? BitDepth = null,
    double? SampleRateHz = null,
    string? Codec = null,
    int? BitrateKbps = null);

public sealed record OfferedAlbumSummary(
    string Id,
    string Title,
    string? Artist,
    int? Year,
    int? TrackCount,
    string? CoverUrl,
    OfferedQuality Quality);

public sealed record OfferedAlbum(
    string Id,
    string Title,
    string? Artist,
    IReadOnlyList<string> Artists,
    string? ReleaseDate,
    string? ReleaseType,
    string? Label,
    string? Barcode,
    int TrackCount,
    int DiscCount,
    string? CoverUrl,
    OfferedQuality Quality,
    IReadOnlyList<OfferedTrack> Tracks);

public sealed record OfferedTrack(
    string Id,
    int Disc,
    int Position,
    string Title,
    string? Performer,
    string? Performers,
    string? Composer,
    string? Isrc,
    long? DurationMs,
    bool Available);

public sealed record PreparationStatus(
    string State,
    double Progress,
    string? Message,
    IReadOnlyList<PreparedTrack> Tracks);

public sealed record PreparedTrack(string Id, string State, string? Reason, string? Extension, long? SizeBytes);

public static class PreparationStates
{
    public const string Ready = "ready";
    public const string Failed = "failed";
    public const string Preparing = "preparing";
}

public static class PreparedTrackStates
{
    public const string Ready = "ready";
    public const string Skipped = "skipped";
}
