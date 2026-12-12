using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Fonoteca.Library.Scan;

namespace Fonoteca.Library.Identify.Recognition;

internal sealed record Fingerprint(int DurationSeconds, string Value);

/// <summary>Runs fpcalc over one file. A program that does not start is not the file's fault and throws.</summary>
internal static class Fpcalc
{
    /// <summary>Null where fpcalc could not read the file.</summary>
    public static async Task<Fingerprint?> RunAsync(string fpcalcPath, string path, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(fpcalcPath) { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("-json");
        start.ArgumentList.Add(path);

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ProgramMissingException(fpcalcPath);
        }
        catch (Win32Exception exception)
        {
            throw new ProgramMissingException(fpcalcPath, exception);
        }

        using (process)
        {
            try
            {
                var said = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var complained = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                await complained.ConfigureAwait(false);
                return process.ExitCode == 0 ? Parse(await said.ConfigureAwait(false)) : null;
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }
        }
    }

    public static Fingerprint? Parse(string said)
    {
        try
        {
            using var document = JsonDocument.Parse(said);
            var root = document.RootElement;
            var fingerprint = root.GetProperty("fingerprint").GetString();
            var duration = root.GetProperty("duration").GetDouble();
            return string.IsNullOrEmpty(fingerprint) || duration < 1
                ? null
                : new Fingerprint((int)Math.Round(duration, MidpointRounding.AwayFromZero), fingerprint);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
