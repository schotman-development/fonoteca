namespace Fonoteca.Library.Transcoding;

public interface ITranscoder
{
    /// <summary>
    /// The audio as it is turned into the format, readable while that happens. Disposing the
    /// stream stops the work. Fails before returning where nothing can be made of the file, and
    /// while reading where the work breaks off.
    /// </summary>
    /// <exception cref="TranscoderBusyException">As many as are allowed are running.</exception>
    Task<Stream> OpenAsync(TranscodeRequest request, CancellationToken cancellationToken);
}

/// <summary>The whole file, or the part from <see cref="Start"/> for <see cref="Length"/>.</summary>
public sealed record TranscodeRequest(string SourcePath, TranscodeFormat Format, int Kbps)
{
    public TimeSpan? Start { get; init; }
    public TimeSpan? Length { get; init; }

    // Each null leaves the choice to the encoder.
    public int? Channels { get; init; }
    public int? SampleRate { get; init; }
    public int? BitDepth { get; init; }

    /// <summary>Whether a part's timestamps are those it has in the song, not from its own start.</summary>
    public bool KeepsPlaceInSong { get; init; }
}

public sealed class TranscodeException(string message) : Exception(message);

public sealed class TranscoderBusyException() : Exception("Too many transcodes are running.");
