import { upload } from '../../api/files.ts'
import { batchName, type QueuedUpload } from './uploadBatches.ts'

/**
 * Files sent one at a time, for the whole session: the server keeps one writer per folder and an
 * album's files are large, and leaving the Files screen must not end what was picked there. A
 * refused file stops its own row, not the ones behind it.
 */
let queue: readonly QueuedUpload[] = []
let problem: string | undefined
let nextKey = 0
let nextBatch = 0
let running: { key: number; controller: AbortController } | undefined
const pending = new Map<number, File>()
const changed = new Set<() => void>()
const sent = new Set<(folderId: string) => void>()

function publish(next: readonly QueuedUpload[]) {
  queue = next
  for (const listener of changed) listener()
}

function update(key: number, change: Partial<QueuedUpload>) {
  publish(queue.map((each) => (each.key === key ? { ...each, ...change } : each)))
}

/** A pick whose files are all sent, or gone, leaves the queue whole. */
function dropFinishedBatches() {
  const open = new Set(queue.filter((each) => each.state !== 'sent').map((each) => each.batch))
  publish(queue.filter((each) => open.has(each.batch)))
}

function remove(key: number) {
  pending.delete(key)
  publish(queue.filter((each) => each.key !== key))
  dropFinishedBatches()
}

async function pump(): Promise<void> {
  if (running) return
  const next = queue.find((each) => each.state === 'waiting')
  const file = next && pending.get(next.key)
  if (!next || !file) return
  const controller = new AbortController()
  running = { key: next.key, controller }
  update(next.key, { state: 'sending' })
  try {
    await upload(
      next.folderId,
      file,
      (fraction) => update(next.key, { fraction }),
      controller.signal,
    )
    pending.delete(next.key)
    update(next.key, { state: 'sent', fraction: 1 })
    for (const listener of sent) listener(next.folderId)
    dropFinishedBatches()
  } catch (error) {
    if (!(error instanceof DOMException && error.name === 'AbortError')) {
      problem = `${file.name}: ${error instanceof Error ? error.message : String(error)}`
    }
    remove(next.key)
  } finally {
    running = undefined
    void pump()
  }
}

export const uploadQueue = {
  add(folderId: string, destination: string, files: readonly File[]) {
    if (files.length === 0) return
    problem = undefined
    const batch = nextBatch++
    const batchLabel = batchName(files.map((file) => file.webkitRelativePath || file.name))
    const added = files.map((file) => {
      const key = nextKey++
      pending.set(key, file)
      return {
        key,
        batch,
        batchLabel,
        name: file.name,
        size: file.size,
        folderId,
        destination,
        state: 'waiting' as const,
        fraction: 0,
      }
    })
    publish([...queue, ...added])
    void pump()
  },
  cancel(key: number) {
    if (running?.key === key) running.controller.abort()
    else remove(key)
  },
  snapshot: () => queue,
  problem: () => problem,
  subscribe(listener: () => void) {
    changed.add(listener)
    return () => {
      changed.delete(listener)
    }
  },
  onSent(listener: (folderId: string) => void) {
    sent.add(listener)
    return () => {
      sent.delete(listener)
    }
  },
}
