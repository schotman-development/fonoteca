# Similarity

Songs that sound alike. Each song is listened to once, through Essentia's Discogs-EffNet model run
by Python (the model and the interpreter are the installer's, set in `Similarity`), and its vector is
kept in the `similarity` schema under the song's id, which is a hash of its audio, so a moved file
keeps it. Asking ranks the stored vectors; nothing is cached. Listening starts when a scan has
ended and at start, never on a timer, and works through the songs with no vector yet, saving each as
it goes. With no model set nothing is listened to.

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/Modules/Similarity --startup-project src/Modules/Similarity -o Storage/Migrations
```
