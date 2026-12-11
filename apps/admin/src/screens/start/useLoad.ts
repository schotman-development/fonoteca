import { useCallback, useEffect, useState } from 'react'

export type Loaded<T> =
  | { readonly status: 'loading' }
  | { readonly status: 'failed'; readonly message: string; readonly retry: () => void }
  | { readonly status: 'ready'; readonly data: T; readonly reload: () => void }

/**
 * Reads once on mount and again whenever `key` changes or the caller reloads; the last answer stays
 * while the next is read so a list does not blink away on every answer.
 */
export function useLoad<T>(read: () => Promise<T>, key: string): Loaded<T> {
  const [data, setData] = useState<{ readonly value: T }>()
  const [failure, setFailure] = useState<string>()
  const [round, setRound] = useState(0)
  const reload = useCallback(() => setRound((value) => value + 1), [])

  // biome-ignore lint/correctness/useExhaustiveDependencies: `key` names what `read` reads.
  useEffect(() => {
    let stale = false
    setFailure(undefined)
    read().then(
      (value) => {
        if (!stale) setData({ value })
      },
      (error: unknown) => {
        if (!stale) setFailure(error instanceof Error ? error.message : 'The server did not answer')
      },
    )
    return () => {
      stale = true
    }
  }, [key, round])

  if (failure !== undefined) return { status: 'failed', message: failure, retry: reload }
  if (data === undefined) return { status: 'loading' }
  return { status: 'ready', data: data.value, reload }
}
