import { request } from '../../../api/http.ts'
import type { Account } from '../../../api/session.ts'

/** Everything an administrator sets on an account; `musicRootIds` null is every folder, kept as it is on an edit. */
export type AccountSettings = {
  readonly roles: readonly string[]
  readonly email: string | null
  readonly maximumBitRateKbps: number
  readonly musicRootIds: readonly number[] | null
  readonly displayName: string | null
}

const account = (username: string) => `/api/accounts/${encodeURIComponent(username)}`

export const accounts = {
  list: () => request<readonly Account[]>('GET', '/api/accounts'),
  add: (username: string, password: string, settings: AccountSettings) =>
    request<void>('POST', '/api/accounts', { username, password, settings }),
  save: (username: string, settings: AccountSettings) =>
    request<void>('PUT', account(username), settings),
  setPassword: (username: string, password: string) =>
    request<void>('PUT', `${account(username)}/password`, { password }),
  remove: (username: string) => request<void>('DELETE', account(username)),
  changeOwnPassword: (current: string, next: string) =>
    request<void>('PUT', '/api/account/password', { current, new: next }),
}
