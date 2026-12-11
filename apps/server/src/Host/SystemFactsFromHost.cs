using Fonoteca.Acquisition.Download;
using Fonoteca.Kernel.Facts;
using Fonoteca.Plugins;

namespace Fonoteca.Host;

/// <summary>
/// The settings a screen shows. A configured provider has its secret when a token is set; a plugin
/// when every setting it marks secret is set, and one with no secret setting is not listed.
/// </summary>
internal sealed class SystemFactsFromHost(SystemOptions system, AcquisitionOptions acquisition, IPlugins plugins) : ISystemFacts
{
    public async Task<SystemFacts> GetAsync(CancellationToken cancellationToken)
    {
        var configured = acquisition.Providers.Select(provider => new ProviderSecret(provider.Key, provider.Value.Token != ""));
        var fromPlugins = (await plugins.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(plugin => plugin.Id is not null && plugin.Settings.Any(setting => setting.IsSecret))
            .Select(plugin => new ProviderSecret(plugin.Id!, plugin.Settings.Where(setting => setting.IsSecret).All(setting => setting.IsSet)));
        return new SystemFacts(system.FileWritesAllowed, [.. configured.Concat(fromPlugins)]);
    }
}
