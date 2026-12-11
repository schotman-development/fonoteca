import { useCallback, useEffect, useRef, useState } from 'react'

import { upload } from '../../api/files.ts'

export type PendingUpload = {
  readonly key: number
  readonly name: string
  readonly isSending: boolean
  /** 0 to 1, while sending. */
  readonly fraction: number
}

/**
 * Files sent one at a time into a folder: the server keeps one writer per folder, and an album's
 * files are large. A refused file stops its own row, not the ones behind it.
 */
export function useUploads(folderId: string | null, onSent: () => void) {
  const [queue, setQueue] = useState<readonly PendingUpload[]>([])
  const [problem, setProblem] = useState<string>()
  const waiting = useRef<{ key: number; file: File }[]>([])
  const running = useRef<{ key: number; controller: AbortController } | undefined>(undefined)
  const nextKey = useRef(0)

  const drop = useCallback(
    (key: number) => setQueue((current) => current.filter((each) => each.key !== key)),
    [],
  )

  const pump = useCallback(async () => {
    if (running.current || folderId === null) return
    const next = waiting.current.shift()
    if (!next) return
    const controller = new AbortController()
    running.current = { key: next.key, controller }
    setQueue((current) =>
      current.map((each) => (each.key === next.key ? { ...each, isSending: true } : each)),
    )
    try {
      await upload(
        folderId,
        next.file,
        (fraction) =>
          setQueue((current) =>
            current.map((each) => (each.key === next.key ? { ...each, fraction } : each)),
          ),
        controller.signal,
      )
      onSent()
    } catch (error) {
      if (!(error instanceof DOMException && error.name === 'AbortError')) {
        setProblem(`${next.file.name}: ${error instanceof Error ? error.message : String(error)}`)
      }
    } finally {
      drop(next.key)
      running.current = undefined
      void pump()
    }
  }, [folderId, onSent, drop])

  const add = (files: readonly File[]) => {
    setProblem(undefined)
    const added = files.map((file) => ({ key: nextKey.current++, file }))
    waiting.current.push(...added)
    setQueue((current) => [
      ...current,
      ...added.map(({ key, file }) => ({ key, name: file.name, isSending: false, fraction: 0 })),
    ])
    void pump()
  }

  const cancel = (key: number) => {
    waiting.current = waiting.current.filter((each) => each.key !== key)
    if (running.current?.key === key) running.current.controller.abort()
    else drop(key)
  }

  // Leaving the folder ends what is still being sent; the server keeps nothing of a half file.
  useEffect(
    () => () => {
      waiting.current = []
      running.current?.controller.abort()
    },
    [],
  )

  return { queue, problem, add, cancel }
}
