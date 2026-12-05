# Library

The files are the only truth; the index here can be dropped and rebuilt by a rescan.

The index is the PostgreSQL schema `library`, changed only through migrations:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/Modules/Library --startup-project src/Modules/Library -o Index/Migrations
```

A song's id is a hash of its audio, an album's of its folder and album tag, a folder's of its path,
an artist's of its MusicBrainz id or name.
