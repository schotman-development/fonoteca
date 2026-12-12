import { useEffect, useSyncExternalStore } from 'react'

import { uploadQueue } from './uploadQueue.ts'

export type PendingUpload = {
  readonly key: number
  readonly name: string
  readonly isSending: boolean
  /** 0 to 1, while sending. */
  readonly fraction: number
}

/** The session's upload queue as one folder sees it; `onSent` runs after each file of it lands. */
export function useUploads(folderId: string | null, folderName: string, onSent: () => void) {
  const queue = useSyncExternalStore(uploadQueue.subscribe, uploadQueue.snapshot)
  const problem = useSyncExternalStore(uploadQueue.subscribe, uploadQueue.problem)

  useEffect(
    () =>
      uploadQueue.onSent((sentInto) => {
        if (sentInto === folderId) onSent()
      }),
    [folderId, onSent],
  )

  const here: PendingUpload[] = queue
    .filter((each) => each.folderId === folderId && each.state !== 'sent')
    .map((each) => ({
      key: each.key,
      name: each.name,
      isSending: each.state === 'sending',
      fraction: each.fraction,
    }))

  const add = (files: readonly File[]) => {
    if (folderId !== null) uploadQueue.add(folderId, folderName, files)
  }

  return { queue: here, problem, add, cancel: uploadQueue.cancel }
}
