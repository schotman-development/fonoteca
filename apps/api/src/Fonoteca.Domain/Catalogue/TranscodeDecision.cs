using System.Globalization;

namespace Fonoteca.Domain.Catalogue;

/// <summary>What a client says it plays, from OpenSubsonic's <c>ClientInfo</c> body.</summary>
/// <remarks>
/// Bitrates are bits per second, as the protocol states them; zero is no limit.
/// The protocol's channel limits and <c>codecProfiles</c> are not read: the
/// transcoder keeps a song's channels, so a limit on them could be promised and
/// not kept.
/// </remarks>
public sealed record ClientProfile
{
    public long MaxAudioBitrate { get; init; }

    public long MaxTranscodingAudioBitrate { get; init; }

    public IReadOnlyList<DirectPlayProfile> DirectPlayProfiles { get; init; } = [];

    public IReadOnlyList<TranscodingProfile> TranscodingProfiles { get; init; } = [];
}

/// <summary>A container and codec combination the client plays as it is; an empty list is any.</summary>
public sealed record DirectPlayProfile
{
    public IReadOnlyList<string> Containers { get; init; } = [];

    public IReadOnlyList<string> AudioCodecs { get; init; } = [];

    public IReadOnlyList<string> Protocols { get; init; } = [];
}

/// <summary>A container and codec the client plays when the server makes it.</summary>
public sealed record TranscodingProfile
{
    public string? Container { get; init; }

    public string? AudioCodec { get; init; }

    public string? Protocol { get; init; }
}

/// <summary>
/// What the server answers to <c>getTranscodeDecision</c>: the file as it is, a
/// transcode, or neither.
/// </summary>
/// <remarks>
/// <b>The file as it is wins</b>, with no transcode offered beside it: a
/// client that can play it loses nothing, and one that asks to seek gets
/// <c>getTranscodeStream</c> by naming it. <b>The transcode is
/// <see cref="Transcode.For"/>'s</b>, asked as a seek so the file is never
/// "already within" it. A file nothing probed has only its extension to say
/// what it is, and no bitrate, so a limit on bitrate cannot be shown kept and
/// it is transcoded.
///
/// ponytail: a container is its file extension, compared by name, so a client
/// listing <c>mp4</c> for an <c>.m4a</c> is transcoded where it could play it.
/// Map the extensions when a client is seen to ask.
/// </remarks>
public sealed record TranscodeDecision(
    bool CanDirectPlay,
    IReadOnlyList<string> Reasons,
    string? ErrorReason,
    Transcode? Transcode)
{
    private const string Http = "http";

    public static TranscodeDecision Decide(ClientProfile client, string extension, AudioQuality? source, int accountMaxKilobitsPerSecond)
    {
        ArgumentNullException.ThrowIfNull(client);

        var container = extension.TrimStart('.').ToLowerInvariant();
        var codec = source?.Codec ?? container;
        var limit = Lowest(client.MaxAudioBitrate, accountMaxKilobitsPerSecond * 1000L);

        var playable = client.DirectPlayProfiles
            .Where(profile => Allows(profile.Protocols, Http) && Allows(profile.Containers, container) && Allows(profile.AudioCodecs, codec))
            .ToList();

        if (playable.Count > 0 && (limit == 0 || source?.BitrateBps <= limit)) return new(true, [], null, null);

        IReadOnlyList<string> reasons = playable.Count == 0 ? ["audio codec not supported"] : ["audio bitrate not supported"];

        var cap = Lowest(client.MaxTranscodingAudioBitrate, limit) / 1000;

        foreach (var profile in client.TranscodingProfiles)
        {
            if (Make(profile, cap, source) is { } transcode) return new(false, reasons, null, transcode);
        }

        return new(false, reasons, "No transcoding profile the server can make fits.", null);
    }

    /// <summary>Opaque to a client, which must not build one: the codec and the rate.</summary>
    public static string ParamsOf(Transcode transcode)
    {
        ArgumentNullException.ThrowIfNull(transcode);
        return $"{transcode.Name}-{transcode.KilobitsPerSecond.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The transcode a <see cref="ParamsOf"/> string names, or null for anything else.</summary>
    public static Transcode? FromParams(string? text)
    {
        var parts = text?.Split('-');

        return parts is [var name, var rate]
            && Enum.TryParse<StreamCodec>(name, ignoreCase: true, out var codec)
            && Enum.IsDefined(codec)
            && int.TryParse(rate, NumberStyles.None, CultureInfo.InvariantCulture, out var kilobits)
            && kilobits is >= Transcode.MinimumKilobitsPerSecond and <= Transcode.MaximumKilobitsPerSecond
                ? new Transcode(codec, kilobits)
                : null;
    }

    private static Transcode? Make(TranscodingProfile profile, long capKilobits, AudioQuality? source)
    {
        if (profile.Protocol is { } protocol && !protocol.Equals(Http, StringComparison.OrdinalIgnoreCase)) return null;

        if (capKilobits is > 0 and < Transcode.MinimumKilobitsPerSecond) return null;

        if (Made(profile.AudioCodec) is not (var codec, var containers)
            || !containers.Contains(profile.Container?.ToLowerInvariant() ?? containers[0]))
        {
            return null;
        }

        return Transcode.For(codec.ToString(), (int)Math.Min(capKilobits, int.MaxValue), source, seeking: true);
    }

    /// <summary>The codecs the server makes, and the container names a client may give each.</summary>
    private static (StreamCodec Codec, string[] Containers)? Made(string? audioCodec) => audioCodec?.ToLowerInvariant() switch
    {
        "mp3" => (StreamCodec.Mp3, ["mp3"]),
        "opus" => (StreamCodec.Opus, ["ogg", "opus"]),
        "aac" => (StreamCodec.Aac, ["adts", "aac"]),
        _ => null,
    };

    private static bool Allows(IReadOnlyList<string> listed, string value) =>
        listed.Count == 0 || listed.Contains(value, StringComparer.OrdinalIgnoreCase);

    /// <summary>The lowest of the limits that are set; zero where none is.</summary>
    private static long Lowest(long first, long second) =>
        first <= 0 ? Math.Max(second, 0) : second <= 0 ? first : Math.Min(first, second);
}
