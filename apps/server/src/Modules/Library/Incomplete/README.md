# Incomplete

Albums holding fewer tracks than the MusicBrainz release their files name (`IncompleteRule`, pure).

- Tracks match by disc and position where every file states both (a file with no disc tag on a
  one-medium release is disc 1); the missing ones are listed. Where a file lacks a number only the counts
  are compared and no track is named: guessing would call a track missing that is on disk.
- An album whose files name no release, or whose release MusicBrainz cannot be asked for now, is not
  listed: nothing says what it should hold.
- Accepting an album as it is is kept in `library.Decisions` as "held/expected" and stands while the
  album is as short as it was.
- Not cached here: each read asks `IMusicBrainz` per album that names a release. Insights keeps answers,
  so only the first read is slow (a second a release); a verdict cache belongs here if the polled count
  stops being cheap.
