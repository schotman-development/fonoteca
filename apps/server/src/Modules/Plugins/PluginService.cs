using Fonoteca.Plugins.Loading;
using Fonoteca.Plugins.Storage;
using Microsoft.EntityFrameworkCore;

namespace Fonoteca.Plugins;

internal sealed class PluginService(
    PluginCatalog catalog,
    IDbContextFactory<PluginsDbContext> database,
    SettingsVault vault) : IPlugins, IPluginRuntime
{
    private const int MaximumValueLength = 4096;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var enabled = await context.Enabled.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var settings = await context.Settings.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var loaded in catalog.Plugins.Where(plugin => plugin.Plugin is not null))
        {
            var id = loaded.Plugin!.Id;
            loaded.State.IsEnabled = enabled.Any(row => row.PluginId == id && row.IsEnabled);
            foreach (var row in settings.Where(row => row.PluginId == id && loaded.Plugin.Settings.Any(setting => setting.Name == row.Name)))
            {
                loaded.State.Set(row.Name, OpenOrNull(loaded, row));
            }
        }
    }

    /// <summary>
    /// A secret that will not open under this key is left unset and said on the plugin, with the row kept:
    /// the right key may be put back, and a host that will not start would hide that from the person who can.
    /// </summary>
    private string? OpenOrNull(LoadedPlugin loaded, SettingRow row)
    {
        if (row.SealedValue is not { } sealedValue)
        {
            return row.Value;
        }

        try
        {
            return vault.CanSeal ? vault.Open(loaded.Plugin!.Id, row.Name, sealedValue) : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            loaded.KeyProblem = $"The secret '{row.Name}' cannot be opened with the plugin secret key now set";
            return null;
        }
    }

    public Task<IReadOnlyList<PluginView>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PluginView>>([.. catalog.Plugins.Select(View)]);

    public async Task<bool> SetEnabledAsync(string pluginId, bool isEnabled, CancellationToken cancellationToken)
    {
        if (Find(pluginId) is not { } loaded)
        {
            return false;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await context.Enabled.FindAsync([pluginId], cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            context.Enabled.Add(new EnabledRow { PluginId = pluginId, IsEnabled = isEnabled });
        }
        else
        {
            row.IsEnabled = isEnabled;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        loaded.State.IsEnabled = isEnabled;
        return true;
    }

    public async Task<SettingsOutcome> SetSettingsAsync(
        string pluginId,
        IReadOnlyDictionary<string, string?> values,
        CancellationToken cancellationToken)
    {
        if (Find(pluginId) is not { } loaded)
        {
            return SettingsOutcome.NoSuchPlugin;
        }

        if (Refusal(loaded, values) is { } refusal)
        {
            return refusal;
        }

        using var context = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var names = values.Keys.ToArray();
        context.Settings.RemoveRange(await context.Settings.Where(row => row.PluginId == pluginId && names.Contains(row.Name)).ToListAsync(cancellationToken).ConfigureAwait(false));
        foreach (var (name, value) in values.Where(pair => !string.IsNullOrEmpty(pair.Value)))
        {
            var isSecret = loaded.Plugin!.Settings.First(setting => setting.Name == name).IsSecret;
            context.Settings.Add(new SettingRow
            {
                PluginId = pluginId,
                Name = name,
                Value = isSecret ? null : value,
                SealedValue = isSecret ? vault.Seal(pluginId, name, value!) : null,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var (name, value) in values)
        {
            loaded.State.Set(name, value);
        }

        return SettingsOutcome.Done;
    }

    private SettingsOutcome? Refusal(LoadedPlugin loaded, IReadOnlyDictionary<string, string?> values)
    {
        foreach (var (name, value) in values)
        {
            if (loaded.Plugin!.Settings.FirstOrDefault(setting => setting.Name == name) is not { } setting)
            {
                return SettingsOutcome.UnknownSetting;
            }

            if (setting.IsSecret && !string.IsNullOrEmpty(value) && !vault.CanSeal)
            {
                return SettingsOutcome.NoSecretKey;
            }

            if (value is not null && (value.Length > MaximumValueLength || value.Contains('\0')))
            {
                return SettingsOutcome.InvalidValue;
            }
        }

        return null;
    }

    private LoadedPlugin? Find(string pluginId) => catalog.Plugins.FirstOrDefault(plugin => plugin.Plugin?.Id == pluginId);

    private static PluginView View(LoadedPlugin loaded) =>
        loaded.Plugin is not { } plugin
            ? new PluginView(loaded.Folder, null, null, loaded.Error, false, [])
            : new PluginView(
                loaded.Folder,
                plugin.Id,
                plugin.Name,
                loaded.KeyProblem,
                loaded.State.IsEnabled,
                [.. plugin.Settings.Select(setting => new SettingView(
                    setting.Name,
                    setting.Label,
                    setting.IsSecret,
                    loaded.State.IsSet(setting.Name),
                    setting.IsSecret ? null : loaded.State.GetValue(setting.Name)))]);
}
