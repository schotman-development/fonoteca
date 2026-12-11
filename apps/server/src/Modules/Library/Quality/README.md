# Quality

Audio quality and integrity.

## Integrity (the Probe pass)

`Integrity/LibraryIntegrity` decodes each file to its end with ffmpeg (`-v error -xerror`, output thrown
away) and keeps the verdict per file in `library.Integrity`, beside the size and modified time it was
decoded at. At `-v error` a healthy file says nothing, so anything on stderr, or a failing exit, is the
file damaged (`IntegrityRule`, pure).

- It starts after every scan (the Host's `ProbeAfterScan`) and never on a timer; it decodes only files
  never checked or changed since. It reports as the flow's "Probe" step and can be cancelled.
- ffmpeg not starting ends the pass and marks nothing, as in the scan. A file not on disk stays pending:
  an unmounted volume is not damage.
- A check of a file that has changed since says nothing; the file is not asked about until checked again.
- Checks of songs the index no longer holds are dropped, but not when the index holds none.
- `IDamagedFiles` is the Needs-you queue. Its one answer, leave the file out, stands while the file
  keeps its size and time. Replacing a file is a download and belongs to Acquisition.
- Left open: a FLAC ending in an ID3v1 tag decodes the tag as a broken last frame, which the old server
  asked again without it; here such a file is marked damaged, and a person can leave it out.

## Held quality

`ILibraryHeldQuality` tells Acquisition (through the Host's `HeldQualityInLibrary`) which albums are below hi-res,
each album's measured format and song count, its files by root and path, and the album filed under a folder.
