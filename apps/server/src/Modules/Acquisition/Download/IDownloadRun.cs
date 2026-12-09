namespace Fonoteca.Acquisition.Download;

/// <summary>The work that carries downloads out; the host runs it for as long as it runs.</summary>
public interface IDownloadRun
{
    /// <summary>Carries out downloads one at a time until cancelled, resuming any a restart interrupted.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
