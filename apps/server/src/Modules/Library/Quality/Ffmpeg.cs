using System.ComponentModel;
using System.Diagnostics;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Quality;

/// <summary>Runs ffmpeg over one file and hands back what it said, so each pass only reads its own answer.</summary>
internal static class Ffmpeg
{
    /// <summary>
    /// The exit code and what ffmpeg wrote on its error channel, which is where it talks. A program that
    /// does not start is not the file's fault and throws.
    /// </summary>
    public static async Task<(int ExitCode, string Said)> RunAsync(
        string ffmpegPath,
        IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(ffmpegPath) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ProgramMissingException(ffmpegPath);
        }
        catch (Win32Exception exception)
        {
            throw new ProgramMissingException(ffmpegPath, exception);
        }

        using (process)
        {
            try
            {
                var said = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                return (process.ExitCode, await said.ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
    }
}
