import { coverUrl } from '../../api/artists.ts'

export const artistPath = (id: string) => `/artists/${encodeURIComponent(id)}`
export const composerPath = (id: string) => `/composers/${encodeURIComponent(id)}`
export const albumPath = (id: string) => `/albums/${encodeURIComponent(id)}`

/** A picture is asked for only where the library says it has one; the row draws initials otherwise. */
export const portraitOf = (id: string, hasCover: boolean, size = 80) =>
  hasCover ? coverUrl(id, size) : undefined
