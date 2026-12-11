import { useCallback, useEffect, useRef, useState } from 'react'

export type Read<T> =
  | { readonly status: 'loading' }
  | { readonly status: 'failed'; readonly message: string; readonly reload: () => void }
  | { readonly status: 'ready'; readonly data: T; readonly reload: () => void }

/**
 * One read of the server, asked again when `key` changes and, with `pollMs`, at that beat.
 * A failed poll keeps the data already shown; only a first read can leave the screen `failed`.
 */
export function useRead<T>(read: () => Promise<T>, key: string, pollMs?: number): Read<T> {
  const [state, setState] = useState<Read<T>>({ status: 'loading' })
  const [tick, setTick] = useState(0)
  const latest = useRef(read)
  latest.current = read
  const reload = useCallback(() => setTick((n) => n + 1), [])

  // biome-ignore lint/correctness/useExhaustiveDependencies: key and tick are the triggers; read is held in a ref.
  useEffect(() => {
    let stopped = false
    let timer: ReturnType<typeof setTimeout> | undefined
    const beat = async () => {
      try {
        const data = await latest.current()
        if (!stopped) setState({ status: 'ready', data, reload })
      } catch (error) {
        const message = error instanceof Error ? error.message : 'The server did not answer'
        if (!stopped)
          setState((now) => (now.status === 'ready' ? now : { status: 'failed', message, reload }))
      }
      if (!stopped && pollMs) timer = setTimeout(() => void beat(), pollMs)
    }
    setState((now) => (now.status === 'ready' ? now : { status: 'loading' }))
    void beat()
    return () => {
      stopped = true
      clearTimeout(timer)
    }
  }, [key, tick, pollMs, reload])

  return state
}
