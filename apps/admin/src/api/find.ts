import { request } from './http.ts'

export type SearchKind = 'Artist' | 'Album' | 'Song' | 'Work'

export type SearchHit = {
  readonly kind: SearchKind
  readonly id: string | null
  readonly title: string
  readonly artist: string | null
  readonly artistId: string | null
  readonly album: string | null
  readonly albumId: string | null
  readonly year: number | null
  readonly releaseTypes: readonly string[]
  readonly musicBrainzId: string | null
  readonly hasCover: boolean
  readonly count: number | null
}

export type WantedReason = 'Missing' | 'Requested' | 'Upgrade'

export type WantedOffer = {
  readonly providerId: string
  readonly albumId: string
  readonly trackCount: number | null
  readonly coverUrl: string | null
  readonly format: string | null
  readonly canDownload: boolean
}

export type WantedAlbum = {
  readonly artist: string
  readonly title: string
  readonly year: number | null
  readonly offers: readonly WantedOffer[]
  readonly reason: WantedReason
  readonly releaseGroupId: string | null
  readonly upgrade: {
    readonly heldAlbumId: string
    readonly heldFormat: string
    readonly offeredFormat: string
  } | null
}

export type WantedList = {
  readonly albums: readonly WantedAlbum[]
  readonly dismissed: readonly { readonly artist: string; readonly title: string }[]
  readonly problems: readonly {
    readonly artist: string
    readonly providerId: string
    readonly message: string
  }[]
  readonly answered: string | null
}

export type OfferedTrackHeld = {
  readonly id: string
  readonly disc: number
  readonly position: number
  readonly title: string
  readonly durationMs: number | null
  readonly available: boolean
  readonly held: boolean
}

export type WantedOfferDetail = {
  readonly providerId: string
  readonly albumId: string
  readonly title: string
  readonly artist: string | null
  readonly year: number | null
  readonly coverUrl: string | null
  readonly format: string
  readonly canDownload: boolean
  readonly problem: string | null
  readonly tracks: readonly OfferedTrackHeld[]
}

export type ProviderInfo = {
  readonly id: string
  readonly name: string
  readonly configured: boolean
  readonly canDownload: boolean
  readonly problem: string | null
}

export const DOWNLOAD_STATES = [
  'Queued',
  'Fetching',
  'AwaitingAnswer',
  'Filing',
  'Done',
  'Failed',
  'Cancelled',
  'Paused',
] as const
export type DownloadStateName = (typeof DOWNLOAD_STATES)[number]

export type DownloadJob = {
  readonly id: string
  readonly providerId: string
  readonly albumId: string
  readonly artist: string
  readonly title: string
  /** Numeric on the wire (the enum carries no string converter); `downloadState` names it. */
  readonly state: number | DownloadStateName
  readonly progress: number
  readonly message: string | null
  readonly held: readonly string[]
  readonly filedTo: string | null
  readonly created: string
  readonly updated: string
  readonly coverUrl: string | null
  readonly format: string | null
  readonly year: number | null
  readonly bytesDone: number
  readonly bytesTotal: number | null
  readonly bytesTotalIsEstimate: boolean
  readonly secondsLeft: number | null
  readonly replacesAlbumId: string | null
  readonly replacesFormat: string | null
  readonly filedAlbumId: string | null
}

export type LibraryEvent = {
  readonly id: string
  readonly atUtc: string
  readonly sentence: string
  readonly followUp: {
    readonly kind: 'Show' | 'Undo'
    readonly targetIds: readonly string[]
  } | null
  readonly scope: { readonly kind: 'Album' | 'Folder'; readonly id: string } | null
}

export type ActivityPage = {
  readonly days: readonly { readonly date: string; readonly events: readonly LibraryEvent[] }[]
  readonly next: string | null
}

const enc = encodeURIComponent

export const find = {
  search: (text: string, kind: SearchKind | null) =>
    request<SearchHit[]>('GET', `/api/library/search?q=${enc(text)}${kind ? `&kind=${kind}` : ''}`),
}

export const wanted = {
  list: () => request<WantedList>('GET', '/api/wanted'),
  refresh: () => request<void>('POST', '/api/wanted/refresh'),
  offer: (providerId: string, albumId: string, heldAlbumId: string | null) =>
    request<WantedOfferDetail>(
      'GET',
      `/api/wanted/offers/${enc(providerId)}/${enc(albumId)}${heldAlbumId ? `?heldAlbumId=${enc(heldAlbumId)}` : ''}`,
    ),
}

export const downloads = {
  providers: () => request<ProviderInfo[]>('GET', '/api/downloads/providers'),
  list: () => request<DownloadJob[]>('GET', '/api/downloads'),
  /** `replacesAlbumId` makes it a replacement of that held album. */
  start: (providerId: string, albumId: string, replacesAlbumId: string | null) =>
    request<DownloadJob>('POST', '/api/downloads', {
      providerId,
      albumId,
      trackIds: null,
      replacesAlbumId,
    }),
  pauseAll: () => request<{ count: number }>('POST', '/api/downloads/pause', {}),
  resumeAll: () => request<{ count: number }>('POST', '/api/downloads/resume', {}),
  pause: (id: string) => request<void>('POST', `/api/downloads/${id}/pause`, {}),
  resume: (id: string) => request<void>('POST', `/api/downloads/${id}/resume`, {}),
  retry: (id: string) => request<void>('POST', `/api/downloads/${id}/retry`, {}),
  cancel: (id: string) => request<void>('DELETE', `/api/downloads/${id}`),
  answer: (id: string, fileAnyway: boolean) =>
    request<void>('POST', `/api/downloads/${id}/answer`, { fileAnyway }),
}

export const activity = {
  page: (before: string | null) =>
    request<ActivityPage>(
      'GET',
      `/api/activity?utcOffsetMinutes=${-new Date().getTimezoneOffset()}${before ? `&before=${enc(before)}` : ''}`,
    ),
  undo: (id: string) => request<void>('POST', `/api/activity/${enc(id)}/undo`, {}),
}
