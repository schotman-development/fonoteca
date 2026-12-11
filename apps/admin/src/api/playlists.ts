import { request } from './http.ts'

export type PlaylistItem = {
  readonly id: string
  readonly name: string
  /** Under the first music root: `Playlists/Soprano.m3u8`. */
  readonly path: string
  readonly isSmart: boolean
  /** Songs the library holds; `missingCount` more are lines it does not. */
  readonly songCount: number
  readonly durationSeconds: number
  readonly missingCount: number
  readonly changed: string
  /** At most four albums', each different, for the mosaic. */
  readonly coverIds: readonly string[]
  readonly comment: string | null
  readonly isPublic: boolean
}

export type PlaylistList = { readonly count: number; readonly playlists: readonly PlaylistItem[] }

export type PlaylistLine = {
  /** From zero, among every line, the missing ones too. */
  readonly position: number
  readonly key: string
  readonly location: string
  readonly isHeld: boolean
  readonly title: string | null
  readonly artist: string | null
  readonly album: string | null
  readonly seconds: number | null
  readonly songId: string | null
  readonly coverId: string | null
  readonly format: string | null
}

export type SmartMatch = 'All' | 'Any'

export type SmartCondition = {
  readonly field: string
  readonly operator: string
  readonly values: readonly string[]
}

export type SmartGroup = {
  readonly match: SmartMatch
  readonly conditions: readonly SmartCondition[]
  readonly groups: readonly SmartGroup[]
}

export type SmartRules = {
  readonly where: SmartGroup
  readonly order: string
  readonly limit: number | null
  readonly seed: number
}

export type PlaylistView = {
  readonly playlist: PlaylistItem
  readonly lines: readonly PlaylistLine[]
  readonly rules: SmartRules | null
  /** False for a file that is not UTF-8, which is never written. */
  readonly isWritable: boolean
}

export type SmartValueKind = 'Text' | 'Number' | 'Days' | 'Artists' | 'Choices'

export type SmartField = {
  readonly id: string
  readonly group: string
  readonly label: string
  readonly kind: SmartValueKind
  readonly operators: readonly string[]
  readonly choices: readonly string[]
}

export type SmartPreview = {
  readonly songCount: number
  readonly durationSeconds: number
  readonly songs: readonly PlaylistLine[]
}

/** `written` is false for a dry run: file writes are off and nothing was saved. */
export type SmartSaved = {
  readonly written: boolean
  readonly songCount: number
  readonly durationSeconds: number
  readonly playlist: PlaylistView | null
}

export type ImprovementItem = {
  readonly sentence: string
  readonly position: number | null
  readonly heldAlbumId: string | null
  readonly providerId: string | null
  readonly offeredAlbumId: string | null
}

export type ImprovementGroup = {
  readonly count: number
  readonly sentence: string
  readonly items: readonly ImprovementItem[]
}

export type Improvements = {
  readonly total: number
  readonly missingFiles: ImprovementGroup
  readonly betterQuality: ImprovementGroup
  readonly duplicates: ImprovementGroup
}

export type AppliedImprovement = { readonly count: number; readonly playlist: PlaylistView }

/** Improvements the server applies itself; a better copy is a download. */
export type AppliedKind = 'missing-files' | 'duplicates'

const path = (id: string) => `/api/playlists/${encodeURIComponent(id)}`

export const playlists = {
  list: () => request<PlaylistList>('GET', '/api/playlists'),
  find: (id: string) => request<PlaylistView>('GET', path(id)),
  create: (name: string) => request<PlaylistView>('POST', '/api/playlists', { name }),
  rename: (id: string, name: string) => request<PlaylistView>('PATCH', path(id), { name }),
  remove: (id: string) => request<void>('DELETE', path(id)),
  addSongs: (id: string, songIds: readonly string[]) =>
    request<PlaylistView>('POST', `${path(id)}/songs`, { songIds }),
  removeLine: (id: string, position: number) =>
    request<PlaylistView>('DELETE', `${path(id)}/lines/${position}`),
  /** `order` names every current position once, in the new order. */
  reorder: (id: string, order: readonly number[]) =>
    request<PlaylistView>('PUT', `${path(id)}/order`, { order }),
  improvements: (id: string) => request<Improvements>('GET', `${path(id)}/improvements`),
  improve: (id: string, kind: AppliedKind) =>
    request<AppliedImprovement>('POST', `${path(id)}/improvements/${kind}`),
  smartFields: () => request<readonly SmartField[]>('GET', '/api/playlists/smart/fields'),
  preview: (rules: SmartRules) =>
    request<SmartPreview>('POST', '/api/playlists/smart/preview', { rules }),
  createSmart: (name: string, rules: SmartRules) =>
    request<SmartSaved>('POST', '/api/playlists/smart', { name, rules }),
  saveRules: (id: string, rules: SmartRules) =>
    request<SmartSaved>('PUT', `${path(id)}/rules`, { rules }),
}
