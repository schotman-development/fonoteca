import { request } from './http.ts'

export type AlbumStatus = 'Unidentified' | 'Duplicate' | 'Upgrade'
export type AlbumHealth = 'NoMusicBrainz' | 'Incomplete' | 'NoCover'
export type AlbumSort = 'RecentlyAdded' | 'Name' | 'Artist' | 'Year'

/** The server's `AlbumListEntry`: an album, or a folder of songs no album tag names. */
export type AlbumListEntry = {
  readonly id: string
  readonly isFolder: boolean
  readonly name: string
  readonly artist: string | null
  readonly artistId: string | null
  readonly year: number | null
  readonly songCount: number
  readonly added: string
  readonly hasCover: boolean
  readonly format: string | null
  readonly statuses: readonly AlbumStatus[]
  readonly musicBrainzId: string | null
}

export type Page<T> = { readonly items: readonly T[]; readonly total: number }

export type AlbumQuery = {
  readonly q?: string | undefined
  readonly status?: AlbumStatus | undefined
  readonly health?: AlbumHealth | undefined
  readonly sort?: AlbumSort | undefined
  readonly offset?: number | undefined
  readonly count?: number | undefined
}

/** The server's `AlbumTrack`; `duration` is a .NET TimeSpan, "00:09:27". */
export type AlbumTrack = {
  readonly id: string
  readonly title: string
  readonly disc: number | null
  readonly track: number | null
  readonly artist: string | null
  readonly performer: string | null
  readonly duration: string | null
  readonly format: string
  readonly size: number
  readonly fileName: string
  readonly path: string
  readonly recordingId: string | null
}

export type AlbumView = {
  readonly entry: AlbumListEntry
  readonly duration: string
  readonly tracks: readonly AlbumTrack[]
}

export type MusicBrainzState = 'Known' | 'NoId' | 'NotFound' | 'Unavailable'

export type Edition = {
  readonly releaseId: string | null
  readonly date: string | null
  readonly year: number | null
  readonly labels: readonly string[]
  readonly country: string | null
  readonly barcode: string | null
  readonly status: string | null
  readonly medium: string | null
  readonly trackCount: number | null
  readonly heldCount: number
  readonly isHeld: boolean
}

export type EditionsAnswer = {
  readonly state: MusicBrainzState
  readonly editions: readonly Edition[]
  readonly otherEditionsKnown: boolean
}

export type CreditedSong = {
  readonly id: string
  readonly title: string
  readonly disc: number | null
  readonly track: number | null
}

export type Credit = {
  readonly role: string
  readonly subRole: string | null
  readonly artist: { readonly id: string; readonly name: string }
}

export type CreditGroup = {
  readonly songs: readonly CreditedSong[]
  readonly credits: readonly Credit[]
}

export type PartialDate = {
  readonly year: number
  readonly month: number | null
  readonly day: number | null
}

export type AlbumTags = {
  readonly title: string
  readonly albumArtist: string | null
  readonly sortName: string | null
  readonly types: readonly string[]
  readonly released: PartialDate | null
  readonly originalDate: PartialDate | null
  readonly labels: readonly string[]
  readonly genres: readonly string[]
  readonly musicBrainzReleaseId: string | null
  readonly folder: string | null
}

export type AlbumTagsView = { readonly tags: AlbumTags; readonly files: readonly AlbumTrack[] }

/** The tag fields an edit may name, as the server's `TagField` spells them. */
export type TagField =
  | 'Title'
  | 'Artist'
  | 'Album'
  | 'AlbumArtist'
  | 'Composer'
  | 'Genre'
  | 'Date'
  | 'Track'
  | 'Disc'
  | 'TitleSort'
  | 'ArtistSort'
  | 'AlbumSort'
  | 'AlbumArtistSort'
  | 'Label'
  | 'Comment'
  | 'ReleaseId'
  | 'RecordingId'

export type TagValues = Partial<Record<TagField, readonly string[]>>

/** Fields named are set (none removes), fields left out are left alone; `files` are by song id. */
export type AlbumTagsEdit = {
  readonly album: TagValues
  readonly files: Readonly<Record<string, TagValues>>
}

export type FieldChange = {
  readonly field: TagField
  readonly from: readonly string[]
  readonly to: readonly string[]
}
export type FilePlan = {
  readonly songId: string
  readonly path: string
  readonly changes: readonly FieldChange[]
}
export type TagPlan = {
  readonly files: readonly FilePlan[]
  readonly unreadable: readonly string[]
}

/** The server's enum has no name converter, so it may arrive as its number: 0, 1, 2 in this order. */
export type WriteOutcome = 'Written' | 'DryRun' | 'NothingToDo' | 0 | 1 | 2

export type TagWriteResult = {
  readonly outcome: WriteOutcome
  readonly plan: TagPlan
  readonly refused: readonly { readonly songId: string; readonly reason: string }[]
  readonly entryId: number | null
}

export type JournalKind = 'TagsWritten' | 'Renamed' | 'Trashed' | 'Uploaded'

export type HistoryEntry = {
  readonly id: number
  readonly atUtc: string
  readonly kind: JournalKind
  readonly sentence: string
  readonly by: string
  readonly isDryRun: boolean
  readonly isUndone: boolean
}

export type UndoResult = {
  readonly undone: readonly number[]
  readonly stopped: { readonly entryId: number; readonly reason: string } | null
}

export type SystemFacts = { readonly fileWritesAllowed: boolean }

const ALBUMS = '/api/library/albums'

function queryString(query: AlbumQuery): string {
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== '') params.set(key, String(value))
  }
  const text = params.toString()
  return text === '' ? '' : `?${text}`
}

const albumPath = (id: string) => `${ALBUMS}/${encodeURIComponent(id)}`

export const albums = {
  list: (query: AlbumQuery) =>
    request<Page<AlbumListEntry>>('GET', `${ALBUMS}${queryString(query)}`),
  find: (id: string) => request<AlbumView>('GET', albumPath(id)),
  editions: (id: string) => request<EditionsAnswer>('GET', `${albumPath(id)}/editions`),
  credits: (id: string) => request<readonly CreditGroup[]>('GET', `${albumPath(id)}/credits`),
  tags: (id: string) => request<AlbumTagsView>('GET', `${albumPath(id)}/tags`),
  planTags: (id: string, edit: AlbumTagsEdit) =>
    request<TagPlan>('POST', `${albumPath(id)}/tags/plan`, edit),
  writeTags: (id: string, edit: AlbumTagsEdit) =>
    request<TagWriteResult>('PUT', `${albumPath(id)}/tags`, edit),
  history: (id: string) => request<readonly HistoryEntry[]>('GET', `${albumPath(id)}/history`),
  undo: (id: string, entryId: number) =>
    request<UndoResult>('POST', `${albumPath(id)}/undo`, { entryId }),
  system: () => request<SystemFacts>('GET', '/api/system'),
}

/** A cover is served under the album's id, whichever kind of row it is. */
export const coverUrl = (id: string, size: number) =>
  `/api/media/covers/${encodeURIComponent(id)}?size=${size}`

export const streamUrl = (songId: string) => `/api/media/songs/${encodeURIComponent(songId)}/stream`
