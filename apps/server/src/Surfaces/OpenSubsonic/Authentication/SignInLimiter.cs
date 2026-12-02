using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace Fonoteca.OpenSubsonic.Authentication;

/// <summary>
/// Slows password guessing: after <see cref="MaximumFailures"/> failures for one key, nothing more
/// is checked for it until the window has passed. The numbers are Navidrome's defaults.
/// </summary>
public sealed class SignInLimiter : IDisposable
{
    public const int MaximumFailures = 5;

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(20);

    private readonly MemoryCache _attempts = new(new MemoryCacheOptions());
    private readonly Lock _creation = new();

    /// <returns>What <paramref name="check"/> found, or null where the key is locked out.</returns>
    public async Task<T?> CheckAsync<T>(string key, Func<Task<T?>> check, CancellationToken cancellationToken)
        where T : class
    {
        var attempts = AttemptsFor(key);

        // Every check holds a permit and a failed one never gives it back, so no more than the
        // maximum can ever be guessed, however many arrive at once.
        await attempts.Permits.WaitAsync(cancellationToken).ConfigureAwait(false);
        var hasFailed = false;
        try
        {
            if (Volatile.Read(ref attempts.Failures) >= MaximumFailures)
            {
                return null;
            }

            var found = await check().ConfigureAwait(false);
            hasFailed = found is null;
            return found;
        }
        finally
        {
            // After the last failure one permit goes round, so that those waiting are told no.
            if (!hasFailed || Interlocked.Increment(ref attempts.Failures) >= MaximumFailures)
            {
                attempts.Permits.Release();
            }
        }
    }

    public void Dispose() => _attempts.Dispose();

    // Hashed, because the caller chooses the username and could make each entry megabytes long.
    // Locked, because the cache would otherwise let two first attempts each have a counter.
    private Attempts AttemptsFor(string key)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        lock (_creation)
        {
            return _attempts.GetOrCreate(hash, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = Window;
                return new Attempts();
            })!;
        }
    }

    // Never disposed: only its wait handle would need it, which is never asked for, and an entry can
    // expire while a request is still using it.
#pragma warning disable CA1001
    private sealed class Attempts
    {
        public readonly SemaphoreSlim Permits = new(MaximumFailures);
        public int Failures;
    }
#pragma warning restore CA1001
}
