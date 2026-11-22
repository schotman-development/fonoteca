using Fonoteca.Domain.Abstractions;
using Fonoteca.Ingest;

namespace Fonoteca.Integration.Tests;

/// <summary>
/// The embedding measurer's reading of its script, and who it blames, against
/// stand-in interpreters (shell scripts that exit as the real script does), so
/// no Essentia, TensorFlow or model is needed.
/// </summary>
public sealed class EssentiaEmbeddingMeasurerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("fonoteca-embedding-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task TheScriptsVectorIsReadBack()
    {
        var vector = await MeasureAsync(Interpreter("echo '[0.5, -0.25, 1]'"));

        Assert.NotNull(vector);
        Assert.Equal([0.5f, -0.25f, 1f], vector);
    }

    [Fact]
    public async Task AFileTheModelCouldNotListenToIsNull()
    {
        Assert.Null(await MeasureAsync(Interpreter("echo null")));
    }

    /// <summary>The model's own failure on one file is the file's fault; the pass goes on to the next.</summary>
    [Fact]
    public async Task AFailureOnOneFileIsTheFilesFault()
    {
        var failure = await Assert.ThrowsAsync<AudioProbeFailedException>(
            () => MeasureAsync(Interpreter("echo 'could not decode' >&2; exit 1")));

        Assert.True(failure.IsFileFault);
        Assert.Contains("could not decode", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Essentia not importing, the model not being there and an interpreter that will not start are the tool's: they end the pass.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AnUnusableToolOrModelIsNotTheFilesFault(int exitCode)
    {
        var failure = await Assert.ThrowsAsync<AudioProbeFailedException>(
            () => MeasureAsync(Interpreter($"exit {exitCode}")));

        Assert.False(failure.IsFileFault);
    }

    [Fact]
    public async Task AnInterpreterThatCannotBeRunIsNotTheFilesFault()
    {
        var failure = await Assert.ThrowsAsync<AudioProbeFailedException>(
            () => MeasureAsync("/nonexistent/python"));

        Assert.False(failure.IsFileFault);
    }

    /// <summary>The system's python3 has no Essentia and no model at this path: the script's own exit 4, before any import.</summary>
    [Fact]
    public async Task AModelThatIsNotThereIsTheToolsFault()
    {
        var store = new FileSystemAudioFileStore(_root);

        var failure = await Assert.ThrowsAsync<AudioProbeFailedException>(
            () => new EssentiaEmbeddingMeasurer(store, "/usr/bin/python3", Path.Combine(_root, "absent.pb"))
                .MeasureAsync(new LibraryPath("a.flac"), Token));

        Assert.False(failure.IsFileFault);
    }

    private string Interpreter(string body)
    {
        var path = Path.Combine(_root, $"python-{Guid.NewGuid():N}");
        File.WriteAllText(path, $"#!/bin/sh\n{body}\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private Task<float[]?> MeasureAsync(string python) =>
        new EssentiaEmbeddingMeasurer(new FileSystemAudioFileStore(_root), python, "model.pb")
            .MeasureAsync(new LibraryPath("a.flac"), Token);
}
