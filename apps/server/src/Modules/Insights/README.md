# Insights

What other services say of the music: biographies and album notes (Wikipedia, found through the
Wikidata link MusicBrainz holds, else MusicBrainz's own note) and similar artists (ListenBrainz).
Answers are asked by MusicBrainz id, kept in the `insights` schema, and believed for a week. What was
never asked is fetched by the first request that wants it; what is old is given as it stands and
asked again in the background. A service that cannot answer leaves nothing behind. Nothing runs on a
timer.

MusicBrainz as a source (`IMusicBrainz`, `Fonoteca.Sdk.MusicBrainz`): an artist (facts, aliases, URL links,
artist relations, every release group with its type and partial first-release date, paged to 20 pages of
100), a release (media, tracks, lengths, credit, date, barcode), a work (writers, recordings) and a release
search. Asked through the same one-a-second gate and User-Agent as everything else, answers kept whole as JSON
in `insights.musicbrainz_answers`. The ask is stamped whatever MusicBrainz says; "no such thing" is asked again
after `NothingFoundRetryAfter` (a week), an answer that found something never; a failure throws
`MusicBrainzUnavailableException` and stores nothing. Searches are not kept. An artist also carries gender, birth area, IPIs, rating, tags, genres, the qualifiers of each
artist relation, its label relations and an ended flag on each link. `FindKeptArtistAsync` reads what is kept without
asking; `AskArtistAgainAsync` asks again whatever is kept (an artist's release groups grow) and, where MusicBrainz
cannot answer, returns what is kept. Answers kept before these fields existed read them as absent until asked again. Other modules reach it through
the Host's adapters; no endpoint exposes it.

