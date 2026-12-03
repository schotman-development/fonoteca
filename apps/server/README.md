# Fonoteca server

The rebuild of the backend. Design notes: `DESIGN.md` at the repository root.

Surfaces use modules, modules use the kernel, never the other way round.

Built so far: the OpenSubsonic protocol (parameters, sign-in, envelope, errors), the System
methods, the payload types, and Browsing over Library's interfaces. The host has a stand-in account
and an empty stand-in library.

```sh
dotnet build Fonoteca.slnx
tests/Fonoteca.OpenSubsonic.Tests/bin/Debug/net10.0/Fonoteca.OpenSubsonic.Tests
dotnet run --project src/Host    # :5090, prints the stand-in account
```
