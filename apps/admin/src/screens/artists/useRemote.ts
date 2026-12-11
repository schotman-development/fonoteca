import { useCallback, useEffect, useState } from 'react'

import { ApiError } from '../../api/http.ts'

export type Remote<T> =
  | { readonly status: 'loading' }
  | { readonly status: 'ready'; readonly data: T }
  | { readonly status: 'failed'; readonly offline: boolean; readonly message: string }

/** A request that never got an answer is the network's fault; any answer, even a refusal, is the server's. */
export function failureOf(error: unknown): Extract<Remote<never>, { status: 'failed' }> {
  if (error instanceof ApiError) return { status: 'failed', offline: false, message: error.message }
  return { status: 'failed', offline: true, message: 'The server could not be reached.' }
}

/** The answer of `load`, asked again whenever `key` changes or `reload` is called. */
export function useRemote<T>(
  load: () => Promise<T>,
  key: string,
): { readonly remote: Remote<T>; readonly reload: () => void } {
  const [remote, setRemote] = useState<Remote<T>>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)

  // biome-ignore lint/correctness/useExhaustiveDependencies: `key` names what `load` asks for.
  useEffect(() => {
    let stale = false
    setRemote({ status: 'loading' })
    load().then(
      (data) => {
        if (!stale) setRemote({ status: 'ready', data })
      },
      (error: unknown) => {
        if (!stale) setRemote(failureOf(error))
      },
    )
    return () => {
      stale = true
    }
  }, [key, attempt])

  return { remote, reload: useCallback(() => setAttempt((count) => count + 1), []) }
}
