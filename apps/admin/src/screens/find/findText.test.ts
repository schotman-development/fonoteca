import assert from 'node:assert/strict'
import { test } from 'node:test'

import {
  dayLabel,
  downloadState,
  formatBytes,
  formatDuration,
  formatEta,
  showTarget,
} from './findText.ts'

test('a numeric download state is named', () => {
  assert.equal(downloadState({ state: 5 }), 'Failed')
  assert.equal(downloadState({ state: 'Paused' }), 'Paused')
})

test('bytes, durations and etas read as a person says them', () => {
  assert.equal(formatBytes(256_600_000), '256.6 MB')
  assert.equal(formatDuration(567_000), '9:27')
  assert.equal(formatEta(180), '3 min left')
})

test('days are named relative to now', () => {
  const now = new Date(2026, 11, 10, 15)
  assert.equal(dayLabel(new Date(2026, 11, 10, 1), now), 'Today')
  assert.equal(dayLabel(new Date(2026, 11, 9, 23), now), 'Yesterday')
  assert.equal(dayLabel(new Date(2026, 11, 5), now), 'Saturday')
})

test('Show leads to the album, else to the folder in Files', () => {
  assert.equal(showTarget({ kind: 'Album', id: 'a1' }, undefined), '/albums/a1')
  assert.equal(showTarget({ kind: 'Folder', id: 'f 1' }, undefined), '/files/f%201')
  assert.equal(showTarget(null, 'f2'), '/files/f2')
  assert.equal(showTarget(null, undefined), '/files')
})
