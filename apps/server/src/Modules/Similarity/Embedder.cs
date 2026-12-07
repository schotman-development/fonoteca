using System.Diagnostics;
using System.Text.Json;

namespace Fonoteca.Similarity;

/// <summary>Turns the audio of one file into the vector the model hears in it.</summary>
internal interface IEmbedder
{
    /// <summary>Null where the model could hear nothing in the file.</summary>
    /// <exception cref="EmbedderUnavailableException">The model cannot be run at all, for any file.</exception>
    /// <exception cref="UnreadableAudioException">This file cannot be listened to.</exception>
    /// <exception cref="EmbedderCrashedException">The model failed in a way that says nothing about the file.</exception>
    Task<float[]?> EmbedAsync(string path, CancellationToken cancellationToken);
}

internal sealed class EmbedderUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

internal sealed class UnreadableAudioException(string message) : Exception(message);

internal sealed class EmbedderCrashedException(string message) : Exception(message);

/// <summary>
/// Essentia's Discogs-EffNet, run by the Python it is installed for, one process a song. It listens to
/// the 60 seconds in the middle of the song (the whole of a shorter one): that vector is within 0.96
/// cosine of the whole song's at a third of the time. The song's vector is the mean over the patches.
/// </summary>
internal sealed class EssentiaEmbedder(SimilarityOptions options) : IEmbedder
{
    private const int EssentiaMissing = 3;
    private const int ModelMissing = 4;
    private const int AudioUnreadable = 5;
    private const int SampleRate = 16000;
    private const int WindowSeconds = 60;

    internal static readonly string Script = $$"""
        import json, os, sys
        os.environ["TF_CPP_MIN_LOG_LEVEL"] = "3"
        if not os.path.isfile(sys.argv[2]):
            print(f"The model is not at {sys.argv[2]}", file=sys.stderr)
            sys.exit({{ModelMissing}})
        try:
            import essentia
            import essentia.standard as es
        except ImportError as cause:
            print(f"Essentia would not import: {cause}", file=sys.stderr)
            sys.exit({{EssentiaMissing}})
        essentia.log.infoActive = False
        essentia.log.warningActive = False
        try:
            audio = es.MonoLoader(filename=sys.argv[1], sampleRate={{SampleRate}}, resampleQuality=4)()
        except RuntimeError as cause:
            print(f"The audio would not load: {cause}", file=sys.stderr)
            sys.exit({{AudioUnreadable}})
        window = {{WindowSeconds * SampleRate}}
        start = max(0, (len(audio) - window) // 2)
        audio = audio[start:start + window]
        patches = es.TensorflowPredictEffnetDiscogs(graphFilename=sys.argv[2], output="PartitionedCall:1")(audio) if len(audio) > 0 else []
        if len(patches) == 0:
            print("null")
            sys.exit(0)
        print(json.dumps([float(x) for x in patches.mean(axis=0)]))
        """;

    public async Task<float[]?> EmbedAsync(string path, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(options.PythonPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-I", "-c", Script, path, options.ModelPath })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception cause)
        {
            throw new EmbedderUnavailableException($"'{options.PythonPath}' could not be run.", cause);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            throw new UnreadableAudioException($"The model did not finish within {options.Timeout.TotalSeconds:0} seconds.");
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        if (process.ExitCode is EssentiaMissing or ModelMissing)
        {
            throw new EmbedderUnavailableException(LastLine(await errors.ConfigureAwait(false)) ?? "The model cannot be run.");
        }

        if (process.ExitCode is not 0)
        {
            var reason = LastLine(await errors.ConfigureAwait(false)) ?? $"The model exited {process.ExitCode}.";
            throw process.ExitCode == AudioUnreadable ? new UnreadableAudioException(reason) : new EmbedderCrashedException(reason);
        }

        return JsonSerializer.Deserialize<float[]>(await output.ConfigureAwait(false));
    }

    private static string? LastLine(string log) =>
        log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } lines
            ? lines[^1]
            : null;
}
