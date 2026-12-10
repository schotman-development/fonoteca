# Plugins

Finds plugins, keeps what an administrator set for them, and gates them.

- A plugin is a folder under `Plugins:Path` holding `<folder>.dll` (and what it needs), loaded once at start
  in an `AssemblyLoadContext` of its own that shares only `Fonoteca.Sdk`. A folder that does not load is listed
  with its error and stops nothing else.
- A plugin starts disabled. While it is, its provider reports that it is disabled and its source says nothing.
  Enabling and settings take effect at once; a plugin's own failure is reported as a provider's or a source's.
- Settings are in the `plugins` schema (`ConnectionStrings:Plugins`). A secret is sealed with AES-GCM under
  `Plugins:SecretKeyFile` or `Plugins:SecretKey` (32 bytes as base64: `openssl rand -base64 32`), bound to its
  plugin and name; the web API never returns one. With no key a secret is refused.
- The host registers what the catalogue found: providers with Acquisition, sources with Insights.

Tests: `dotnet run --project tests/Fonoteca.Plugins.Tests`, which loads `tests/SamplePlugin` from a folder.
