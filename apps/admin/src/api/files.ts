import { ApiError, request } from './http.ts'

export type FileEntryKind = 'Folder' | 'Audio' | 'Booklet' | 'Cover' | 'Image' | 'Other'

/** The server's `FileEntry`: one thing in a folder. `id` is a folder's or a song's, null for what the catalogue does not hold. */
export type FileEntry = {
  readonly name: string
  readonly kind: FileEntryKind
  readonly id: string | null
  readonly catalogue: string | null
  readonly size: number | null
  readonly modified: string | null
  readonly albumId: string | null
}

export type FolderCrumb = { readonly id: string; readonly name: string }

/** A null `id` is the music roots themselves. `crumbs` are the folders above this one, not this one. */
export type FolderPage = {
  readonly id: string | null
  readonly name: string
  readonly path: string | null
  readonly crumbs: readonly FolderCrumb[]
  readonly isOnDisk: boolean
  readonly entries: readonly FileEntry[]
}

/** The server's `FileRecord`: what the inspector shows of one song file. */
export type FileRecord = {
  readonly id: string
  readonly title: string
  readonly artist: string | null
  readonly album: string | null
  readonly albumId: string | null
  readonly albumArtist: string | null
  readonly disc: number | null
  readonly track: number | null
  readonly genres: readonly string[]
  readonly codec: string | null
  readonly format: string
  readonly bitDepth: number | null
  readonly samplingRate: number | null
  readonly size: number
  /** A .NET TimeSpan, "00:05:37". */
  readonly duration: string | null
  readonly fileName: string
  readonly path: string
  readonly folderId: string | null
  readonly recordingId: string | null
  readonly hasCover: boolean
}

export type ManagedChange = {
  readonly entryId: number
  readonly sentence: string
  readonly path: string | null
}

/** Fields named are set (an empty list removes), fields left out are left alone. */
export type FileTagEdits = Readonly<Record<string, readonly string[]>>

export type FileTagResult = {
  readonly outcome: 'Written' | 'DryRun' | 'NothingToDo' | 0 | 1 | 2
  readonly refused: readonly { readonly songId: string; readonly reason: string }[]
}

const FOLDERS = '/api/library/folders'

const folderPath = (id: string | null) =>
  id === null ? FOLDERS : `${FOLDERS}/${encodeURIComponent(id)}`

export const files = {
  folder: (id: string | null) => request<FolderPage>('GET', folderPath(id)),
  file: (id: string) => request<FileRecord>('GET', `/api/library/files/${encodeURIComponent(id)}`),
  /** `name` is the entry of the folder; none acts on the folder itself. */
  rename: (folderId: string, name: string | null, newName: string) =>
    request<ManagedChange>('POST', `${folderPath(folderId)}/rename`, { name, newName }),
  trash: (folderId: string, name: string | null) =>
    request<ManagedChange>('POST', `${folderPath(folderId)}/trash`, { name }),
  writeTags: (songId: string, edits: FileTagEdits) =>
    request<FileTagResult>('PUT', `/api/library/files/${encodeURIComponent(songId)}/tags`, {
      edits,
    }),
}

/** A raw body, not a form: an album is sent as it is. */
export function upload(
  folderId: string,
  file: File,
  onProgress: (fraction: number) => void,
  signal: AbortSignal,
): Promise<ManagedChange> {
  return new Promise((resolve, reject) => {
    const sending = new XMLHttpRequest()
    sending.open('POST', `${folderPath(folderId)}/files?name=${encodeURIComponent(file.name)}`)
    sending.withCredentials = true
    sending.upload.onprogress = (event) =>
      event.lengthComputable && onProgress(event.loaded / event.total)
    sending.onload = () =>
      sending.status >= 200 && sending.status < 300
        ? resolve(JSON.parse(sending.responseText) as ManagedChange)
        : reject(new ApiError(sending.status, problemTitle(sending)))
    sending.onerror = () => reject(new Error('The server could not be reached'))
    sending.onabort = () => reject(new DOMException('Cancelled', 'AbortError'))
    signal.addEventListener('abort', () => sending.abort(), { once: true })
    sending.send(file)
  })
}

function problemTitle(sending: XMLHttpRequest): string {
  try {
    const problem: unknown = JSON.parse(sending.responseText)
    if (typeof problem === 'object' && problem !== null && 'title' in problem)
      return String(problem.title)
  } catch {
    // Not JSON; the status text is all there is.
  }
  return sending.statusText
}
