# Organise

Naming and placement of files: the file manager's acts and the filing of a folder.

- `IFileManager`: rename, trash and upload, each on one entry of a folder named by folder id and name, or on
  the folder itself (no name). Names a person chooses are refused where a disk or the scan could not keep them
  (`FileNames.Refusal`); an audio file keeps its extension; an upload's name is sanitised (`FileNames.Sanitised`:
  last segment, nothing a Windows share forbids, 200 bytes). Nothing replaces anything: a taken place is
  refused. `DiskMoves.Resolve` refuses a path that leaves the root or passes a linked directory.
- Trash is a move to `Library:TrashPath`, validated at start to be outside every music root (none set: nothing
  can be trashed). Its rows are deleted at once. Rename and upload leave the rows to the scan they start: song
  ids hash the audio and follow a file, folder and album ids hash paths and the scan already carries what is
  kept about an album that moved (`IAlbumMoves`). Playlists hold song ids, so none needs repointing.
- Every act is journalled (see Writing) and can be stepped back; undo of an upload moves the file to the trash.
- Upload is a raw body written to a hidden `.part` file and moved in place whole, with `Content-Length` checked.
- Filing a folder (`IFolderFiling`): tags first (a dry run where writes are off), then the folder moves to
  `Artist/Album (Year)[/Disc n]`; a place already taken refuses before anything is written; a folder with files
  left out stays where it is.

Left open: a folder cannot be trashed across disks (a refusal, `Failed`); the rows of a renamed folder wait for
the scan; entries directly under a root cannot be addressed; no "new folder".
