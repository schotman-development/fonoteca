# Similarity

Songs that sound alike. Each song is listened to once, through Essentia's Discogs-EffNet model run
by Python (the model and the interpreter are the installer's, set in `Similarity`), and its vector is
kept in the `similarity` schema under the song's id, which is a hash of its audio, so a moved file
keeps it. Asking ranks the stored vectors; nothing is cached. Listening starts when a scan has
ended and at start, never on a timer, and works through the songs with no vector yet, saving each as
it goes. With no model set nothing is listened to.

It exposes `AddSimilarity` and `MigrateSimilarityAsync` to the host, and two interfaces: `ISonicListening`
(listen to the songs with no vector) and `ISonicVectors` (read the stored vectors of the configured model, keeping the best few of a request). The OpenSubsonic surface reaches it through `Fonoteca.Library.Similarity.ISonicSimilarity`, which
the host answers from these vectors (`SonicSimilarityFromVectors`).

Configuration, section `Similarity`, and the connection string `ConnectionStrings:Similarity`:

| key | meaning |
| --- | --- |
| `PythonPath` | the interpreter of the Python environment Essentia is installed in |
| `ModelPath` | the Discogs-EffNet graph file; its name without the extension tags every vector it made |
| `Timeout` | how long one song may take to be listened to, five minutes by default |

Either path empty means no song is listened to. Only vectors of the configured model are read.

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/Modules/Similarity --startup-project src/Modules/Similarity -o Storage/Migrations
```

Its tests start a real PostgreSQL in podman (`systemctl --user enable --now podman.socket`) and run
from `apps/server`:

```sh
dotnet run --project tests/Fonoteca.Similarity.Tests
```
