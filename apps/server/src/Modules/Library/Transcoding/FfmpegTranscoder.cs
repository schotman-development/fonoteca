using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Fonoteca.Library.Transcoding;

/// <summary>Runs one ffmpeg for each stream, at most <paramref name="maximumAtOnce"/> together.</summary>
public sealed class FfmpegTranscoder(string ffmpegPath, int maximumAtOnce) : ITranscoder, IDisposable
{
    private const int FirstReadBytes = 8192;
    private const int KeptErrorLines = 5;

    private readonly SemaphoreSlim _slots = new(maximumAtOnce);

    public async Task<Stream> OpenAsync(TranscodeRequest request, CancellationToken cancellationToken)
    {
        if (!await _slots.WaitAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
        {
            throw new TranscoderBusyException();
        }

        TranscodeStream? stream = null;
        try
        {
            stream = Start(request);
            await stream.ReadAheadAsync(FirstReadBytes, cancellationToken).ConfigureAwait(false);
            return stream;
        }
        catch
        {
            if (stream is null)
            {
                _slots.Release();
            }
            else
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    public void Dispose() => _slots.Dispose();

    private TranscodeStream Start(TranscodeRequest request)
    {
        var start = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in Arguments(request))
        {
            start.ArgumentList.Add(argument);
        }

        var errors = new StringBuilder();
        var lines = 0;
        var process = new Process { StartInfo = start };

        // Read as it comes: a full pipe would stop ffmpeg.
        process.ErrorDataReceived += (_, line) =>
        {
            if (line.Data is not null && lines++ < KeptErrorLines)
            {
                errors.AppendLine(line.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            process.Dispose();
            throw new TranscodeException($"ffmpeg did not start: {exception.Message}");
        }

        process.BeginErrorReadLine();
        process.StandardInput.Close();
        return new TranscodeStream(process, errors, () => _slots.Release());
    }

    // `file:` keeps a path from being read as a protocol or an option.
    private static List<string> Arguments(TranscodeRequest request)
    {
        List<string> arguments = ["-nostdin", "-v", "error"];
        if (request.Start is { } start)
        {
            arguments.AddRange(["-ss", Seconds(start)]);
        }

        if (request.Length is { } length)
        {
            arguments.AddRange(["-t", Seconds(length)]);
        }

        arguments.AddRange(
        [
            "-i", $"file:{request.SourcePath}",
            "-map", "0:a:0",

            // Surround is mixed down: opus refuses some layouts, and aac goes far past the bitrate.
            "-af", "aformat=channel_layouts=mono|stereo",
            "-c:a", request.Format.Codec,
            .. request.Format.EncoderOptions,
        ]);

        if (!request.Format.IsLossless)
        {
            var kbps = Math.Min(request.Kbps, request.Format.EncoderMaximumKbps);
            arguments.AddRange(["-b:a", string.Create(CultureInfo.InvariantCulture, $"{kbps}k")]);
        }

        if (request.Channels is { } channels)
        {
            arguments.AddRange(["-ac", Number(channels)]);
        }

        if (request.SampleRate is { } rate)
        {
            arguments.AddRange(["-ar", Number(rate)]);
        }

        // FLAC takes 24 bits in the upper part of 32.
        if (request.BitDepth is { } depth)
        {
            arguments.AddRange(["-sample_fmt", depth > 16 ? "s32" : "s16"]);
        }

        // Parts that play one after the other need their place in the song's time.
        if (request is { KeepsPlaceInSong: true, Start: { } offset })
        {
            arguments.AddRange(["-output_ts_offset", Seconds(offset)]);
        }

        arguments.AddRange([.. request.Format.MuxerOptions, "-f", request.Format.Muxer, "pipe:1"]);
        return arguments;
    }

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
}
