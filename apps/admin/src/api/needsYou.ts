import { request } from './http.ts'

export type NeedKind = 'Unidentified' | 'Duplicates' | 'Incomplete' | 'Upgrades' | 'Damaged'

export type NeedsYou = {
  readonly kinds: readonly { readonly kind: NeedKind; readonly count: number }[]
  readonly total: number
}

export const needsYou = {
  counts: () => request<NeedsYou>('GET', '/api/needs-you'),
  /** The one number the sidebar polls. */
  total: () => request<{ readonly total: number }>('GET', '/api/needs-you/count'),
}
