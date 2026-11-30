/**
 * The pure half of the acquisition screen.
 *
 * `node --test` with Node's own type stripping, matching `seating.ts` — no
 * runner dependency, and nothing here imports React, a stylesheet or the API
 * client at runtime.
 *
 * Most of it is the readiness rule. Qobuz has three settings that fail in three
 * different places, and the middle failure is the one that costs somebody an
 * evening: an instance with an app id and a token searches perfectly and cannot
 * download a thing, because signing needs a secret nothing else touches.
 */

import assert from 'node:assert/strict'
import { test } from 'node:test'

import {
  downloadSummary,
  duration,
  fileSize,
  filingSummary,
  isActive,
  jobLine,
  qualityLabel,
  readiness,
  unwantedRows,
} from './acquire.ts'

const READY = {
  id: 'qobuz',
  name: 'Qobuz',
  version: '1',
  describesAlbums: true,
  configured: true,
  canDownload: true,
}

test('a provider that can do everything says it is ready', () => {
  assert.equal(readiness(READY).kind, 'ready')
})

test('a provider that did not answer says why, and names the settings that point at it', () => {
  const state = readiness({ ...READY, problem: 'Qobuz could not be reached' })

  assert.equal(state.kind, 'unreachable')
  assert.match(state.detail, /could not be reached/)
  assert.deepEqual(state.settings, [
    'Fonoteca__Acquisition__Providers__qobuz__Url',
    'Fonoteca__Acquisition__Providers__qobuz__Token',
  ])
})

test('a running provider with no credentials is not mistaken for an unreachable one', () => {
  assert.equal(readiness({ ...READY, configured: false, canDownload: false }).kind, 'unconfigured')
})

test('a missing signing secret leaves search working and says so', () => {
  // The trap. `configured` is true, the screen works, and the failure waits
  // until somebody presses Download.
  const state = readiness({ ...READY, canDownload: false })

  assert.equal(state.kind, 'browse-only')
  assert.match(state.detail, /Searching works/)
})

test('quality is reported from what was claimed, and is absent when nothing was', () => {
  const lossless = { lossless: true }

  assert.equal(qualityLabel({ ...lossless, bitDepth: 24, sampleRateHz: 96_000 }), '24-bit / 96 kHz')
  assert.equal(qualityLabel({ ...lossless, bitDepth: 16, sampleRateHz: 44_100 }), '16-bit / 44.1 kHz')
  assert.equal(qualityLabel(lossless), 'Lossless')
  assert.equal(qualityLabel({ lossless: false, codec: 'opus', bitrateKbps: 160 }), 'OPUS 160 kbps')
  assert.equal(qualityLabel({ lossless: false }), 'Lossy')
  assert.equal(qualityLabel(null), null)
})

test('a download that has not finished says what it is doing', () => {
  assert.equal(isActive({ state: 'Preparing' }), true)
  assert.equal(isActive({ state: 'Done' }), false)
  assert.equal(jobLine({ state: 'Preparing', progress: 0.426, message: null }), '43%')
  assert.equal(jobLine({ state: 'Importing', progress: 1, message: 'Waiting for the library to be free.' }), 'Waiting for the library to be free.')
  assert.equal(jobLine({ state: 'Done', progress: 1, message: null }), null)
})

test('durations are minutes and padded seconds', () => {
  assert.equal(duration(222), '3:42')
  assert.equal(duration(5), '0:05')
  assert.equal(duration(3600), '60:00')
  assert.equal(duration(null), null)
  assert.equal(duration(-1), null)
})

test('sizes climb units and stay at one decimal', () => {
  assert.equal(fileSize(512), '512 B')
  assert.equal(fileSize(1_500), '1.5 kB')
  assert.equal(fileSize(48_300_000), '48.3 MB')
  assert.equal(fileSize(null), null)
})

test('the summary counts skips and failures rather than hiding them in a total', () => {
  // Twelve tracks where eleven were already on disk is not "12 downloaded",
  // and an album Qobuz lists as fourteen is not complete at twelve.
  const summary = downloadSummary({
    downloaded: 1,
    trackCount: 14,
    tracks: [
      { outcome: 'Downloaded' },
      ...Array.from({ length: 11 }, () => ({ outcome: 'Skipped' as const })),
      { outcome: 'Failed' },
      { outcome: 'Failed' },
    ],
  })

  assert.equal(summary, '1 of 14 downloaded, 11 skipped, 2 failed')
})

test('a clean album says only what it did', () => {
  assert.equal(
    downloadSummary({
      downloaded: 2,
      trackCount: 2,
      tracks: [{ outcome: 'Downloaded' }, { outcome: 'Downloaded' }],
    }),
    '2 of 2 downloaded',
  )
})

test('not wanting a folded record changes every shop product it stands for', () => {
  const record = {
    releaseGroupId: 'hires',
    also: ['cd'],
    title: 'Live At The Blue Note',
    artist: 'Samara Joy',
    query: 'Samara Joy Live At The Blue Note',
    secondaryTypes: [],
    source: 'qobuz',
  } as never

  assert.deepEqual(unwantedRows(record), ['hires', 'cd'])
})

test('a record that folds nothing changes only itself', () => {
  const record = {
    releaseGroupId: 'only',
    title: 'Record',
    artist: 'Artist',
    query: 'Artist Record',
    secondaryTypes: [],
  } as never

  assert.deepEqual(unwantedRows(record), ['only'])
})

test('a filed download says how many files and whether their tags were written', () => {
  const filed = { filed: 2, kept: 0, tagsWritten: 2, tagsNotWritten: 0, why: null }

  assert.equal(filingSummary(filed), 'Filed in the catalogue: 2 files. Tags written to 2.')
  assert.equal(
    filingSummary({ ...filed, tagsWritten: 1, tagsNotWritten: 1, kept: 1 }),
    'Filed in the catalogue: 2 files. 1 kept as it was. Tags written to 1, not to 1 — the log says why.',
  )
  assert.equal(
    filingSummary({
      ...filed,
      tagsWritten: 0,
      why: 'File writing is off, so the tags were not written.',
    }),
    'Filed in the catalogue: 2 files. File writing is off, so the tags were not written.',
  )
  assert.equal(
    filingSummary({
      ...filed,
      filed: 0,
      why: 'MusicBrainz knows the album this replaced, so the passes will file it.',
    }),
    'MusicBrainz knows the album this replaced, so the passes will file it.',
  )
})
