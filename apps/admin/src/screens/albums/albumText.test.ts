import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { CreditGroup, HistoryEntry } from '../../api/albums.ts'
import {
  clockText,
  dateText,
  durationSeconds,
  groupHeading,
  planSummary,
  splitValues,
  undoableFrom,
} from './albumText.ts'

test('a .NET duration reads as seconds and as a clock', () => {
  assert.equal(durationSeconds('00:09:27'), 567)
  assert.equal(durationSeconds('1.02:03:04'), 93_784)
  assert.equal(clockText(567), '9:27')
  assert.equal(clockText(4565), '1:16:05')
})

test('a partial date stays as partial as it was stated', () => {
  assert.equal(dateText({ year: 2022, month: null, day: null }), '2022')
  assert.equal(dateText({ year: 1959, month: 8, day: 17 }), '1959-08-17')
  assert.equal(dateText(null), '')
})

test('list values split on semicolons and drop blanks', () => {
  assert.deepEqual(splitValues('Jazz; Cool Jazz;; '), ['Jazz', 'Cool Jazz'])
})

const song = (track: number | null) => ({ id: `s${track}`, title: `T${track}`, disc: null, track })

test('a group is named by its track numbers', () => {
  const group = (...tracks: (number | null)[]): CreditGroup => ({
    songs: tracks.map(song),
    credits: [],
  })
  assert.equal(groupHeading(group(6)), 'Track 6')
  assert.equal(groupHeading(group(7, 8)), 'Tracks 7 and 8')
  assert.equal(groupHeading(group(1, 2, 3, 4, 5)), 'Tracks 1 to 5')
  assert.equal(groupHeading(group(null)), 'Tnull')
})

const entry = (id: number, isUndone = false, isDryRun = false): HistoryEntry => ({
  id,
  atUtc: '2026-12-10T10:00:00Z',
  kind: 'TagsWritten',
  sentence: '',
  by: 'chris',
  isDryRun,
  isUndone,
})

test('stepping back counts the entry and the newer ones still standing', () => {
  const history = [entry(4, false, true), entry(3), entry(2, true), entry(1)]
  assert.deepEqual(
    undoableFrom(history, history[3] as HistoryEntry).map((each) => each.id),
    [3, 1],
  )
})

test('a plan is summed by field', () => {
  const change = { field: 'Genre' as const, from: [], to: ['Jazz'] }
  const plan = {
    files: [
      { songId: 'a', path: 'a', changes: [change] },
      { songId: 'b', path: 'b', changes: [change] },
    ],
    unreadable: [],
  }
  assert.equal(planSummary(plan), 'Genres on 2 files')
})
