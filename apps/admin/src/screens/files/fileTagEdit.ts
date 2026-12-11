import type { FileRecord, FileTagEdits } from '../../api/files.ts'

/** The fields the inspector edits, in the order it lists them, with the server's name for each. */
export const FILE_FIELDS = [
  { key: 'title', label: 'Title', tag: 'Title' },
  { key: 'artist', label: 'Artist', tag: 'Artist' },
  { key: 'album', label: 'Album', tag: 'Album' },
  { key: 'albumArtist', label: 'Album artist', tag: 'AlbumArtist' },
  { key: 'track', label: 'Track', tag: 'Track' },
  { key: 'genres', label: 'Genre', tag: 'Genre' },
] as const

export type FileFieldKey = (typeof FILE_FIELDS)[number]['key']
export type FileDraft = Readonly<Record<FileFieldKey, string>>

const LIST_SEPARATOR = '; '

/** What each field says now, as text: several genres joined with "; ", as the album tag editor does. */
export function shownValues(file: FileRecord): FileDraft {
  return {
    title: file.title,
    artist: file.artist ?? '',
    album: file.album ?? '',
    albumArtist: file.albumArtist ?? '',
    track: file.track === null ? '' : String(file.track),
    genres: file.genres.join(LIST_SEPARATOR),
  }
}

const valuesOf = (key: FileFieldKey, text: string): string[] =>
  (key === 'genres' ? text.split(';') : [text])
    .map((value) => value.trim())
    .filter((value) => value !== '')

/** Only what the person changed; an emptied field is an empty list, which removes it. */
export function changedFields(file: FileRecord, draft: FileDraft): FileTagEdits {
  const shown = shownValues(file)
  const edits: Record<string, string[]> = {}
  for (const field of FILE_FIELDS) {
    const now = valuesOf(field.key, shown[field.key])
    const next = valuesOf(field.key, draft[field.key])
    if (now.join('\n') !== next.join('\n')) edits[field.tag] = next
  }
  return edits
}
