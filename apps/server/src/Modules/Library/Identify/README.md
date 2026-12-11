# Identify

What each file is, from its audio and trustworthy sources. Refusing is an answer, and a person has the last word.

## Unidentified folders

`IUnidentifiedFolders` is the first Needs-you queue: a folder is open while some of its songs are held by no
album and no answer of a person stands. The id is the folder's, so the pager (`QueuePlace`: position, total,
previous and next among the open ones) stays by id as others are answered. Reading the queue asks nothing
of MusicBrainz; the count the sidebar polls is one grouped query.

- `FolderFit` (pure): files are laid beside a disc of a release by their track tags where every file has its
  own distinct number, else by order; a file fits where both lengths are known and within 2 s. The disc is
  the best fit, a tie going to the disc the tags name, then the first; a wanted disc is taken as asked.
- `TitleChange` (pure): a title is corrected where the album's differs by any character (apostrophe, case,
  spacing); only canonically equal text is kept.
- `FilingLayout` (pure): `Artist/Album (Year)[/Disc n]`, the same layout as the downloads', duplicated
  because modules do not see each other.
- `ReleaseQuery` (pure): the Lucene search a folder's tags, or a person's words, become.
- `FilingPlans.Build` (pure): what filing changes, as facts a screen words. Nothing is written by asking.
- `FilingTags` (pure): the tags filing asks of each seated file (album, album artist, year, disc, track, title,
  release and recording ids), handed to Writing's one planner through `IFolderFiling`.

Answers go in `library.Decisions` (kind `unidentified`), valid while the folder holds as many such files as
when answered, so a rescan keeps them and a new file asks again. Filing tags the files and moves the folder (a dry run where file writes are off, see Writing), then keeps
`{release, disc, leftOut}`; `POST …/{id}/write` carries the kept answer out again. A place already taken
refuses first and the folder stays a question. Not an album is kept the same way. Skip keeps nothing.
A filing is refused (`FilingRefusedException`) for an unknown release, disc or file, files with no track on the
disc not left out, or MusicBrainz being down; nothing is kept then.

Open: no cover on the release (the Sdk has no cover source); a rip numbered continuously over several discs
(17 to 32) seats nothing on disc 2; the queue reads every open folder's files at each list.
