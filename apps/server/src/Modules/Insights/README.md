# Insights

What other services say of the music: biographies and album notes (Wikipedia, found through the
Wikidata link MusicBrainz holds, else MusicBrainz's own note) and similar artists (ListenBrainz).
Answers are asked by MusicBrainz id, kept in the `insights` schema, and believed for a week. What was
never asked is fetched by the first request that wants it; what is old is given as it stands and
asked again in the background. A service that cannot answer leaves nothing behind. Nothing runs on a
timer.
