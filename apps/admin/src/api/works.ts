import type { Page } from './artists.ts'
import { request } from './http.ts'

/** The server's `WorkListEntry`; `covers` are album ids, at most four. */
export type WorkEntry = {
  readonly id: string
  readonly title: string
  readonly kind: string | null
  readonly musicBrainzId: string | null
  readonly writers: readonly string[]
  readonly covers: readonly string[]
  readonly recordingCount: number
}

export type WorkCredit = { readonly role: string; readonly name: string }

/** `duration` is a .NET TimeSpan, "00:10:57". */
export type WorkRecording = {
  readonly songId: string
  readonly title: string
  readonly performer: string | null
  readonly performerId: string | null
  readonly albumId: string | null
  readonly album: string | null
  readonly edition: string | null
  readonly year: number | null
  readonly duration: string | null
  readonly format: string
  readonly hasCover: boolean
}

export type WorkView = {
  readonly entry: WorkEntry
  readonly credits: readonly WorkCredit[]
  readonly recordings: readonly WorkRecording[]
}

export type WorkListRequest = {
  readonly q: string
  readonly sort: string
  readonly offset: number
  readonly count: number
}

export const works = {
  list: (asked: WorkListRequest) =>
    request<Page<WorkEntry>>(
      'GET',
      `/api/library/works?${new URLSearchParams({
        q: asked.q,
        sort: asked.sort,
        offset: String(asked.offset),
        count: String(asked.count),
      }).toString()}`,
    ),
  find: (id: string) => request<WorkView>('GET', `/api/library/works/${encodeURIComponent(id)}`),
}
