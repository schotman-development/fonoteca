using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fonoteca.Library.Transcoding;
using Fonoteca.OpenSubsonic.Protocol;

namespace Fonoteca.OpenSubsonic.Transcoding;

/// <summary>
/// The body of <c>getTranscodeDecision</c>. A value the spec does not name is refused; a field left
/// out is taken to say nothing, so a limit without a name, comparison or value is none.
/// </summary>
internal static class ClientInfo
{
    private const string OnlyCodecProfileType = "AudioCodec";

    private static readonly JsonSerializerOptions Options =
        new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.Strict };

    private static readonly string[] Protocols = ["http", "hls"];

    private static readonly Dictionary<string, AudioProperty> Properties = new(StringComparer.Ordinal)
    {
        ["audioChannels"] = AudioProperty.Channels,
        ["audioBitrate"] = AudioProperty.BitRate,
        ["audioProfile"] = AudioProperty.Profile,
        ["audioSamplerate"] = AudioProperty.SampleRate,
        ["audioBitdepth"] = AudioProperty.BitDepth,
    };

    private static readonly Dictionary<string, LimitComparison> Comparisons = new(StringComparer.Ordinal)
    {
        ["Equals"] = LimitComparison.EqualTo,
        ["NotEquals"] = LimitComparison.NotEqualTo,
        ["LessThanEqual"] = LimitComparison.AtMost,
        ["GreaterThanEqual"] = LimitComparison.AtLeast,
    };

    public static ClientCapabilities Read(string json)
    {
        Body? body;
        try
        {
            body = JsonSerializer.Deserialize<Body>(json, Options);
        }
        catch (JsonException)
        {
            throw Refused("the body is not a ClientInfo in JSON");
        }

        if (body is null)
        {
            throw Refused("the body is not a ClientInfo in JSON");
        }

        return new ClientCapabilities
        {
            MaximumBitRate = NotNegative(body.MaxAudioBitrate, "maxAudioBitrate"),
            MaximumTranscodedBitRate = NotNegative(body.MaxTranscodingAudioBitrate, "maxTranscodingAudioBitrate"),
            DirectPlay = Whole(body.DirectPlayProfiles).Select(profile => new DirectPlayProfile(
                Whole(profile.Containers),
                Whole(profile.AudioCodecs),
                Whole(profile.Protocols).Select(Protocol).ToList(),
                Channels(profile.MaxAudioChannels))).ToList(),
            Transcodes = Whole(body.TranscodingProfiles).Select(profile => new TranscodeProfile(
                profile.Container ?? string.Empty,
                profile.AudioCodec ?? string.Empty,
                Protocol(profile.Protocol ?? string.Empty),
                Channels(profile.MaxAudioChannels))).ToList(),
            Codecs = Whole(body.CodecProfiles).Select(ReadCodec).ToList(),
        };
    }

    private static CodecLimitations ReadCodec(CodecBody codec)
    {
        if (codec.Type is { Length: > 0 } type && type != OnlyCodecProfileType)
        {
            throw Refused("unknown codec profile type");
        }

        // No codec is called nothing, so a profile without a name limits none.
        return new(codec.Name ?? string.Empty, Whole(codec.Limitations).Select(ReadLimitation).OfType<Limitation>().ToList());
    }

    private static Limitation? ReadLimitation(LimitationBody limit)
    {
        var property = Find(Properties, limit.Name, "unknown limitation name");
        var comparison = Find(Comparisons, limit.Comparison, "unknown comparison");
        var values = Whole(limit.Values);
        if (property is not { } of || comparison is not { } by)
        {
            return null;
        }

        var read = new Limitation(of, by, limit.Required ?? false);
        read = of == AudioProperty.Profile
            ? read with { Names = values }
            : read with { Numbers = values.Select(Number).ToList() };
        return values.Count > 0 ? read : null;
    }

    private static T? Find<T>(Dictionary<string, T> known, string? name, string refusal)
        where T : struct =>
        string.IsNullOrEmpty(name) ? null
        : known.TryGetValue(name, out var value) ? value
        : throw Refused(refusal);

    private static List<T> Whole<T>(IReadOnlyList<T?>? list)
        where T : class =>
        list?.Select(item => item ?? throw Refused("a list holds null")).ToList() ?? [];

    private static string Protocol(string name) =>
        name.Length == 0 || Protocols.Contains(name) ? name : throw Refused("unknown protocol");

    private static long Number(string text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && !text.Contains('\0')
            ? number
            : throw Refused("a limitation value is not a number");

    private static long NotNegative(long? number, string name) =>
        number is < 0 ? throw Refused($"{name} is negative") : number ?? 0;

    private static int Channels(int? number) => (int)NotNegative(number, "maxAudioChannels");

    private static SubsonicException Refused(string why) =>
        new(SubsonicErrorCode.Generic, $"Invalid client info: {why}.");

    private sealed record Body(
        long? MaxAudioBitrate,
        long? MaxTranscodingAudioBitrate,
        IReadOnlyList<DirectPlayBody?>? DirectPlayProfiles,
        IReadOnlyList<TranscodeBody?>? TranscodingProfiles,
        IReadOnlyList<CodecBody?>? CodecProfiles);

    private sealed record DirectPlayBody(
        IReadOnlyList<string?>? Containers,
        IReadOnlyList<string?>? AudioCodecs,
        IReadOnlyList<string?>? Protocols,
        int? MaxAudioChannels);

    private sealed record TranscodeBody(string? Container, string? AudioCodec, string? Protocol, int? MaxAudioChannels);

    private sealed record CodecBody(string? Type, string? Name, IReadOnlyList<LimitationBody?>? Limitations);

    private sealed record LimitationBody(
        string? Name,
        string? Comparison,
        IReadOnlyList<string?>? Values,
        bool? Required);
}
