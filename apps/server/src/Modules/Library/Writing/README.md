# Writing

Writes answers into the files, with a dry run, a journal and undo.

- `TagPlanner` (pure) is the one place that decides what a tag edit changes and whether it may be asked
  (`TagField`: title, artists, album, genre, date, track, disc, sort names, label, comment, the release and
  recording ids). An edit names fields: values set it, none removes it, a field left out is left alone.
  A year and its first of January are one value, since ATL cannot tell them apart. The album screen's edits
  (`PUT /api/library/{files/{id},albums/{id}}/tags`, `POST …/tags/plan`) and the filing of an unidentified
  folder (`Identify/FilingTags`) both end here.
- `AtlTags` writes with ATL on a hidden copy beside the file, reads the copy back, and puts it in the file's
  place only if every field reads as meant, every other field, extra tag, picture count and the length read as
  before. A file that fails is never touched. Writes are serial (`FileWriteLock`, shared with the file manager).
- `Server:FileWritesAllowed` (Kernel `ISystemFacts`) off: the plan is recorded as a dry run in the history and
  no file moves. It gates tag writes and filing; the file manager's acts are one click on a named entry and are
  not gated.
- `Journal` (`library.Journal`) is keyed by song id, never by path: an entry holds the songs it touched, the
  folder it was made in, and what is needed to step it back (each field's value before and after, or the move).
  Written before the first file changes, so a crash over-records. It cannot be read again from the files, so a
  scan never touches it. `ILibraryWriting.GetHistoryAsync` is an album's history (entries touching its songs or
  made in its folder). Each entry is also announced in the event log (`JournalAnnouncer`, source `Library`),
  scoped to its album, with the entry's id as the `Undo` follow-up unless it was a dry run; `LibraryWriting` is the
  `IEventUndo` that steps it back.
- Undo to here steps back the entry and every later one of the album, newest first, and stops at the first it
  cannot step back (writes off for a tag entry, a file gone, a place taken); older entries stay. Tags go back
  even over another tagger's change since. A file is looked for where the entry found it, followed through
  the moves undone in the same press, else where the index holds its song.
- After a change the scan is started: the index follows the files, not the other way round.

Left open: ATL re-renders dates and may drop what it does not understand (the old server needed a second
reader to catch that; only ATL is referenced here, so the read-back is by ATL); a second copy of a song is
never written (the first copy within the scope is the one); the journal's account is `filing` for a filing,
which has no account behind it; no tag editor for fields beyond those listed (credits, ReplayGain, lyrics).
