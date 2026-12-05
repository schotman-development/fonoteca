using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Fonoteca.Library.Scan;

/// <summary>The scan's two questions to ffmpeg's programs about one file.</summary>
internal static class Ffprobe
{
    private const string HashPrefix = "MD5=";

    /// <summary>The audio's properties and the tags as written, keys without case.</summary>
    public static async Task<AudioStream> DescribeAsync(
        string ffprobePath,
        string path,
        CancellationToken cancellationToken)
    {
        var output = await RunAsync(
            ffprobePath,
            [
                "-v", "error", "-protocol_whitelist", "file", "-select_streams", "a:0", "-show_entries",
                "stream=codec_name,profile,channels,sample_rate,bits_per_raw_sample,bits_per_sample:stream_tags:"
                    + "format=duration,bit_rate:format_tags",
                "-of", "json", "file:" + path,
            ],
            cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        if (!root.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0)
        {
            throw new UnreadableFileException("there is no audio in it");
        }

        var stream = streams[0];
        var format = root.GetProperty("format");
        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var holder in new[] { format, stream })
        {
            if (holder.TryGetProperty("tags", out var held))
            {
                foreach (var tag in held.EnumerateObject())
                {
                    tags[tag.Name] = tag.Value.GetString() ?? "";
                }
            }
        }

        return new AudioStream(
            Read(stream, "codec_name"),
            Read(stream, "profile"),
            Number(format, "duration") is { } seconds and > 0 ? TimeSpan.FromSeconds(seconds) : null,
            Number(format, "bit_rate") is { } bits and > 0 ? (int)Math.Round(bits / 1000) : null,
            Positive(Number(stream, "bits_per_raw_sample") ?? Number(stream, "bits_per_sample")),
            Positive(Number(stream, "sample_rate")),
            Positive(Number(stream, "channels")),
            tags);
    }

    public static async Task<string> HashAudioAsync(
        string ffmpegPath,
        string path,
        CancellationToken cancellationToken)
    {
        var output = await RunAsync(
            ffmpegPath,
            ["-v", "error", "-nostdin", "-protocol_whitelist", "file,pipe", "-i", "file:" + path, "-map", "0:a:0", "-c", "copy", "-f", "md5", "-"],
            cancellationToken).ConfigureAwait(false);
        return output.StartsWith(HashPrefix, StringComparison.Ordinal)
            ? output[HashPrefix.Length..].Trim()
            : throw new UnreadableFileException("its audio could not be hashed");
    }

    /// <summary>
    /// A program that fails is the file's fault. One that does not start is not, and ends the scan.
    /// </summary>
    private static async Task<string> RunAsync(
        string program,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ProgramMissingException(program);
        }
        catch (Win32Exception exception)
        {
            throw new ProgramMissingException(program, exception);
        }

        using (process)
        {
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var errors = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                var written = await output.ConfigureAwait(false);
                return process.ExitCode == 0
                    ? written
                    : throw new UnreadableFileException((await errors.ConfigureAwait(false)).Trim());
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
    }

    private static string? Read(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.ToString() : null;

    private static double? Number(JsonElement element, string name) =>
        double.TryParse(Read(element, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number)
                ? number
                : null;

    private static int? Positive(double? number) => number is > 0 and < int.MaxValue ? (int)number : null;
}

internal sealed record AudioStream(
    string? Codec,
    string? Profile,
    TimeSpan? Duration,
    int? BitRateKbps,
    int? BitDepth,
    int? SamplingRate,
    int? ChannelCount,
    IReadOnlyDictionary<string, string> Tags);

internal sealed class UnreadableFileException(string message) : Exception(message);

/// <summary>Not any file's fault: it would fail every one, so it ends the scan.</summary>
internal sealed class ProgramMissingException(string program, Exception? cause = null)
    : Exception($"{program} did not start.", cause);
