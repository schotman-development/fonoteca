using Fonoteca.Library.Retrieval;

namespace Fonoteca.Library.Transcoding;

/// <summary>
/// <see cref="Target"/> is what to make of the file for a player that cannot take it as it is, null
/// where it can or where nothing it takes can be made.
/// </summary>
public sealed record PlaybackDecision(
    AudioDetails Source,
    bool CanDirectPlay,
    IReadOnlyList<string> Reasons,
    TranscodeTarget? Target);

/// <summary>A lossless format has no bitrate to ask the encoder for.</summary>
public sealed record TranscodeTarget(TranscodeFormat Format, AudioDetails Audio);

/// <summary>
/// Whether a player takes a file as it is, and if not what to make of it. A required limit on
/// something not known is not met; limits on bit depth are for lossless audio only.
/// </summary>
public static class TranscodeDecider
{
    private const string Http = "http";

    // The transcoder mixes surround down.
    private const int MostChannels = 2;
    private const int Bits = 1000;

    /// <param name="ceilingKbps">The most the listener may be sent, 0 for any.</param>
    public static PlaybackDecision Decide(SongFile file, ClientCapabilities client, int ceilingKbps)
    {
        var ceiling = (long)ceilingKbps * Bits;
        client = client with
        {
            MaximumBitRate = Tighter(client.MaximumBitRate, ceiling),
            MaximumTranscodedBitRate = Tighter(client.MaximumTranscodedBitRate, ceiling),
        };

        var source = Describe(file);
        var isTooFast = !Fits(source.BitRate, client.MaximumBitRate);
        var reasons = new List<string>();
        foreach (var profile in client.DirectPlay)
        {
            var reason = isTooFast ? Reason(AudioProperty.BitRate) : Refusal(source, profile, client);
            if (reason is null)
            {
                return new(source, CanDirectPlay: true, [], Target: null);
            }

            reasons.Add(reason);
        }

        var target = client.Transcodes.Select(profile => Make(source, profile, client))
            .FirstOrDefault(made => made is not null);
        return new(source, CanDirectPlay: false, reasons, target);
    }

    private static AudioDetails Describe(SongFile file)
    {
        var suffix = file.Suffix.ToLowerInvariant();
        return new AudioDetails(suffix, AudioNames.Codec(file.Codec ?? suffix))
        {
            BitRate = file.BitRateKbps is > 0 and var kbps ? (long)kbps * Bits : null,
            Channels = Known(file.Channels),
            SampleRate = Known(file.SampleRate),
            BitDepth = Known(file.BitDepth),
            Profile = file.Profile,
        };
    }

    private static int? Known(int? value) => value > 0 ? value : null;

    private static string? Refusal(AudioDetails source, DirectPlayProfile profile, ClientCapabilities client)
    {
        if (profile.Protocols.Count > 0 && !profile.Protocols.Contains(Http))
        {
            return "ProtocolNotSupported";
        }

        if (profile.Containers.Count > 0 && !profile.Containers.Any(asked => AudioNames.IsContainer(source.Container, asked)))
        {
            return "ContainerNotSupported";
        }

        if (profile.Codecs.Count > 0 && !profile.Codecs.Any(asked => AudioNames.IsCodec(source, asked)))
        {
            return "AudioCodecNotSupported";
        }

        if (!Fits(source.Channels, profile.MaximumChannels))
        {
            return Reason(AudioProperty.Channels);
        }

        return LimitsOn(source, client)
            .Where(limit => limit.IsRequired && !Holds(source, limit))
            .Select(limit => Reason(limit.Property))
            .FirstOrDefault();
    }

    private static string Reason(AudioProperty property) => $"Audio{property}NotSupported";

    private static bool Fits(long? value, long maximum) => maximum == 0 || value <= maximum;

    private static IEnumerable<Limitation> LimitsOn(AudioDetails audio, ClientCapabilities client) =>
        client.Codecs
            .Where(codec => AudioNames.IsCodec(audio, codec.Codec))
            .SelectMany(codec => codec.Limitations);

    private static bool Holds(AudioDetails audio, Limitation limit)
    {
        if (limit.Property == AudioProperty.Profile)
        {
            if (audio.Profile is not { } name)
            {
                return false;
            }

            var isNamed = limit.Names.Contains(name, StringComparer.OrdinalIgnoreCase);
            return limit.Comparison switch
            {
                LimitComparison.EqualTo => isNamed,
                LimitComparison.NotEqualTo => !isNamed,
                _ => true,
            };
        }

        if (limit.Property == AudioProperty.BitDepth && !AudioNames.IsLossless(audio.Codec))
        {
            return true;
        }

        return Value(audio, limit.Property) is { } value && limit.Comparison switch
        {
            LimitComparison.EqualTo => limit.Numbers.Contains(value),
            LimitComparison.NotEqualTo => !limit.Numbers.Contains(value),
            LimitComparison.AtMost => value <= limit.Numbers[0],
            _ => value >= limit.Numbers[0],
        };
    }

