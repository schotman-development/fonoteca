using Fonoteca.Sdk;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Plugins.Loading;

/// <summary>A folder under the plugins path: a plugin that loaded, or the reason it did not.</summary>
internal sealed class LoadedPlugin
{
    public required string Folder { get; init; }
    public IPlugin? Plugin { get; init; }
    public string? Error { get; init; }

    /// <summary>Set where a stored secret could not be opened with the key there is now.</summary>
    public string? KeyProblem { get; set; }
    public PluginState State { get; } = new();
    public List<IDownloadProvider> DownloadProviders { get; } = [];
    public List<IFactSource> FactSources { get; } = [];
}
