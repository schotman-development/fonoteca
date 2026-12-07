namespace Fonoteca.Library.Scan;

/// <summary>Told when a scan has run to its end, so that work on what it found can begin.</summary>
public interface IScanFinished
{
    Task ScanFinishedAsync(CancellationToken cancellationToken);
}
