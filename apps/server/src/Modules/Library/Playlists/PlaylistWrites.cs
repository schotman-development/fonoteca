using Fonoteca.Kernel.Facts;

namespace Fonoteca.Library.Playlists;

/// <summary>
/// Who may write a playlist file, and one at a time: the web, OpenSubsonic and the scan all do. Nothing is
/// written while file writes are off or the root looks unmounted.
/// </summary>
internal sealed class PlaylistWrites(PlaylistFiles files, ISystemFacts facts) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1);

    public void Dispose() => _turn.Dispose();

    public async Task<bool> AreAllowedAsync(CancellationToken cancellationToken) =>
        (await facts.GetAsync(cancellationToken).ConfigureAwait(false)).FileWritesAllowed;

    /// <exception cref="PlaylistRefusedException">Writes are off or the root looks unmounted.</exception>
    public async Task RequireAsync(CancellationToken cancellationToken)
    {
        if (!await AreAllowedAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new PlaylistRefusedException(PlaylistRefusal.WritesOff, "File writes are off");
        }

        if (!files.IsMounted())
        {
            throw new PlaylistRefusedException(PlaylistRefusal.NotMounted, "The music folder looks unmounted");
        }
    }

    public async Task<TResult> InTurnAsync<TResult>(Func<Task<TResult>> write, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await write().ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }
}
