namespace Fonoteca.Acquisition.Download;

/// <summary>How a new download wakes the worker that waits for one.</summary>
internal sealed class DownloadWake : IDisposable
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Signal()
    {
        if (signal.CurrentCount == 0)
        {
            try
            {
                signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Another caller released it between the check and here: the worker is woken either way.
            }
        }
    }

    public void Dispose() => signal.Dispose();

    public Task WaitAsync(CancellationToken cancellationToken) => signal.WaitAsync(cancellationToken);
}
