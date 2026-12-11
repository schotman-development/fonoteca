# Host

Starts everything: configuration, sign-in, plugin loading.

Each module keeps its tables in a PostgreSQL database of its own named by a connection string, all of which
must be set: `ConnectionStrings:Library`, `Listening`, `Insights`, `Similarity`, `Acquisition`, `Plugins` and `Activity`
(they may name the same database; each module has its own schema). Settings by module: `Library`,
`Listening`, `Insights`, `Similarity`, `Acquisition` (inbox, target root, providers) and `Plugins` (path,
secret key).

Settings the host will not start without, each refused at start with a message naming it: the seven connection
strings above; `Listening:PasswordKey` or `Listening:PasswordKeyFile` (32 bytes as base64, `openssl rand -base64 32`);
`Plugins:SecretKey` or `Plugins:SecretKeyFile` (same form); `Acquisition:InboxPath` (where downloads are fetched to,
outside every music root); and at least one music root, `Library:Roots:0:Id|Name|Path`. Under `dotnet run` the launch
profile's `applicationUrl` (port 5090) beats `ASPNETCORE_URLS`; add `--no-launch-profile` to choose another.

The Activity log's undoers (`IEventUndo`, the Library's among them) are looked up when an undo is asked for, not
when the log is built: the Library's is built on the log, and asking at construction was a cycle that stopped the
host before it listened, with no message.

`System:FileWritesAllowed` (default false) is what `GET /api/system` says about file writes; the Library's
writes read it too (off, a write is a dry run). The host adds up the Kernel's sources (`IJobSource`,
`INeedsYouSource`, `IEventSource`). The scan is a job source and a pass runner (`ScanAsPass`).

`ProbeAfterScan` starts the Library's probe pass after every scan.

`FlowRunner` is the flow (`IFlow`): the seven steps in order, each started when the one before has ended,
over the `IPassRunner`s the modules register (the scan here, the probe in the Library). A step no module
implements is skipped in the chain and refused when asked for by hand (`NotAvailable`). One run at a time,
chain or single step. Where the whole chain ends it records an event of source `Flow`, which is how "the last
full run finished" survives a restart; a failing step records `Flow.Stopped` instead and the chain ends.
`FlowAfterScan` starts the steps after the scan when a scan ends that the flow did not begin
(`System:RunFlowAfterScan`, default true); a flow already running ignores it, which is how the flow's own scan
is not followed by a second flow.

`PlaylistsInFiles` serves OpenSubsonic's `IPlaylists` from the Library's playlist files (a line is a song id,
or `missing:` and the line, which a change keeps); `BetterQualityFromAcquisition` tells the playlist Improve
what Acquisition's wanted list says providers sell better.
