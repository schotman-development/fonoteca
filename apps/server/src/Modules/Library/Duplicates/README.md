# Duplicates

The same recording of the same album held in more than one album folder, and a person's choice of the
copy that stays.

- A duplicate is files sharing a MusicBrainz recording id and a folded album tag, lying in two or more
  album folders (a `CD1`/`CD2` subfolder is its album's own folder; the same path under another root is
  another folder). A song on its album and again on a best-of is two records. A file with no recording
  id is never a duplicate: nothing says what it is. Two copies in one folder are not asked about.
- The question's id is a hash of the recording and the album key, so it is the same however the
  copies come and go. The queue is sorted by title, then id.
- An answer (`keep`) is kept in `library.Decisions` with the copies it was given about. It stands only
  while the copies are the same files: a copy arriving or leaving asks again. A scan never touches it.
- Nothing is removed. The copies that do not stay are for the file manager.
- Questions are the whole library's, not an account's folders'.
