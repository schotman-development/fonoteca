namespace Fonoteca.Plugins;

/// <summary>The plugins found, whether each is enabled, and what an administrator set for them.</summary>
public interface IPlugins
{
    /// <summary>Every folder under the plugins path, a plugin that did not load with its error.</summary>
    Task<IReadOnlyList<PluginView>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>False where no loaded plugin has this id. Takes effect at once.</summary>
    Task<bool> SetEnabledAsync(string pluginId, bool isEnabled, CancellationToken cancellationToken);

    /// <param name="values">By setting name; null or empty takes a setting away.</param>
    Task<SettingsOutcome> SetSettingsAsync(
        string pluginId,
        IReadOnlyDictionary<string, string?> values,
        CancellationToken cancellationToken);
}

/// <summary>Reads what is kept, once the tables are there.</summary>
public interface IPluginRuntime
{
    Task StartAsync(CancellationToken cancellationToken);
}

/// <param name="Folder">Its folder name; the only name a plugin that did not load has.</param>
/// <param name="Id">Null where the plugin did not load.</param>
/// <param name="Error">Why it did not load, or for one that did, that a secret could not be opened.</param>
public sealed record PluginView(
    string Folder,
    string? Id,
    string? Name,
    string? Error,
    bool IsEnabled,
    IReadOnlyList<SettingView> Settings);

/// <param name="Value">Null for a secret, which is never given back, and for a setting that is not set.</param>
public sealed record SettingView(string Name, string Label, bool IsSecret, bool IsSet, string? Value);

public enum SettingsOutcome
{
    Done,
    NoSuchPlugin,
    UnknownSetting,

    /// <summary>A secret was given and there is no key to seal it with.</summary>
    NoSecretKey,

    /// <summary>A value is too long or holds a NUL.</summary>
    InvalidValue,
}
