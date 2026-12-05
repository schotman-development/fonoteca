# Fonoteca server

The rebuild of the backend. Design notes: `DESIGN.md` at the repository root.

Surfaces use modules, modules use the kernel, never the other way round.

Built so far: the OpenSubsonic surface, and a Library module that scans music folders into
PostgreSQL and answers browsing, lists, search and media from it. Accounts, hearts, plays,
playlists and radio stations are host stand-ins, gone when it stops.

```sh
dotnet build Fonoteca.slnx
tests/Fonoteca.OpenSubsonic.Tests/bin/Debug/net10.0/Fonoteca.OpenSubsonic.Tests
tests/Fonoteca.Library.Tests/bin/Debug/net10.0/Fonoteca.Library.Tests   # needs podman

export ConnectionStrings__Library='Host=...;Database=...;Username=...;Password=...'
export Library__Roots__0__Id=1 Library__Roots__0__Name=Music Library__Roots__0__Path=/path/to/music
dotnet run --project src/Host    # :5090, prints the stand-in account
```

Also settable: `Library__ScanInterval` (such as `06:00:00`; unset, only the scan at start and those
asked for), `Library__FfmpegPath` and `Library__FfprobePath`. A root's id is what users are limited
by, so give each its own and keep it.
