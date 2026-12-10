using System.Text.RegularExpressions;
using Fonoteca.Plugins.Loading;
using Fonoteca.Sdk;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Plugins;

/// <summary>A provider a plugin added, under the plugin's id.</summary>
public sealed record PluginDownloadProvider(string PluginId, IDownloadProvider Provider);

public sealed record PluginFactSource(string PluginId, IFactSource Source);

/// <summary>
/// The plugins found under <see cref="PluginsOptions.Path"/>, loaded once. A folder that cannot be
/// loaded is kept with its error and stops nothing else.
/// </summary>
public sealed partial class PluginCatalog
{
    private const int MaximumIdLength = 50;

    private PluginCatalog(List<LoadedPlugin> plugins)
    {
        Plugins = plugins;
        DownloadProviders = [.. plugins.Where(plugin => plugin.Plugin is not null).SelectMany(plugin =>
            plugin.DownloadProviders.Select(provider => new PluginDownloadProvider(plugin.Plugin!.Id, provider)))];
        FactSources = [.. plugins.Where(plugin => plugin.Plugin is not null).SelectMany(plugin =>
            plugin.FactSources.Select(source => new PluginFactSource(plugin.Plugin!.Id, source)))];
    }

    internal IReadOnlyList<LoadedPlugin> Plugins { get; }

    /// <summary>Asked for nothing while their plugin is disabled.</summary>
    public IReadOnlyList<PluginDownloadProvider> DownloadProviders { get; }

    /// <summary>In the order the plugins are listed: by folder name.</summary>
    public IReadOnlyList<PluginFactSource> FactSources { get; }

    public static PluginCatalog Load(string? path)
    {
        var plugins = new List<LoadedPlugin>();
        if (path is not null && Directory.Exists(path))
        {
            foreach (var folder in Directory.EnumerateDirectories(path).Order(StringComparer.Ordinal))
            {
                plugins.Add(LoadOne(folder, plugins));
            }
        }

        return new PluginCatalog(plugins);
    }

    private static LoadedPlugin LoadOne(string folder, List<LoadedPlugin> loadedBefore)
    {
        var name = Path.GetFileName(folder);
        var main = Path.Combine(folder, name + ".dll");
        if (!File.Exists(main))
        {
            return Failed(name, $"There is no {name}.dll in the folder");
        }

        try
        {
            var assembly = new PluginLoadContext(main).LoadFromAssemblyPath(Path.GetFullPath(main));
            var types = assembly.GetExportedTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IPlugin).IsAssignableFrom(type)).ToList();
            if (types.Count != 1)
            {
                return Failed(name, $"The assembly must hold exactly one public IPlugin, it holds {types.Count}");
            }

            var plugin = (IPlugin)Activator.CreateInstance(types[0])!;
            if (Problem(plugin, loadedBefore) is { } problem)
            {
                return Failed(name, problem);
            }

            var loaded = new LoadedPlugin { Folder = name, Plugin = plugin };
            plugin.Register(new Registration(plugin, loaded));
            return loaded;
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            // A plugin is somebody else's code: whatever it throws is said on its entry, and the rest load.
            return Failed(name, $"{failed.GetType().Name}: {failed.Message}");
        }
    }

    private static string? Problem(IPlugin plugin, List<LoadedPlugin> loadedBefore)
    {
        if (plugin.Id is not { Length: > 0 and <= MaximumIdLength } id || !IdPattern().IsMatch(id))
        {
            return "The plugin's id is lower-case letters, digits and hyphens, at most 50";
        }

        if (loadedBefore.Any(other => other.Plugin?.Id == id))
        {
            return $"Another plugin has the id '{id}'";
        }

        var names = plugin.Settings.Select(setting => setting.Name).ToList();
        return names.Any(setting => !SettingPattern().IsMatch(setting)) || names.Distinct().Count() != names.Count
            ? "Setting names are unique, of letters, digits, dots, hyphens and underscores"
            : null;
    }

    private static LoadedPlugin Failed(string folder, string error) => new() { Folder = folder, Error = error };

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex SettingPattern();

    private sealed class Registration(IPlugin plugin, LoadedPlugin loaded) : IPluginRegistration
    {
        public IPluginSettings Settings => loaded.State;

        public void AddDownloadProvider(IDownloadProvider provider) =>
            loaded.DownloadProviders.Add(new GatedDownloadProvider(plugin.Id, plugin.Name, loaded.State, provider));

        public void AddFactSource(IFactSource source) =>
            loaded.FactSources.Add(new GatedFactSource(plugin.Id, loaded.State, source));
    }
}
