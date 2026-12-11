import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { FlowStatus, PassStatus } from '../api/passes.ts'
import { runningPass } from './passFeed.ts'

const step = (pass: string, itemsDone: number | null, itemsTotal: number | null): PassStatus => ({
  pass,
  step: 1,
  steps: 7,
  state: 'Running',
  progress: {
    pass,
    state: 'Running',
    startedUtc: null,
    finishedUtc: null,
    itemsDone,
    itemsTotal,
    estimatedRemaining: null,
    canCancel: false,
  },
})

test('nothing running shows nothing', () => {
  assert.equal(runningPass(undefined), undefined)
  assert.equal(runningPass({ steps: [], running: null }), undefined)
})

test('a running pass is a label and a fraction', () => {
  const status: FlowStatus = { steps: [], running: step('Analyze', 62, 100) }
  assert.deepEqual(runningPass(status), { label: 'Analysing audio', value: 0.62 })
})

test('a pass with no total shows no progress', () => {
  const status: FlowStatus = { steps: [], running: step('Scan', 40, null) }
  assert.equal(runningPass(status)?.value, 0)
})
