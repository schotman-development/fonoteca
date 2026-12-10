using System.Text.RegularExpressions;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Acquisition.Download;

/// <summary>A provider a plugin added, under the plugin's id.</summary>
public sealed record NamedDownloadProvider(string Id, IDownloadProvider Provider);

/// <summary>The providers the configuration names, each a client of its own, and the ones plugins added.</summary>
internal sealed partial class Providers
{
    private readonly SortedDictionary<string, IDownloadProvider> providers = [];

    public Providers(AcquisitionOptions options, HttpMessageHandler? handler, IEnumerable<NamedDownloadProvider> fromPlugins)
    {
        foreach (var (id, provider) in options.Providers)
        {
            CheckId(id);
            if (!Uri.TryCreate(provider.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException($"Acquisition:Providers:{id}:Url is not an http or https address.");
            }

            if (string.IsNullOrWhiteSpace(provider.Token))
            {
                throw new InvalidOperationException($"Acquisition:Providers:{id}:Token is not set; a provider refuses calls without one.");
            }

            providers[id] = ProviderClient.For(provider.Url, provider.Token, handler);
        }

        foreach (var (id, provider) in fromPlugins)
        {
            CheckId(id);
            if (!providers.TryAdd(id, provider))
            {
                // Only the one added second is refused: the rest of Acquisition does not stop for a plugin.
                Refused[id] = $"Another provider has the id '{id}'";
            }
        }
    }

    /// <summary>Plugin providers left out, by id, with why.</summary>
    public Dictionary<string, string> Refused { get; } = [];

    public IReadOnlyCollection<string> Ids => providers.Keys;

    public IDownloadProvider? Find(string id) => providers.GetValueOrDefault(id);

    private static void CheckId(string id)
    {
        if (!IdPattern().IsMatch(id))
        {
            throw new InvalidOperationException($"The provider id '{id}' is lower-case letters, digits and hyphens: it names a route.");
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();
}
