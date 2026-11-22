namespace Fonoteca.Domain.Abstractions;

/// <summary>
/// Listens to a file with a neural network and answers one vector for the song.
/// </summary>
/// <remarks>
/// <see cref="ITempoAndKeyMeasurer"/>'s sibling, run by the same pass, with its
/// own tool and its own way of failing; failures are split by whose fault they
/// are with the probe's own exception. The vector is what the model made, never
/// normalised: <c>SonicSimilarity</c> is the rule that compares them.
/// </remarks>
public interface IEmbeddingMeasurer
{
    /// <returns>Null when the file holds no audio the model could listen to.</returns>
    /// <exception cref="AudioProbeFailedException">
    /// The tool or its model could not run (<c>IsFileFault</c> false), or this file would not decode.
    /// </exception>
    Task<float[]?> MeasureAsync(LibraryPath path, CancellationToken cancellationToken = default);
}
