import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { FileRecord, FolderPage } from '../../api/files.ts'
import { parentHref, qualityLine, sizeText, trailOf } from './filesText.ts'

test('sizes use the units of a disk', () => {
  assert.equal(sizeText(68_100_000), '68.1 MB')
  assert.equal(sizeText(289_000), '289 KB')
  assert.equal(sizeText(12), '12 B')
  assert.equal(sizeText(null), '')
})

const page = (overrides: Partial<FolderPage>): FolderPage => ({
  id: 'k',
  name: 'Kind of Blue (1959)',
  path: null,
  crumbs: [{ id: 'm', name: 'Miles Davis' }],
  isOnDisk: true,
  entries: [],
  ...overrides,
})

test('the trail runs from the roots down to the open folder', () => {
  assert.deepEqual(
    trailOf(page({})).map((item) => item.label),
    ['Fonoteca', 'Files', 'Miles Davis', 'Kind of Blue (1959)'],
  )
  assert.deepEqual(
    trailOf(page({ id: null, crumbs: [] })).map((item) => item.label),
    ['Fonoteca', 'Files'],
  )
})

test('after a folder goes, the folder above it opens, else the roots', () => {
  assert.equal(parentHref(page({})), '/files/m')
  assert.equal(parentHref(page({ crumbs: [] })), '/files')
})

test('the quality line names format, depth and rate', () => {
  const file = {
    format: 'flac',
    bitDepth: 16,
    samplingRate: 44100,
    size: 34_400_000,
  } as unknown as FileRecord
  assert.equal(qualityLine(file), 'FLAC 16/44.1 · 34.4 MB')
  assert.equal(qualityLine({ ...file, bitDepth: null, samplingRate: null }), 'FLAC · 34.4 MB')
})
