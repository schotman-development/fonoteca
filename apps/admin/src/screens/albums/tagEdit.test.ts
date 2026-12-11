import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { AlbumTags } from '../../api/albums.ts'
import { buildEdit } from './tagEdit.ts'

const tags: AlbumTags = {
  title: 'Kind of Blue',
  albumArtist: 'Miles Davis',
  sortName: null,
  types: ['Album'],
  released: { year: 2022, month: 1, day: 1 },
  originalDate: null,
  labels: ['Jazz Images'],
  genres: ['Jazz', 'Cool Jazz'],
  musicBrainzReleaseId: null,
  folder: null,
}
const files = [{ id: 'a', title: 'So What' }]

test('nothing typed is no edit', () => {
  assert.equal(buildEdit(tags, {}, files, {}), undefined)
})

test('a field typed back to what the files say is no edit', () => {
  assert.equal(buildEdit(tags, { genres: 'Jazz; Cool Jazz' }, files, {}), undefined)
})

test('genres go as several values and a file title as that file only', () => {
  assert.deepEqual(buildEdit(tags, { genres: 'Jazz; Modal Jazz' }, files, { a: 'So What?' }), {
    album: { Genre: ['Jazz', 'Modal Jazz'] },
    files: { a: { Title: ['So What?'] } },
  })
})

test('a blank title is never sent, a blank label removes the field', () => {
  assert.deepEqual(buildEdit(tags, { title: ' ', label: '' }, files, { a: '' }), {
    album: { Label: [] },
    files: {},
  })
})
