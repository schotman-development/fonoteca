using System.Text.Json;
using Fonoteca.Domain.Abstractions;

namespace Fonoteca.Ingest;

/// <summary>
/// <see cref="IEmbeddingMeasurer"/> over Essentia's Discogs-EffNet model,
/// through the Python interpreter it is installed for.
/// </summary>
/// <remarks>
/// Shaped like <see cref="EssentiaTempoAndKeyMeasurer"/>: the program is
/// <see cref="Script"/>, handed over with <c>-c</c>, one process per file. The
/// model is a file the installer puts down, never shipped or fetched here.
/// <b>It listens to a window, not the song</b>: <see cref="WindowSeconds"/> from
/// the middle (the whole song when shorter), whose mean vector measured within
/// 0.96 cosine of the whole song's at a third of the time (ADR 0022). The
/// song's vector is the mean over the model's patches.
///
/// Exit 3 is Essentia (or TensorFlow) not importing and exit 4 the model file
/// missing — the tool's fault, which ends the pass. Any other failure is the file's.
/// </remarks>
public sealed class EssentiaEmbeddingMeasurer(
    FileSystemAudioFileStore files,
    string pythonPath,
    string modelPath,
    TimeSpan? timeout = null) : IEmbeddingMeasurer
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Seconds of audio the model listens to.</summary>
    public const int WindowSeconds = 60;

    private const int EssentiaMissing = 3;
    private const int ModelMissing = 4;
    private const int SampleRate = 16000;

    internal static readonly string Script = $$"""
        import json, os, sys
        os.environ["TF_CPP_MIN_LOG_LEVEL"] = "3"
        if not os.path.isfile(sys.argv[2]):
            print(f"The embedding model is not at {sys.argv[2]}", file=sys.stderr)
            sys.exit({{ModelMissing}})
        try:
            import essentia
            import essentia.standard as es
        except ImportError as cause:
            print(f"Essentia would not import: {cause}", file=sys.stderr)
            sys.exit({{EssentiaMissing}})
        essentia.log.infoActive = False
        essentia.log.warningActive = False
        audio = es.MonoLoader(filename=sys.argv[1], sampleRate={{SampleRate}}, resampleQuality=4)()
        window = {{WindowSeconds * SampleRate}}
        start = max(0, (len(audio) - window) // 2)
        audio = audio[start:start + window]
        patches = es.TensorflowPredictEffnetDiscogs(graphFilename=sys.argv[2], output="PartitionedCall:1")(audio) if len(audio) > 0 else []
        if len(patches) == 0:
            print("null")
            sys.exit(0)
        print(json.dumps([float(x) for x in patches.mean(axis=0)]))
        """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly FileSystemAudioFileStore _files = files ?? throw new ArgumentNullException(nameof(files));

    private readonly string _pythonPath = string.IsNullOrWhiteSpace(pythonPath)
        ? throw new ArgumentException("A Python path is required.", nameof(pythonPath))
        : pythonPath;

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;

    public async Task<float[]?> MeasureAsync(LibraryPath path, CancellationToken cancellationToken = default)
    {
        var absolute = _files.AbsolutePathFor(path);

        ProcessResult result;

        try
        {
            result = await ProcessRunner
                .RunAsync(_pythonPath, ["-I", "-c", Script, absolute, modelPath], _timeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ProcessStartFailedException cause)
        {
            throw new AudioProbeFailedException(
                path, $"'{_pythonPath}' could not be run. Check Fonoteca:EssentiaPythonPath.", isFileFault: false, cause);
        }

        if (result.TimedOut)
        {
            throw new AudioProbeFailedException(
                path, $"The embedding model did not finish within {_timeout.TotalSeconds:0} seconds.", isFileFault: true);
        }

        if (!result.Succeeded)
        {
            throw new AudioProbeFailedException(
                path,
                LastLine(result.StandardError) ?? $"The embedding model exited {result.ExitCode}.",
                isFileFault: result.ExitCode is not (EssentiaMissing or ModelMissing));
        }

        return Parse(result.StandardOutput);
    }

    /// <summary>The script's one line of JSON; null for a file the model could not listen to.</summary>
    public static float[]? Parse(string output) => JsonSerializer.Deserialize<float[]>(output, Json);

    private static string? LastLine(string? log) =>
        log?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } lines
            ? lines[^1]
            : null;
}
