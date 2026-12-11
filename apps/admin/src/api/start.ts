import { request } from './http.ts'

/** A .NET TimeSpan as the server writes it: "hh:mm:ss", with a "d." in front past a day. */
export type TimeSpanText = string

export type HealthCount = { readonly passing: number; readonly total: number }

export type LibraryFigures = {
  readonly albumArtists: number
  readonly albums: number
  readonly songs: number
  readonly works: number
  readonly composers: number
  readonly bytes: number
  readonly untaggedFolders: number
  readonly quality: { readonly hiRes: number; readonly cdQuality: number; readonly lossy: number }
  readonly health: {
    readonly musicBrainz: HealthCount
    readonly tagsComplete: HealthCount
    readonly cover: HealthCount
  }
}

export type CalendarRelease = {
  readonly releaseGroupId: string
  readonly title: string
  readonly kind: string
  /** yyyy-MM-dd. */
  readonly date: string
  readonly artistId: string
  readonly artistName: string
  readonly isUpcoming: boolean
  readonly isFollowing: boolean
  readonly isHeld: boolean
  readonly albumId: string | null
  readonly isWanted: boolean
}

export type ReleaseCalendar = {
  readonly releases: readonly CalendarRelease[]
  readonly artistsNotYetAsked: number
}

/** The numbers a download carries; the server writes the enum as its number. */
export const DOWNLOAD_STATE = {
  queued: 0,
  fetching: 1,
  awaitingAnswer: 2,
  filing: 3,
  done: 4,
  failed: 5,
  cancelled: 6,
  paused: 7,
} as const

export type DownloadJob = {
  readonly id: string
  readonly artist: string
  readonly title: string
  readonly state: number
  /** 0 to 1. */
  readonly progress: number
  readonly format: string | null
}

export const library = {
  summary: () => request<LibraryFigures>('GET', '/api/library/summary'),
  releases: () => request<ReleaseCalendar>('GET', '/api/library/releases'),
}

export const downloads = {
  /** An administrator's; anyone else is refused. */
  list: () => request<readonly DownloadJob[]>('GET', '/api/downloads'),
  start: (providerId: string, albumId: string, replacesAlbumId: string | null) =>
    request<unknown>('POST', '/api/downloads', { providerId, albumId, replacesAlbumId }),
}

export type WantedUpgrade = {
  readonly heldAlbumId: string
  readonly heldFormat: string
  readonly offeredFormat: string
}

export type WantedOffer = {
  readonly providerId: string
  readonly albumId: string
  readonly canDownload: boolean
  readonly format: string | null
}

export type WantedAlbum = {
  readonly artist: string
  readonly title: string
  readonly year: number | null
  readonly offers: readonly WantedOffer[]
  readonly reason: 'Missing' | 'Requested' | 'Upgrade'
  readonly upgrade: WantedUpgrade | null
}

export const wanted = {
  list: () => request<{ readonly albums: readonly WantedAlbum[] }>('GET', '/api/wanted'),
  want: (release: CalendarRelease) =>
    request<void>('POST', '/api/wanted/wants', {
      artist: release.artistName,
      title: release.title,
      year: Number(release.date.slice(0, 4)),
      releaseGroupId: release.releaseGroupId,
    }),
  dismiss: (artist: string, title: string) =>
    request<void>('POST', '/api/wanted/dismissals', { artist, title }),
}

export type QueuePlace<TQuestion> = {
  readonly question: TQuestion
  /** From 1, among the questions still open. */
  readonly position: number
  readonly total: number
  readonly previousId: string | null
  readonly nextId: string | null
}

/** What answering a question gives back: where the queue goes next. */
export type Answered = { readonly nextId: string | null }

export type UnidentifiedQuestion = {
  readonly id: string
  readonly title: string
  readonly path: string
  readonly fileCount: number
  readonly format: string | null
  readonly duration: TimeSpanText | null
  readonly album: string | null
  readonly artist: string | null
  readonly disc: number | null
  readonly year: number | null
  readonly hasMusicBrainzId: boolean
  readonly added: string
}

export type ReleaseHit = {
  readonly id: string
  readonly title: string
  readonly artistCredit: string | null
  readonly date: string | null
  readonly country: string | null
  readonly trackCount: number | null
  readonly score: number
}

export type FolderFile = {
  readonly id: string
  readonly title: string
  readonly length: TimeSpanText | null
}

export type Seat = {
  readonly file: FolderFile
  readonly position: number
  readonly track: { readonly title: string } | null
  readonly fits: boolean
}

