import { useEffect, useState } from 'react'

/**
 * The latest answer of `read`, asked again every `intervalMs` while mounted.
 *
 * A failed read keeps the last answer and is asked again at the next beat: a
 * hint in a margin should not vanish because one request failed. The next
 * beat waits for the last read to finish, so a slow server is never stacked up.
 */
export function usePolled<T>(read: () => Promise<T>, intervalMs: number): T | undefined {
  const [answer, setAnswer] = useState<T>()

  // biome-ignore lint/correctness/useExhaustiveDependencies: callers pass a stable module function.
  useEffect(() => {
    let stopped = false
    let timer: ReturnType<typeof setTimeout> | undefined
    const beat = async () => {
      try {
        const next = await read()
        if (!stopped) setAnswer(next)
      } catch {
        // Kept: see above. A 401 is the sign-in gate's to answer, through the signed-out event.
      }
      if (!stopped) timer = setTimeout(() => void beat(), intervalMs)
    }
    void beat()
    return () => {
      stopped = true
      clearTimeout(timer)
    }
  }, [intervalMs])

  return answer
}
