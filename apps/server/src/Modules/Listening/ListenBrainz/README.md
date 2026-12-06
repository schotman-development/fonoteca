# ListenBrainz

Sends plays and fills kept data from ListenBrainz, for the accounts that linked a token.

- A link keeps the token sealed like a password (bound to its account and to this purpose). Plays kept
  before linking are never sent.
- `ListenBrainzRelay` sends plays in the order they were kept, and the song a player has just started as
  playing now. It wakes on a kept play or a started song, and once at start; a failed send waits for the
  next wake. A request ListenBrainz refuses as bad is dropped, so it cannot block the plays after it.
- Import takes listens and loved recordings of songs the library holds, matched by recording id only; a
  recording on several songs counts for the one added first. A listen is not added where the same song was
  played in the same second, and imported plays are never sent back.
- What the library knows of a song comes through `IListenedTracks`, which the host answers.
- Nothing calls link or import yet: they wait for the API for the UI. `Listening:ListenBrainzUrl` says where
  ListenBrainz is.
