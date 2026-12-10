# Sdk

The only assembly a plugin references (`Fonoteca.Sdk`); the server's modules may reference it too.

- `IPlugin`: an id, a name, the settings an administrator can set (`PluginSetting`, secret or not), and
  `Register`, which hands over what the plugin adds through `IPluginRegistration`.
- `Downloads/IDownloadProvider`: contract v1 (`docs/download-providers.md`) as an interface, with its records.
  An HTTP provider and a plugin's are the same to Acquisition.
- `IFactSource`: a service that knows an artist's biography or an album's notes, by MusicBrainz id.

A plugin reads its settings through `IPluginSettings.GetValue` at every call, never once at start, so a
change an administrator makes takes effect without a restart. It runs with the server's full access: install
only plugins that are trusted.