export type FolderComparison = {
  readonly release: {
    readonly id: string
    readonly title: string
    readonly artist: string | null
    readonly year: number | null
    readonly trackCount: number
    readonly discCount: number
  }
  readonly disc: number
  readonly fileCount: number
  readonly fitCount: number
  readonly discs: readonly {
    readonly position: number
    readonly title: string | null
    readonly trackCount: number
    readonly fitCount: number
  }[]
  readonly seats: readonly (Seat & {
    readonly track: { readonly title: string; readonly lengthMilliseconds: number | null } | null
  })[]
}

export type Change<T> = { readonly from: T | null; readonly to: T | null }

export type TitleRow = {
  readonly fileId: string
  readonly position: number
  readonly fileTitle: string
  readonly albumTitle: string | null
  readonly isCorrected: boolean
  readonly isLeftOut: boolean
  readonly fileLength: TimeSpanText | null
  readonly trackLength: TimeSpanText | null
  readonly fits: boolean
}

export type FilingPlan = {
  readonly fromFolder: string
  readonly toFolder: string
  readonly album: Change<string>
  readonly albumArtist: Change<string>
  readonly year: Change<number>
  readonly discFrom: number | null
  readonly disc: number
  readonly discCount: number
  readonly filesGainingIds: number
  readonly titlesCorrected: number
  readonly unseatedFiles: number
  readonly titles: readonly TitleRow[]
}

export type FilingChoice = {
  readonly release: string
  readonly disc: number
  readonly leftOut: readonly string[]
}

export type FilingWriteResult = { readonly movedTo: string | null }

export type DuplicateCopy = {
  readonly id: string
  readonly path: string
  readonly format: string
  readonly size: number
  readonly duration: TimeSpanText | null
}

export type DuplicateQuestion = {
  readonly id: string
  readonly title: string
  readonly artist: string | null
  readonly album: string | null
  readonly copies: readonly DuplicateCopy[]
}

export type IncompleteQuestion = {
  readonly id: string
  readonly title: string
  readonly artist: string | null
  readonly held: number
  readonly expected: number
  readonly missing: readonly {
    readonly disc: number
    readonly position: number
    readonly title: string
  }[]
}

export type DamagedQuestion = {
  readonly id: string
  readonly title: string
  readonly artist: string | null
  readonly album: string | null
  readonly path: string
  readonly message: string
  readonly checkedUtc: string
}

const post = <T>(path: string, body?: unknown) => request<T>('POST', path, body)

function queue<TQuestion>(kind: string) {
  const base = `/api/needs-you/${kind}`
  return {
    list: () => request<readonly TQuestion[]>('GET', `${base}/`),
    find: (id: string) =>
      request<QueuePlace<TQuestion>>('GET', `${base}/${encodeURIComponent(id)}`),
    answer: (id: string, action: string, body?: unknown) =>
      post<Answered>(`${base}/${encodeURIComponent(id)}/${action}`, body),
  }
}

export const duplicates = queue<DuplicateQuestion>('duplicates')
export const incomplete = queue<IncompleteQuestion>('incomplete')
export const damaged = queue<DamagedQuestion>('damaged')

const unidentifiedQueue = queue<UnidentifiedQuestion>('unidentified')

export const unidentified = {
  ...unidentifiedQueue,
  candidates: (id: string, text?: string) =>
    request<readonly ReleaseHit[]>(
      'GET',
      `/api/needs-you/unidentified/${encodeURIComponent(id)}/candidates${text ? `?q=${encodeURIComponent(text)}` : ''}`,
    ),
  compare: (id: string, release: string, disc?: number) =>
    request<FolderComparison>(
      'GET',
      `/api/needs-you/unidentified/${encodeURIComponent(id)}/compare?release=${release}${disc ? `&disc=${disc}` : ''}`,
    ),
  preview: (id: string, choice: FilingChoice) => {
    const leftOut = choice.leftOut.map((file) => `&leftOut=${encodeURIComponent(file)}`).join('')
    return request<FilingPlan>(
      'GET',
      `/api/needs-you/unidentified/${encodeURIComponent(id)}/preview?release=${choice.release}&disc=${choice.disc}${leftOut}`,
    )
  },
  skip: (id: string) => unidentifiedQueue.answer(id, 'skip'),
  notAnAlbum: (id: string) => unidentifiedQueue.answer(id, 'not-an-album'),
  /** Keeps the choice as the folder's answer; `write` then carries it out. */
  file: (id: string, choice: FilingChoice) => unidentifiedQueue.answer(id, 'decision', choice),
  write: (id: string) =>
    post<FilingWriteResult>(`/api/needs-you/unidentified/${encodeURIComponent(id)}/write`),
}

export const songStreamUrl = (fileId: string) =>
  `/api/media/songs/${encodeURIComponent(fileId)}/stream`
