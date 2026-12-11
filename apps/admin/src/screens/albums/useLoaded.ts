import { useCallback, useEffect, useRef, useState } from 'react'

export type Loaded<T> =
  | { readonly state: 'loading' }
  | { readonly state: 'failed'; readonly message: string }
  | { readonly state: 'ready'; readonly data: T }

/**
 * The answer of `read`, asked again when `key` changes or `reload` is called. A reload keeps showing the
 * answer it has until the new one arrives, so what is on screen (an editor, its outcome) stays mounted.
 */
export function useLoaded<T>(read: () => Promise<T>, key: string): [Loaded<T>, () => void] {
  const [loaded, setLoaded] = useState<Loaded<T>>({ state: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const loadedKey = useRef(key)

  // biome-ignore lint/correctness/useExhaustiveDependencies: `key` stands for everything `read` closes over.
  useEffect(() => {
    let current = true
    const reloading = loadedKey.current === key
    loadedKey.current = key
    setLoaded((current) =>
      reloading && current.state === 'ready' ? current : { state: 'loading' },
    )
    read().then(
      (data) => current && setLoaded({ state: 'ready', data }),
      (error: unknown) =>
        current &&
        setLoaded({
          state: 'failed',
          message: error instanceof Error ? error.message : String(error),
        }),
    )
    return () => {
      current = false
    }
  }, [key, attempt])

  return [loaded, useCallback(() => setAttempt((count) => count + 1), [])]
}
