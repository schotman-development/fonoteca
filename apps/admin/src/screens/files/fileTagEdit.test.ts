import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { FileRecord } from '../../api/files.ts'
import { changedFields, shownValues } from './fileTagEdit.ts'

const file = {
  title: 'Blue in Green',
  artist: 'Miles Davis',
  album: 'Kind of Blue',
  albumArtist: 'Miles Davis',
  track: 3,
  genres: ['Jazz', 'Cool Jazz'],
} as unknown as FileRecord

test('nothing changed is nothing to write', () => {
  assert.deepEqual(changedFields(file, shownValues(file)), {})
})

test('only the changed fields go, genres split on semicolons', () => {
  const draft = { ...shownValues(file), title: 'Blue In Green', genres: 'Jazz; Modal Jazz' }
  assert.deepEqual(changedFields(file, draft), {
    Title: ['Blue In Green'],
    Genre: ['Jazz', 'Modal Jazz'],
  })
})

test('an emptied field removes the tag', () => {
  assert.deepEqual(changedFields(file, { ...shownValues(file), track: '' }), { Track: [] })
})
