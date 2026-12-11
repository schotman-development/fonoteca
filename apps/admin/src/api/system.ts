import { request } from './http.ts'

export type SystemFacts = {
  readonly fileWritesAllowed: boolean
  /** Filled for an administrator only. */
  readonly providerSecrets: readonly { readonly providerId: string; readonly isSet: boolean }[]
}

export const system = {
  facts: () => request<SystemFacts>('GET', '/api/system'),
}
