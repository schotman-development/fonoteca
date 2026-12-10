namespace Fonoteca.Sdk;

/// <summary>
/// What a plugin assembly offers the server. The assembly holds one public class with a public
/// constructor taking nothing that implements this, and references no assembly of the server but
/// this one.
/// </summary>
public interface IPlugin
{
    /// <summary>Lower-case letters, digits and hyphens: it names the plugin's settings and, for a provider, its route.</summary>
    string Id { get; }

    string Name { get; }

    /// <summary>What an administrator can set; the server keeps the values and seals the secret ones.</summary>
    IReadOnlyList<PluginSetting> Settings { get; }

    /// <summary>Called once when the plugin is loaded, enabled or not, to hand over what it adds; what it hands over is silent until the plugin is enabled.</summary>
    void Register(IPluginRegistration registration);
}

/// <param name="Name">What <see cref="IPluginSettings.GetValue"/> is asked for.</param>
/// <param name="Label">For a person, in the settings page.</param>
/// <param name="IsSecret">A token or a password: sealed when kept, never shown again.</param>
public sealed record PluginSetting(string Name, string Label, bool IsSecret = false);

/// <summary>The plugin's settings as they are now: a plugin reads them when it needs them, never once at start.</summary>
public interface IPluginSettings
{
    /// <summary>Null where it is not set.</summary>
    string? GetValue(string name);
}

public interface IPluginRegistration
{
    IPluginSettings Settings { get; }

    /// <summary>Offered to Acquisition under the plugin's id.</summary>
    void AddDownloadProvider(Downloads.IDownloadProvider provider);

    /// <summary>Asked by Insights after the sources it has of its own, in the order plugins are listed.</summary>
    void AddFactSource(IFactSource source);
}
