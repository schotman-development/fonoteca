# Library

The files are the only truth; the index here can be dropped and rebuilt by a rescan.

The index is the PostgreSQL schema `library`, changed only through migrations:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/Modules/Library --startup-project src/Modules/Library -o Index/Migrations
```

A song's id is a hash of its audio, an album's of its folder and album tag, a folder's of its path,
an artist's of its MusicBrainz id or name.

## The catalogue

`Catalogue/` answers the Library screens as `ILibraryArtists`, `ILibraryAlbums`, `ILibrarySongs`,
`ILibraryFiles`, `ILibraryFind` and `ILibraryStatistics`, every query within a `MusicScope` and set-based:
a page is cut in SQL and its formats come from one `GROUP BY` over that page's songs.
`Catalogue/MusicBrainz/ILibraryMusicBrainz` adds what MusicBrainz states (artist facts, release groups
marked held or wanted, the held edition); it answers `Unavailable` rather than failing, so a page shows the
library's part at once. `ILibraryBiographies` is implemented by the Host from the Insights facts.

- `Songs.Codec`, `BitDepth`, `SamplingRate`, `BitRateKbps` and `Albums.MusicBrainzId`, `HasLabel` are stored
  computed columns over the jsonb (migration `AlbumAndFileFormats`), because EF cannot translate member
  access into jsonb; arrays inside it are read by raw SQL.
- `Quality/`: lossless above 16 bit or 44.1 kHz is hi-res, other lossless CD quality, the rest lossy (an
  unknown codec is lossy, the error worth making). An album's class is its worst file's; its format text is
  `AlbumFormat` (one format as is, lossy merged by codec at the mean bit rate, two or three joined with
  " + ", more than three "Mixed"). The wording is `Sdk/Audio/AudioFormatText`, shared with `OfferedQuality`
  so the library and a shop's offer read alike; the downloads endpoints do not use it yet.
- Status filters: `upgrade` is lossy only (lossless below what exists needs the shop); `duplicate` is more
  than one album with the same name and billing in scope; `unidentified` and the folder rows are folders
  of songs with no album. Songs directly under a root are not listed as folders.
- Health: `noMusicBrainz` is no release id on the album, `incomplete` no track total met, `noCover` neither a cover file nor an embedded picture.
- The artist list reads the in-scope artists once per request and filters, sorts and pages in memory; not
  measured at 100,000 tracks. Genres are fetched for the page only.
- Works come from the Song.Works tags, keyed on MusicBrainz id else lowercase name; a work hit has no id
  because no page opens it yet. Search carries library facts only, as MusicBrainz is about a second a ask.
- Credits are grouped by consecutive songs with identical credit sets (`CreditGroups`), strict equality only.
- Artist facts add gender, birth place, IPIs, rating (only where voted), genres, tags and relationships. A relationship
  line is a wording by MusicBrainz's direction (`Member of` forward, `Members` backward, `Vocals by`, `Founded`,
  `Publisher`; an unworded type is its name capitalised) over artists and labels, each with its partial begin and end
  and its qualifiers (`ArtistRelationships`). Links carry `Ended` and a kind: by MusicBrainz's type, else by the
  address's host (`ArtistLinks`), with Concerts and Images beside the older kinds.
- Release calendar (`ILibraryReleaseCalendar`, `GET /api/library/releases?from=&to=`, default 28 days back and 180
  ahead, at most 366): release groups of the six kinds (Album, EP, Single, Live, Soundtrack, Compilation) with a full
  date in the span, by artists the library holds an album of or the caller follows and holds a song of (the id comes
  from the files). A date stated only to a month or a year is not on a day, so it is left off. It never waits on
  MusicBrainz for more than a few artists: it reads what is kept, asks up to three artists never asked (followed
  first, then those kept longer than a week, asked again), and says how many are still unasked
  (`artistsNotYetAsked`), so reading again fills it. MusicBrainz down answers what is kept. `isHeld` is a held album
  of that folded title by the artist, `isWanted` the caller's want of it, `isFollowing` the artist followed.
- Editions: only the held one (tags, plus MusicBrainz's release where an id is known). The Sdk cannot browse a
  release group, so `OtherEditionsKnown` is false. Not built: a per-file list of the fields a person edited.


## Needs you

`INeedsYouSource` (`Needs/LibraryNeeds`) counts the four kinds the library settles: unidentified folders,
duplicates, incomplete albums and damaged files, each a queue behind `IUnidentifiedFolders`, `IDuplicates`,
`IIncompleteAlbums` and `IDamagedFiles`. A question has a stable id and a place (`QueuePlace`: position, total, previous and
next ids among the open ones, sorted by title then id); an answer returns the next id. A person's
answers live in `library.Decisions` and the decode verdicts in `library.Integrity`: unlike the rest of
the index, dropping those loses something a scan cannot read again. See `Identify`, `Duplicates`, `Incomplete` and
`Quality`.

## Writing and organising

`Writing/` and `Organise/` change the files, with a journal in `library.Journal` (keyed by song id, not rebuilt by
a scan) and undo to here per album. See their READMEs. `Library:TrashPath` names the trash; `ISystemFacts`
(Kernel) says whether file writes are allowed.

## Playlists

Playlist files (m3u8 in `Playlists/` of the first root), smart playlists as rules and the Improve engine:
see `Playlists/README.md`. They need `ISystemFacts` for the file write switch and take a shop's better offers
from `IBetterQualityOffers`, which the host answers.

## Works

`Works/`: `ILibraryWorks` and `ILibraryComposers` read the `Song.Works` and `Song.Composer` tags (works keyed on MusicBrainz id else lower-case name, id `wk-`+hash; a composer is the artist with the composer role, id the artist's). Kind comes from the title (`WorkKind`). Nothing outside the scope is listed or opened. A work's lyricists are the songs' `lyricist` credits; they are searched, listed as writers and shown as a "Lyricist" credit. Both lists read every song's JSON per request (8 to 11 s at 100,000 songs, `ListTimingTests`); stored columns written by the scan would fix it. See DESIGN.md, "Works and composers from tags".
