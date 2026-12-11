import { request } from './http.ts'

export type PassState = 'NotAvailable' | 'Idle' | 'Running' | 'Finished'

export type JobProgress = {
  readonly pass: string
  readonly state: 'Idle' | 'Running' | 'Finished'
  readonly startedUtc: string | null
  readonly finishedUtc: string | null
  readonly itemsDone: number | null
  readonly itemsTotal: number | null
  readonly estimatedRemaining: string | null
  readonly canCancel: boolean
}

export type PassStatus = {
  readonly pass: string
  readonly step: number
  readonly steps: number
  readonly state: PassState
  readonly progress: JobProgress | null
}

/** The seven-step flow; `running` is the first step under way. */
export type FlowStatus = {
  readonly steps: readonly PassStatus[]
  readonly running: PassStatus | null
}

export type FlowView = {
  readonly status: FlowStatus
  readonly isFlowRunning: boolean
  readonly lastFullRunFinishedUtc: string | null
  readonly fileWritesAllowed: boolean
  readonly runsAfterScan: boolean
}

export const passes = {
  feed: () => request<FlowStatus>('GET', '/api/passes'),
  flow: () => request<FlowView>('GET', '/api/passes/flow'),
  /** Administrator only; no `pass` runs the whole flow. */
  startFlow: (pass?: string) => request<void>('POST', '/api/passes/flow', { pass: pass ?? null }),
}
