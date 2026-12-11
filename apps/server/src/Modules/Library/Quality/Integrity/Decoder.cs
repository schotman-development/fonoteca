using System.ComponentModel;
using System.Diagnostics;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Quality.Integrity;

/// <summary>Decodes a file's audio to its end and throws the sound away; only what ffmpeg says of it is kept.</summary>
internal static class Decoder
{
    /// <summary>What is wrong with the file, null where nothing is. A program that does not start is not the file's fault and throws.</summary>
    public static async Task<string?> FindDamageAsync(string ffmpegPath, string path, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(ffmpegPath) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[]
        {
            "-v", "error", "-nostdin", "-xerror", "-protocol_whitelist", "file", "-i", "file:" + path,
            "-map", "0:a:0", "-f", "null", "-",
        })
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
                var errors = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                return IntegrityRule.Damage(process.ExitCode, await errors.ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
    }
}
