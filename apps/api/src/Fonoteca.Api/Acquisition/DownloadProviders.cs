using System.Collections.Concurrent;
using Fonoteca.Api.Configuration;
using Fonoteca.Domain.Abstractions;
using Fonoteca.Download.Contract;
using Microsoft.Extensions.Options;

namespace Fonoteca.Api.Acquisition;

/// <summary>The download providers configured on this instance.</summary>
/// <remarks>
/// Keyed on the id in <c>Fonoteca:Acquisition:Providers</c>, folded to lower
/// case. Which providers exist is configuration read at startup, so adding one
/// is a setting and a restart, never a code change — the point of ADR 0023.
/// </remarks>
public sealed class DownloadProviders(IHttpClientFactory factory, IOptions<FonotecaOptions> options)
{
    /// <summary>The name of the client for a provider's JSON.</summary>
    public static string ClientName(string id) => $"download-provider:{id}";

    /// <summary>The name of the client for a provider's bytes: no resilience pipeline, no overall timeout.</summary>
    public static string BytesClientName(string id) => $"download-provider-bytes:{id}";

    private readonly ConcurrentDictionary<string, DownloadProviderClient> _clients = new();

    /// <summary>Folds an id the way configuration keys are folded.</summary>
    public static string Normalise(string id) => id.Trim().ToLowerInvariant();

    public IReadOnlyList<string> Ids =>
    [
        .. options.Value.Acquisition.Providers
            .Where(provider => !string.IsNullOrWhiteSpace(provider.Value.Url))
            .Select(provider => Normalise(provider.Key))
            .Distinct()
            .Order(StringComparer.Ordinal),
    ];

    public DownloadProviderClient? Find(string id)
    {
        var folded = Normalise(id);

        if (!Ids.Contains(folded)) return null;

        return _clients.GetOrAdd(folded, key => new DownloadProviderClient(
            key,
            factory.CreateClient(ClientName(key)),
            factory.CreateClient(BytesClientName(key))));
    }

    /// <exception cref="UnknownProviderException">No such provider is configured.</exception>
    public DownloadProviderClient Require(string id) =>
        Find(id) ?? throw new UnknownProviderException(
            id, $"No download provider '{id}' is configured. Set Fonoteca:Acquisition:Providers:{id}:Url.");

    /// <summary>
    /// Every provider with what it says about itself. One that cannot be
    /// reached is reported with the reason rather than left out, because
    /// "configured and down" and "not configured" are different fixes.
    /// </summary>
    public async Task<IReadOnlyList<ProviderInfo>> InfoAsync(CancellationToken cancellationToken)
    {
        var asked = Ids.Select(async id =>
        {
            var client = Find(id)!;

            try
            {
                return (await client.InfoAsync(cancellationToken).ConfigureAwait(false)) with { Id = id };
            }
            catch (ProviderException cause)
            {
                return new ProviderInfo(id, id, string.Empty, false, true, false, cause.Message);
            }
        });

        return await Task.WhenAll(asked).ConfigureAwait(false);
    }
}

/// <summary>The id names no configured provider: nothing was asked, and the answer is a 404.</summary>
public sealed class UnknownProviderException(string provider, string message) : ProviderException(provider, message);
