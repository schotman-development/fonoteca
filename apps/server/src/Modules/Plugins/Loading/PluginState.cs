using System.Collections.Concurrent;
using Fonoteca.Sdk;

namespace Fonoteca.Plugins.Loading;

/// <summary>
/// What a plugin is told now: whether it is enabled and its settings. The plugin holds this and reads it
/// at every call, so a change takes effect without a restart.
/// </summary>
internal sealed class PluginState : IPluginSettings
{
    private readonly ConcurrentDictionary<string, string> values = new(StringComparer.Ordinal);

    public volatile bool IsEnabled;

    public string? GetValue(string name) => values.GetValueOrDefault(name);

    public void Set(string name, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            values.TryRemove(name, out _);
        }
        else
        {
            values[name] = value;
        }
    }

    public bool IsSet(string name) => values.ContainsKey(name);
}
