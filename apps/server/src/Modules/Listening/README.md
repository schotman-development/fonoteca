# Listening

Data the files cannot rebuild, so it is kept and backed up: accounts, hearts, ratings, plays,
playlists and play queues, in the PostgreSQL schema `listening`, changed only through migrations:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/Modules/Listening --startup-project src/Modules/Listening -o Storage/Migrations
```

Passwords are stored sealed (AES-GCM, bound to their account), since token sign-in needs them back.
The key is 32 bytes as base64, handed in at start by `Listening:PasswordKeyFile` (a path, for systemd
credentials or a container secret) or `Listening:PasswordKey`, and made with `openssl rand -base64 32`.
Losing it loses every password. What a player is playing now is kept in memory only.
