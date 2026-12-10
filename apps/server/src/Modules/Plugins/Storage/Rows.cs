namespace Fonoteca.Plugins.Storage;

/// <summary>One setting. A secret has only <see cref="SealedValue"/>; every other has only <see cref="Value"/>.</summary>
internal sealed class SettingRow
{
    public string PluginId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Value { get; set; }
    public byte[]? SealedValue { get; set; }
}

internal sealed class EnabledRow
{
    public string PluginId { get; set; } = "";
    public bool IsEnabled { get; set; }
}
