using System.Text.RegularExpressions;

namespace Fonoteca.Acquisition.Download;

/// <summary>The providers the configuration names, each as a client of its own.</summary>
internal sealed partial class Providers
{
    private readonly SortedDictionary<string, ProviderClient> clients = [];

    public Providers(AcquisitionOptions options, HttpMessageHandler? handler)
    {
        foreach (var (id, provider) in options.Providers)
        {
            if (!IdPattern().IsMatch(id))
            {
                throw new InvalidOperationException($"The provider id '{id}' is lower-case letters, digits and hyphens: it names a route.");
            }

            if (!Uri.TryCreate(provider.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException($"Acquisition:Providers:{id}:Url is not an http or https address.");
            }

            if (string.IsNullOrWhiteSpace(provider.Token))
            {
                throw new InvalidOperationException($"Acquisition:Providers:{id}:Token is not set; a provider refuses calls without one.");
            }

            clients[id] = ProviderClient.For(provider.Url, provider.Token, handler);
        }
    }

    public IReadOnlyCollection<string> Ids => clients.Keys;

    public ProviderClient? Find(string id) => clients.GetValueOrDefault(id);

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();
}
