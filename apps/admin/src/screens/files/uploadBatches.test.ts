import assert from 'node:assert/strict'
import { test } from 'node:test'

import { batchName, type QueuedUpload, uploadBatches } from './uploadBatches.ts'

const file = (overrides: Partial<QueuedUpload>): QueuedUpload => ({
  key: 0,
  batch: 1,
  batchLabel: 'Fire on the Floor',
  name: 'a.flac',
  size: 100,
  folderId: 'f',
  destination: 'Uploads',
  state: 'waiting',
  fraction: 0,
  ...overrides,
})

test('a pick is named for its folder, else its file, else its count', () => {
  assert.equal(
    batchName(['Fire on the Floor/01.flac', 'Fire on the Floor/02.flac']),
    'Fire on the Floor',
  )
  assert.equal(batchName(['01.flac']), '01.flac')
  assert.equal(batchName(['01.flac', '02.flac']), '2 files')
  assert.equal(batchName([]), '')
})

test('files of one pick are one row, counting what is sent and the part of the file being sent', () => {
  const [row, ...rest] = uploadBatches([
    file({ key: 1, state: 'sent' }),
    file({ key: 2, state: 'sending', fraction: 0.5 }),
    file({ key: 3 }),
  ])
  assert.equal(rest.length, 0)
  assert.equal(row?.name, 'Fire on the Floor')
  assert.equal(row?.filesSent, 1)
  assert.equal(row?.filesTotal, 3)
  assert.equal(row?.bytesSent, 150)
  assert.equal(row?.bytesTotal, 300)
  assert.equal(row?.isSending, true)
  assert.deepEqual(row?.keys, [1, 2, 3])
})

test('picks keep the order they were made in and a waiting pick is not sending', () => {
  const rows = uploadBatches([
    file({ key: 1, batch: 1, state: 'sending' }),
    file({ key: 2, batch: 2 }),
  ])
  assert.deepEqual(
    rows.map((row) => [row.batch, row.isSending]),
    [
      [1, true],
      [2, false],
    ],
  )
})
