# Scan

Keeps the index in step with the files, which other programs edit too. Only new and changed files
(size or time) are read. Wholly new files are saved as the scan goes, and only rows that differ
are written. What a missing, empty or unreadable directory held stays listed.
`IndexBuilder` is the pure rule that turns files into songs, albums, artists and folders.
