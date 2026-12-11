# Kernel

Ids, identity keys, events, job contracts. Kept small. Pure contracts and rules: no storage, no
packages, no reference to any other project. A module reports through a `*Source` interface; the
host adds the sources up behind the interface a surface reads.

- `Jobs`: `JobProgress` (pass, state, started and finished, items done of total, time left, cancel)
  and `IJobSource`. `PassFlow` is the one seven-step flow (Scan, Identify, Enrich, Attribute, Probe,
  Analyze, Write tags) every screen shows; a step no source reports is `NotAvailable`. A source
  leaves unknown what it cannot know. `IPassRunner` starts a pass and completes when it has ended;
  `IFlow` runs the chain or one step in the background and reports `FlowView` (status, whether the
  flow is running, when the last full run finished, the dry-run flag).
- `NeedsYou`: `INeedsYouSource` reports counts by `NeedKind`; the sum always lists every kind, zero
  for a kind nobody reports yet.
- `Events`: `LibraryEvent` is a sentence, counts, an optional follow-up (`Show` or `Undo`, with
  target ids), an optional album or folder scope and the `Source` module that appended it. A module
  appends through `IEventLog` and says how to step its changes back through `IEventUndo`; `IActivity` is
  the log as a screen reads it (pages of whole days, undo, the last event of a source); `IEventSource`
  lists the newest first.
- `Facts`: `ISystemFacts`, the server's settings a screen shows (file writes allowed, which
  providers have their secret).
