namespace Fonoteca.Kernel.Facts;

/// <param name="ProviderId">A download provider or plugin.</param>
/// <param name="IsSet">False while any secret the provider needs is missing; the secret itself is never given.</param>
public sealed record ProviderSecret(string ProviderId, bool IsSet);

/// <param name="FileWritesAllowed">Whether the server may change files. Off, a write is a dry run.</param>
public sealed record SystemFacts(bool FileWritesAllowed, IReadOnlyList<ProviderSecret> ProviderSecrets);

/// <summary>Settings of the running server a screen shows; the host reads them from its configuration.</summary>
public interface ISystemFacts
{
    Task<SystemFacts> GetAsync(CancellationToken cancellationToken);
}
