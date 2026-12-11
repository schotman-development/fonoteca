import { request } from './http.ts'

/** The server's `AccountView`. */
export type Account = {
  readonly username: string
  readonly displayName: string
  readonly roles: readonly string[]
  readonly roleText: string
  readonly email: string | null
  readonly maximumBitRateKbps: number
  readonly musicRootIds: readonly number[] | null
}

export const session = {
  read: () => request<Account>('GET', '/api/session'),
  signIn: (username: string, password: string) =>
    request<Account>('POST', '/api/session', { username, password }),
  signOut: () => request<void>('DELETE', '/api/session'),
}
