# Plugins

Folders of plugins to install: one folder each, holding `<folder>.dll` that references only `Fonoteca.Sdk`.
Point `Plugins:Path` at this folder. A plugin runs with the server's full access and can crash it, so install
only trusted ones. See `src/Modules/Plugins/README.md` for how they are loaded, enabled and configured.