    private static long? Value(AudioDetails audio, AudioProperty property) => property switch
    {
        AudioProperty.Channels => audio.Channels,
        AudioProperty.BitRate => audio.BitRate,
        AudioProperty.SampleRate => audio.SampleRate,
        _ => audio.BitDepth,
    };

    // Null where this profile cannot be served within every limit.
    private static TranscodeTarget? Make(AudioDetails source, TranscodeProfile profile, ClientCapabilities client)
    {
        var format = TranscodeFormat.FindTarget(profile.Codec.Length > 0 ? profile.Codec : profile.Container);
        if (format is null
            || profile.Protocol is not ("" or Http)
            || (profile.Container.Length > 0 && !format.Containers.Contains(profile.Container, StringComparer.OrdinalIgnoreCase))
            || (format.IsLossless && !AudioNames.IsLossless(source.Codec)))
        {
            return null;
        }

        var cap = Tighter(client.MaximumBitRate, client.MaximumTranscodedBitRate);
        // A lossless encoding comes out at about the rate that went in, which nothing can lower.
        if (format.IsLossless && !Fits(source.BitRate, cap))
        {
            return null;
        }

        var channels = Math.Min(source.Channels ?? MostChannels, MostChannels);
        var isDsd = format.IsLossless && AudioNames.IsDsd(source.Codec);
        var audio = new AudioDetails(format.Containers[0], format.Suffix)
        {
            Channels = profile.MaximumChannels > 0 ? Math.Min(channels, profile.MaximumChannels) : channels,
            SampleRate = isDsd ? TranscodeFormat.PcmRateForDsd(source.SampleRate) : format.RateFor(source.SampleRate),
            BitDepth = isDsd ? TranscodeFormat.DsdBitDepth
                : format.IsLossless && source.BitDepth is { } depth ? TranscodeFormat.DepthFor(depth)
                : null,
            BitRate = format.IsLossless ? source.BitRate : BitRateFor(source, format, client, cap),
            Profile = format.Profile,
        };

        var leastBitRate = (long)TranscodeFormat.MinimumKbps * Bits;
        if (!format.IsLossless && audio.BitRate < leastBitRate)
        {
            return null;
        }

        var limits = LimitsOn(audio, client).ToList();
        audio = limits.Aggregate(audio, (made, limit) => Lower(made, limit, format));
        if (!format.IsLossless)
        {
            // Encoders are told whole kilobits, rounded down to stay inside the limit. One made to
            // go under what an encoder can do is held at that, and the check below refuses it
            // where the limit is required.
            audio = audio with { BitRate = Math.Max(audio.BitRate!.Value / Bits * Bits, leastBitRate) };
        }

        // Checked at the end: lowering for one limit can break another.
        if (!limits.All(limit => !limit.IsRequired || Holds(audio, limit)))
        {
            return null;
        }

        // The source's rate stood in for the lossless one above; what comes out is not known.
        return new(format, format.IsLossless ? audio with { BitRate = null } : audio);
    }

    private static long BitRateFor(AudioDetails source, TranscodeFormat format, ClientCapabilities client, long cap)
    {
        var usual = (long)format.DefaultKbps * Bits;
        var wanted = AudioNames.IsLossless(source.Codec)
            ? FirstGiven(client.MaximumTranscodedBitRate, client.MaximumBitRate, usual)
            : source.BitRate ?? usual;
        return Math.Min(Tighter(wanted, cap), (long)format.EncoderMaximumKbps * Bits);
    }

    private static long FirstGiven(long first, long second, long otherwise) =>
        first > 0 ? first : second > 0 ? second : otherwise;

    /// <summary>The smaller of two limits, where 0 is none.</summary>
    private static long Tighter(long limit, long other) =>
        limit == 0 || (other > 0 && other < limit) ? other : limit;

    // Brings a value down to meet a limit, where it can be: nothing is ever raised.
    private static AudioDetails Lower(AudioDetails audio, Limitation limit, TranscodeFormat format)
    {
        if (limit.Property == AudioProperty.Profile
            || (format.IsLossless && limit.Property == AudioProperty.BitRate)
            || Holds(audio, limit)
            || Value(audio, limit.Property) is not { } value)
        {
            return audio;
        }

        long? Accepted(long most) => limit.Property switch
        {
            AudioProperty.SampleRate => format.RateAtOrBelow(most),
            AudioProperty.BitDepth => TranscodeFormat.DepthAtOrBelow(most),
            _ => most > 0 ? most : null,
        };

        var lower = limit.Comparison switch
        {
            LimitComparison.AtMost when limit.Numbers[0] < value => Accepted(limit.Numbers[0]),
            LimitComparison.EqualTo => limit.Numbers
                .Where(number => number < value && Accepted(number) == number)
                .Select(number => (long?)number)
                .Max(),
            _ => null,
        };

        return lower is not { } met
            ? audio
            : limit.Property switch
            {
                AudioProperty.Channels => audio with { Channels = (int)met },
                AudioProperty.BitRate => audio with { BitRate = met },
                AudioProperty.SampleRate => audio with { SampleRate = (int)met },
                _ => audio with { BitDepth = (int)met },
            };
    }
}
