using Fonoteca.Listening.Plays;
using Fonoteca.OpenSubsonic.Protocol;

namespace Fonoteca.OpenSubsonic.Annotation;

/// <summary>The states and numbers of <c>reportPlayback</c>, spelled here as the spec spells them.</summary>
internal static class PlaybackParameters
{
    private const double NormalRate = 1;

    // No song is a day long, and a TimeSpan cannot hold every number a request can.
    private static readonly long LongestPositionMilliseconds = (long)TimeSpan.FromDays(1).TotalMilliseconds;

    public static PlaybackTimeline ReadTimeline(SubsonicParameters parameters) =>
        new(ReadState(parameters), ReadPosition(parameters), ReadRate(parameters));

    public static string NameOf(PlaybackState state) => state switch
    {
        PlaybackState.Starting => "starting",
        PlaybackState.Playing => "playing",
        PlaybackState.Paused => "paused",
        PlaybackState.Stopped => "stopped",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No such playback state."),
    };

    private static PlaybackState ReadState(SubsonicParameters parameters)
    {
        var name = parameters.Require("state");
        foreach (var state in Enum.GetValues<PlaybackState>())
        {
            if (NameOf(state) == name)
            {
                return state;
            }
        }

        throw new SubsonicException(SubsonicErrorCode.Generic, "state must be starting, playing, paused or stopped.");
    }

    private static TimeSpan ReadPosition(SubsonicParameters parameters)
    {
        parameters.Require("positionMs");
        return parameters.FindLongNumber("positionMs") is { } milliseconds and >= 0
            ? TimeSpan.FromMilliseconds(Math.Min(milliseconds, LongestPositionMilliseconds))
            : throw new SubsonicException(SubsonicErrorCode.Generic, "positionMs must be a number from 0.");
    }

    // As with other optional numbers, what is no number is as if it were not given.
    private static double ReadRate(SubsonicParameters parameters)
    {
        var rate = parameters.FindDecimalNumber("playbackRate") ?? NormalRate;
        return double.IsFinite(rate) && rate > 0
            ? rate
            : throw new SubsonicException(SubsonicErrorCode.Generic, "playbackRate must be above 0.");
    }
}
