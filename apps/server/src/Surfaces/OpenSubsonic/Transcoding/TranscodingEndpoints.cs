using Fonoteca.Library.Retrieval;
using Fonoteca.Library.Transcoding;
using Fonoteca.Listening.Accounts;
using Fonoteca.OpenSubsonic.Protocol;
using Fonoteca.OpenSubsonic.Retrieval;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fonoteca.OpenSubsonic.Transcoding;

/// <summary>The <c>transcoding</c> extension, over http only, and for songs only.</summary>
public static class TranscodingEndpoints
{
    // Far more than any client's capabilities, and little enough to weigh every profile of.
    private const int MaximumBodyBytes = 64 * 1024;
    private const string SongType = "song";
    private const string PodcastType = "podcast";
    private const string Http = "http";

    public static void MapTranscodingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSubsonicBody("getTranscodeDecision", DecideAsync);
        endpoints.MapSubsonicStatusMedia("getTranscodeStream", StreamAsync);
    }

    private static async Task<SubsonicPayload?> DecideAsync(SubsonicCall call, HttpRequest request)
    {
        call.Demand(AccountRoles.Stream);
        var id = RequireSong(call);
        var client = ClientInfo.Read(
            await SubsonicParameters.ReadBodyAsync(request, MaximumBodyBytes).ConfigureAwait(false));
        var file = await RetrievalEndpoints.FindSongFileAsync(call, id).ConfigureAwait(false);

        var decision = TranscodeDecider.Decide(file, client, call.Account.MaximumBitRateKbps);
        var canPlay = decision.CanDirectPlay || decision.Target is not null;
        return new("transcodeDecision", new TranscodeDecision
        {
            CanDirectPlay = decision.CanDirectPlay,
            CanTranscode = decision.Target is not null,
            TranscodeReason = decision.Reasons.Count > 0 ? decision.Reasons : null,
            ErrorReason = canPlay ? null : "No profile fits this file.",
            TranscodeParams = canPlay
                ? TranscodeParams.Of(decision.Target).Seal(Links(call), id, file)
                : null,
            SourceStream = Describe(decision.Source),
            TranscodeStream = decision.Target is { } target ? Describe(target.Audio) : null,
        });
    }

    private static async Task<IResult> StreamAsync(SubsonicCall call)
    {
        call.Demand(AccountRoles.Stream);
        var id = RequireSong(call);
        var word = call.Parameters.Require("transcodeParams");
        var file = await RetrievalEndpoints.FindSongFileAsync(call, id).ConfigureAwait(false);
        var settled = TranscodeParams.Open(Links(call), id, file, word);
        if (settled is null || IsOverCeiling(settled, file, call.Account.MaximumBitRateKbps))
        {
            return Results.Text(
                "These transcoding parameters no longer hold: ask for a new decision.",
                statusCode: StatusCodes.Status410Gone);
        }

        if (settled.Format is not { } format)
        {
            return RetrievalEndpoints.Original(file);
        }

        var request = new TranscodeRequest(file.FullPath, format, settled.Kbps)
        {
            Start = TranscodeStart.At(call.Parameters.FindNumber("offset"), file.Duration),
            Channels = settled.Channels,
            SampleRate = settled.SampleRate,
            BitDepth = settled.BitDepth,
        };
        try
        {
            var audio = await call.Services.GetRequiredService<ITranscoder>()
                .OpenAsync(request, call.CancellationToken)
                .ConfigureAwait(false);
            return Results.Stream(audio, format.ContentType);
        }
        catch (TranscoderBusyException busy)
        {
            return Results.Text(busy.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // The listener's limit may be lower now than when it was decided.
    private static bool IsOverCeiling(TranscodeParams settled, SongFile file, int ceilingKbps)
    {
        if (ceilingKbps == 0)
        {
            return false;
        }

        // The file as it is, and a lossless encoding of it, go at the file's own rate.
        var isAtFileRate = settled.Format is null || settled.Format.IsLossless;
        return isAtFileRate ? !(file.BitRateKbps <= ceilingKbps) : settled.Kbps > ceilingKbps;
    }

    private static string RequireSong(SubsonicCall call)
    {
        var id = call.Parameters.Require("mediaId");
        return call.Parameters.Require("mediaType") switch
        {
            SongType => id,
            PodcastType => throw SubsonicException.NotFound("Podcast"),
            _ => throw new SubsonicException(SubsonicErrorCode.Generic, "mediaType is song or podcast."),
        };
    }

    private static StreamDetails Describe(AudioDetails audio) => new()
    {
        Protocol = Http,
        Container = audio.Container,
        Codec = audio.Codec,
        AudioChannels = audio.Channels,
        AudioBitrate = audio.BitRate is { } bitRate ? (int)Math.Min(bitRate, int.MaxValue) : null,
        AudioProfile = audio.Profile,
        AudioSamplerate = audio.SampleRate,
        AudioBitdepth = audio.BitDepth,
    };

    private static SignedLinks Links(SubsonicCall call) => call.Services.GetRequiredService<SignedLinks>();
}
