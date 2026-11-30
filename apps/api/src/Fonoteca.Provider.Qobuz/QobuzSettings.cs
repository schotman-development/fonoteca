namespace Fonoteca.Provider.Qobuz;

/// <summary>What this provider needs to speak to Qobuz. Secrets arrive as systemd credentials.</summary>
public sealed class QobuzSettings
{
    public string AppId { get; init; } = string.Empty;

    /// <summary>The key downloads are signed with. Without it search and browsing work and downloads are refused.</summary>
    public string AppSecret { get; init; } = string.Empty;

    public string UserAuthToken { get; init; } = string.Empty;

    /// <summary>5 MP3 320, 6 FLAC 16/44.1, 7 FLAC up to 96 kHz, 27 FLAC up to 192 kHz.</summary>
    public int FormatId { get; init; } = 27;

    /// <summary>Least time between two track requests.</summary>
    /// <remarks>
    /// Qobuz's limit is unpublished and this is a paid personal account:
    /// requesting a box set's tracks back to back is the traffic shape that gets
    /// one blocked.
    /// </remarks>
    public int TrackDelayMs { get; init; } = 1_500;

    public int MinRequestIntervalMs { get; init; } = 500;
}
