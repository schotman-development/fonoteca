import { request } from '../../../api/http.ts'

export type ApiKey = {
  readonly id: string
  readonly name: string
  readonly created: string
  readonly lastUsed: string | null
}

/** `key` is the secret itself, in the answer to the creating request and nowhere else. */
export type CreatedApiKey = Omit<ApiKey, 'lastUsed'> & { readonly key: string }

export const apiKeys = {
  list: () => request<readonly ApiKey[]>('GET', '/api/account/api-keys'),
  create: (name: string) => request<CreatedApiKey>('POST', '/api/account/api-keys', { name }),
  revoke: (id: string) =>
    request<void>('DELETE', `/api/account/api-keys/${encodeURIComponent(id)}`),
}
