import type { FlowStatus } from '../api/passes.ts'

const RUNNING_LABELS: Readonly<Record<string, string>> = {
  Scan: 'Scanning the library',
  Identify: 'Identifying songs',
  Enrich: 'Enriching the catalogue',
  Attribute: 'Attributing albums',
  Probe: 'Checking files',
  Analyze: 'Analysing audio',
  'Write tags': 'Writing tags',
}

/** What the sidebar's Passes widget shows: the pass running now, or undefined when none is. */
export function runningPass(
  status: FlowStatus | undefined,
): { label: string; value: number } | undefined {
  const running = status?.running
  if (!running) return undefined
  const { itemsDone, itemsTotal } = running.progress ?? {}
  // ponytail: a pass that cannot say its total (the scan) shows 0%; show an indeterminate bar if that reads badly.
  const value = itemsDone != null && itemsTotal ? itemsDone / itemsTotal : 0
  return { label: RUNNING_LABELS[running.pass] ?? running.pass, value }
}
