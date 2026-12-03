using Fonoteca.Library.Browsing;

namespace Fonoteca.Library.Scan;

/// <summary>The scan that keeps the library in step with the files.</summary>
public interface ILibraryScan
{
    Task<ScanState> GetStateAsync(MusicScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// Returns once a scan is running, whether this call began it or it already was, without waiting
    /// for the end. Cancelling gives up the asking and never stops a scan that began.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="SongCount"/> counts the songs within the scope: those reached so far while scanning,
/// else those the last scan found.
/// </summary>
public sealed record ScanState(bool IsScanning, long SongCount);
