# Activity

The event log: what the server did, in sentences a person reads, with counts and a follow-up. It stores
them in the `activity` schema (`ConnectionStrings:Activity`) and is what modules append to through the
Kernel's `IEventLog`; it reads them back as `IActivity` (a page, undo, the last event of a source) and
`IEventSource`. It references only the Kernel.

- An event is appended by the module that did the thing: `Library` (a tag write, rename, trash or
  upload: the journal's sentence, about the album, undoable unless it was a dry run), `Library.Scan`
  (every scan, "nothing changed" included), `Library.Probe` (a run that checked files), `Acquisition`
  (a download filed or failed) and the Host's flow (`Flow`, `Flow.Stopped`).
- A page is whole days, newest first (`ActivityQuery`): the newest event before the cursor names the next
  day and that day is read whole, so a day is never split across two answers. A day begins where the
  reader's clock says (`UtcOffsetMinutes`), not at UTC midnight. `Next` is the instant to pass as `Before`.
  Filters: one album or one folder.
- Undo goes to the `IEventUndo` whose `Source` appended the event; the Library's steps back the journal
  entry the event names (and every later one of its album, as the album's own undo does). An event is
  marked undone, and loses its follow-up, once its module says `Undone` or `AlreadyUndone`; a `Refused`
  leaves it undoable.
- Nothing a scan does touches the log: it cannot be rebuilt from the files.

```sh
dotnet ef migrations add <Name> --project src/Modules/Activity --output-dir Storage/Migrations
dotnet run --project tests/Fonoteca.Activity.Tests
```

The log looks its `IEventUndo`s up when an undo is asked for, not when it is built: the Library's is built on the log, and asking at construction is a singleton cycle that hangs the host at start.
