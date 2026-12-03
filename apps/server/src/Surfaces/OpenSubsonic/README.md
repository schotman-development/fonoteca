# OpenSubsonic

The conformant API and Fonoteca's extensions. Video, podcasts, jukebox, chat, bookmarks and shares are not wanted.

`Protocol/`, `Authentication/` and `SystemInfo/` carry every request. `Browsing/` serves its
category but for artist and album info, similar songs and top songs, `Lists/` the album and song
lists, `Searching/` search2 and search3,
`Playlists/` the playlist methods, `Annotation/` stars, ratings and scrobbles, with the marks
every payload carries, `Retrieval/` songs, covers, avatars, lyrics and HLS, `Users/` user
management, `Scanning/` the library scan and `Radio/` the internet radio stations. The other folders hold the payload types, named as the spec names them except where .NET already has the name (`FolderIndex`,
`MusicDirectory`, `PlainLyrics`, `LyricLine`, `LyricCue`, `LyricAgent`, `PlaylistList`, `UserList`).
Where XML differs from what JSON suggests, `Protocol/XmlEncoding.cs` lists the element.
