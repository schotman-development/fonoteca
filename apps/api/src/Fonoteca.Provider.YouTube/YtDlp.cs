using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Fonoteca.Provider.YouTube;

internal sealed record YtDlpResult(int ExitCode, string Output, string Error);

/// <summary>The yt-dlp subprocess: arguments in, its two streams out. Never a shell.</summary>
internal sealed class YtDlp(YouTubeSettings settings)
{
    /// <summary>The most of either stream that is kept; a listing is a few hundred kilobytes.</summary>
    private const int KeptCharacters = 8 * 1024 * 1024;

    /// <summary>Reads a stream to its end but keeps only its start, so hostile output cannot fill memory. What is cut makes the JSON unparseable, which is "no answer".</summary>
    private static async Task<string> ReadCappedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var kept = new StringBuilder();
        var buffer = new char[8192];

        int read;

        while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (kept.Length < KeptCharacters) kept.Append(buffer, 0, Math.Min(read, KeptCharacters - kept.Length));
        }

        return kept.ToString();
    }

    public async Task<YtDlpResult> RunAsync(IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(settings.YtDlpPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };

        try
        {
            process.Start();
        }
        catch (Win32Exception cause)
        {
            throw new YtDlpUnavailableException($"yt-dlp cannot be run ({settings.YtDlpPath}): {cause.Message}");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        var output = ReadCappedAsync(process.StandardOutput, limit.Token);
        var error = ReadCappedAsync(process.StandardError, limit.Token);

        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);

            // 126 and 127 are the shell's "cannot run" and "not found", from a wrapper around yt-dlp.
            if (process.ExitCode is 126 or 127) throw new YtDlpUnavailableException($"yt-dlp cannot be run ({settings.YtDlpPath}): exit {process.ExitCode}.");

            return new YtDlpResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);

            if (cancellationToken.IsCancellationRequested) throw;

            throw new YtDlpUnavailableException($"yt-dlp did not finish in {timeout.TotalSeconds:0} seconds.");
        }
    }
}

/// <summary>yt-dlp is missing, hung or refused to run: nothing about the music, so a retry may work.</summary>
internal sealed class YtDlpUnavailableException(string message) : Exception(message);
