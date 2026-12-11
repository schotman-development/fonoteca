import { request } from './http.ts'
import type { WorkEntry } from './works.ts'

export type ArtistSummary = {
  readonly id: string
  readonly name: string
  readonly albumCount: number
  readonly sortName: string | null
  readonly disambiguation: string | null
  readonly musicBrainzId: string | null
  readonly roles: readonly string[]
  readonly hasCover: boolean
}

export type ArtistListEntry = {
  readonly artist: ArtistSummary
  readonly genres: readonly string[]
  readonly isFollowed: boolean
}

export type Page<T> = { readonly items: readonly T[]; readonly total: number }

export type AlbumListEntry = {
  readonly id: string
  readonly isFolder: boolean
  readonly name: string
  readonly artist: string | null
  readonly artistId: string | null
  readonly year: number | null
  readonly songCount: number
  readonly hasCover: boolean
  readonly format: string | null
}

export type MusicBrainzState = 'Known' | 'NoId' | 'NotFound' | 'Unavailable'

export type ArtistLink = {
  readonly kind: string
  readonly type: string
  readonly url: string
  readonly ended: boolean
}

export type Relationship = {
  readonly name: string
  readonly targetKind: string
  readonly id: string
  readonly begin: string | null
  readonly end: string | null
  readonly qualifiers: readonly string[]
}

export type ArtistFacts = {
  readonly name: string
  readonly sortName: string | null
  readonly type: string | null
  readonly gender: string | null
  readonly disambiguation: string | null
  readonly country: string | null
  readonly area: string | null
  readonly begin: string | null
  readonly beginPlace: string | null
  readonly end: string | null
  readonly ended: boolean
  readonly aliases: readonly string[]
  readonly ipis: readonly string[]
  readonly rating: { readonly value: number; readonly votes: number } | null
  readonly genres: readonly string[]
  readonly tags: readonly string[]
  readonly links: readonly ArtistLink[]
  readonly relationships: readonly {
    readonly label: string
    readonly entries: readonly Relationship[]
  }[]
}

export type ArtistFactsAnswer = {
  readonly state: MusicBrainzState
  readonly musicBrainzId: string | null
  readonly facts: ArtistFacts | null
}

export type ArtistView = {
  readonly entry: ArtistListEntry
  readonly albums: readonly AlbumListEntry[]
  readonly facts: ArtistFactsAnswer
}

export type BiographySource = {
  readonly name: string
  readonly url: string | null
  readonly licence: string | null
}

export type BiographyView = {
  readonly text: string | null
  readonly source: BiographySource | null
  readonly facts: ArtistFactsAnswer
}

export type ReleaseRowView = {
  readonly releaseGroupId: string
  readonly title: string
  readonly firstReleaseDate: string | null
  readonly year: number | null
  readonly albumId: string | null
  readonly isHeld: boolean
  readonly isWanted: boolean
}

export type ReleaseKindGroup = {
  readonly kind: string
  readonly total: number
  readonly inLibrary: number
  readonly releases: readonly ReleaseRowView[]
}

export type DiscographyAnswer = {
  readonly state: MusicBrainzState
  readonly groups: readonly ReleaseKindGroup[]
}

export type ArtistListRequest = {
  readonly q: string
  readonly show: string
  readonly sort: string
  readonly offset: number
  readonly count: number
}

function query(values: Record<string, string | number>): string {
  const parts = new URLSearchParams()
  for (const [key, value] of Object.entries(values)) {
    if (value !== '') parts.set(key, String(value))
  }
  return parts.toString()
}

const artistPath = (id: string) => `/api/library/artists/${encodeURIComponent(id)}`

/** The artist list and page, and the follow toggle: follows are kept by name, so the name is the key. */
export const artists = {
  list: (asked: ArtistListRequest) =>
    request<Page<ArtistListEntry>>('GET', `/api/library/artists?${query(asked)}`),
  find: (id: string) => request<ArtistView>('GET', artistPath(id)),
  releases: (id: string) => request<DiscographyAnswer>('GET', `${artistPath(id)}/releases`),
  biography: (id: string) => request<BiographyView>('GET', `${artistPath(id)}/biography`),
  follow: (name: string) => request<void>('POST', '/api/follows', { name }),
  unfollow: (name: string) =>
    request<void>('DELETE', `/api/follows?${new URLSearchParams({ name }).toString()}`),
  want: (artist: string, title: string, year: number | null, releaseGroupId: string) =>
    request<void>('POST', '/api/wanted/wants', { artist, title, year, releaseGroupId }),
}

export const coverUrl = (id: string, size = 128) =>
  `/api/media/covers/${encodeURIComponent(id)}?size=${size}`

/** The composers the songs' tags name; a composer's id is the artist's, so its portrait is served under it. */
export type ComposerEntry = {
  readonly id: string
  readonly name: string
  readonly born: number | null
  readonly died: number | null
  readonly workCount: number
  readonly albumCount: number
  readonly hasCover: boolean
}

export type ComposerView = {
  readonly entry: ComposerEntry
  readonly works: readonly WorkEntry[]
  readonly albums: readonly AlbumListEntry[]
}

export const composers = {
  list: (asked: ArtistListRequest) =>
    request<Page<ComposerEntry>>('GET', `/api/library/composers?${query(asked)}`),
  find: (id: string) =>
    request<ComposerView>('GET', `/api/library/composers/${encodeURIComponent(id)}`),
}
