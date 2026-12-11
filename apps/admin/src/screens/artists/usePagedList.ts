import { useCallback, useEffect, useRef, useState } from 'react'

import type { Page } from '../../api/artists.ts'
import { failureOf, type Remote } from './useRemote.ts'

export const PAGE_SIZE = 200

export type PagedList<T> = {
  readonly remote: Remote<{ readonly items: readonly T[]; readonly total: number }>
  readonly loadingMore: boolean
  readonly loadMore: () => void
  readonly reload: () => void
}

/** A list read page by page from the server; a new `key` (filter, scope, sort) starts again at the top. */
export function usePagedList<T>(
  load: (offset: number) => Promise<Page<T>>,
  key: string,
): PagedList<T> {
  const [remote, setRemote] = useState<PagedList<T>['remote']>({ status: 'loading' })
  const [loadingMore, setLoadingMore] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const generation = useRef(0)
  const loadRef = useRef(load)
  loadRef.current = load

  // biome-ignore lint/correctness/useExhaustiveDependencies: `key` names what `load` asks for.
  useEffect(() => {
    const mine = ++generation.current
    setRemote({ status: 'loading' })
    setLoadingMore(false)
    loadRef.current(0).then(
      (page) => {
        if (mine === generation.current) setRemote({ status: 'ready', data: page })
      },
      (error: unknown) => {
        if (mine === generation.current) setRemote(failureOf(error))
      },
    )
  }, [key, attempt])

  const loadMore = useCallback(() => {
    if (remote.status !== 'ready') return
    const mine = generation.current
    const held = remote.data
    setLoadingMore(true)
    loadRef.current(held.items.length).then(
      (page) => {
        if (mine !== generation.current) return
        setRemote({
          status: 'ready',
          data: { items: [...held.items, ...page.items], total: page.total },
        })
        setLoadingMore(false)
      },
      (error: unknown) => {
        if (mine !== generation.current) return
        setRemote(failureOf(error))
        setLoadingMore(false)
      },
    )
  }, [remote])

  return { remote, loadingMore, loadMore, reload: useCallback(() => setAttempt((n) => n + 1), []) }
}
