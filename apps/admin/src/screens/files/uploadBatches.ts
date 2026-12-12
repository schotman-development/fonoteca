export type QueuedUpload = {
  readonly key: number
  readonly batch: number
  /** What the whole pick goes by, the same on every file of it. */
  readonly batchLabel: string
  readonly name: string
  readonly size: number
  readonly folderId: string
  /** The folder's name, for "Into …". */
  readonly destination: string
  readonly state: 'waiting' | 'sending' | 'sent'
  /** 0 to 1, while sending. */
  readonly fraction: number
}

/** What one pick of files looks like on the Downloads screen: a row per pick, not per file. */
export type UploadBatch = {
  readonly batch: number
  readonly name: string
  readonly destination: string
  readonly filesSent: number
  readonly filesTotal: number
  readonly bytesSent: number
  readonly bytesTotal: number
  readonly isSending: boolean
  readonly keys: readonly number[]
}

/** The name a pick goes by: its folder where the browser gave one, else the file, else a count. */
export function batchName(paths: readonly string[]): string {
  const [first] = paths
  if (first === undefined) return ''
  const folder = first.includes('/') ? first.slice(0, first.indexOf('/')) : ''
  if (folder !== '') return folder
  return paths.length === 1 ? first : `${paths.length} files`
}

/** Batches in the order they were picked; a file being sent counts by the fraction sent. */
export function uploadBatches(queue: readonly QueuedUpload[]): UploadBatch[] {
  const batches = new Map<number, UploadBatch>()
  for (const each of queue) {
    const before = batches.get(each.batch)
    const sent = each.state === 'sent' ? each.size : each.size * each.fraction
    batches.set(each.batch, {
      batch: each.batch,
      name: each.batchLabel,
      destination: each.destination,
      filesSent: (before?.filesSent ?? 0) + (each.state === 'sent' ? 1 : 0),
      filesTotal: (before?.filesTotal ?? 0) + 1,
      bytesSent: (before?.bytesSent ?? 0) + sent,
      bytesTotal: (before?.bytesTotal ?? 0) + each.size,
      isSending: (before?.isSending ?? false) || each.state === 'sending',
      keys: [...(before?.keys ?? []), each.key],
    })
  }
  return [...batches.values()]
}
