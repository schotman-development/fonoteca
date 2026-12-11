# Download

Fetches albums and tracks from providers over contract v1 (`docs/download-providers.md`), into an
inbox outside every music root, checks them, and files them as `Artist/Album/NN Title.ext` in the
configured root, then has the library scan. A download of an album the library holds waits for a
person's answer and files a copy (`Album (2)`) or goes away. One download runs at a time; a
restart resumes one from the provider's download id. The list of downloads is in the `acquisition`
schema and may be dropped; the files are what counts.

Configuration: `Acquisition:InboxPath`, `Acquisition:TargetRootId`, `Acquisition:Providers:<id>:Url`
and `:Token`, `ConnectionStrings:Acquisition`. Tests: `dotnet run --project tests/Fonoteca.Acquisition.Tests`.

A download keeps what a list row shows: cover, format claim, year, bytes done and total (an estimate from
track lengths until the provider has prepared the files), seconds left by this run's speed, what it replaces, and the
library's album once a scan has made one. A person may pause one (at the next track; its inbox files and the
provider's copy stay), pause all, resume, and retry a failed one with the tracks it was asked for (a failure while
filing goes back to filing). Only a cancel clears a download's files. `Acquisition:ReplacedPath` is where replaced
albums go.
