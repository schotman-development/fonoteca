import assert from 'node:assert/strict'
import { test } from 'node:test'

import { byDay, clock, needsYouSentence, secondsOf, spoken } from './format.ts'

test('a TimeSpan reads in seconds, days included', () => {
  assert.equal(secondsOf('00:04:28'), 268)
  assert.equal(secondsOf('1.02:00:00'), 93_600)
  assert.equal(secondsOf(null), 0)
})

test('a song shows minutes, a folder spoken hours', () => {
  assert.equal(clock('00:06:59'), '6:59')
  assert.equal(clock('01:02:03'), '1:02:03')
  assert.equal(spoken('01:11:20'), '1 h 11 min')
})

test('the sentence lists what waits and leaves out what does not', () => {
  assert.equal(
    needsYouSentence({ Unidentified: 14, Duplicates: 4, Incomplete: 0, Upgrades: 0, Damaged: 1 }),
    '19 questions wait: 14 unidentified folders, 4 duplicates and 1 damaged file.',
  )
  assert.equal(needsYouSentence({ Unidentified: 0 }), 'Nothing waits for you.')
})

test('days group in runs', () => {
  const groups = byDay([{ date: 'a' }, { date: 'a' }, { date: 'b' }])
  assert.deepEqual(
    groups.map((group) => group.items.length),
    [2, 1],
  )
})
