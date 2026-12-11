import assert from 'node:assert/strict'
import { test } from 'node:test'

import { noteOf, summaryOf, totalLength, trackLength } from './playlistText.ts'

test('a track length pads the seconds', () => {
  assert.equal(trackLength(248), '4:08')
  assert.equal(trackLength(null), '')
})

test('a total length drops the hours under one', () => {
  assert.equal(totalLength(21540), '5 h 59 min')
  assert.equal(totalLength(2640), '44 min')
})

test('a smart summary leads with Smart and a single song is singular', () => {
  assert.equal(
    summaryOf({ isSmart: true, songCount: 1, durationSeconds: 60 }),
    'Smart · 1 track · 1 min',
  )
})

test('a smart playlist has no date', () => {
  const now = new Date('2026-12-10T12:00:00Z')
  assert.equal(noteOf({ isSmart: true, changed: '2026-11-19T10:00:00Z' }, now), 'Kept up to date')
  assert.equal(noteOf({ isSmart: false, changed: '2026-11-19T10:00:00Z' }, now), 'Updated 19 Nov')
})
