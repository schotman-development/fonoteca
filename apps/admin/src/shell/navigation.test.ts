import assert from 'node:assert/strict'
import { test } from 'node:test'

import { isCurrent } from './navigation.ts'

test('home is current only on itself', () => {
  assert.equal(isCurrent('/', '/'), true)
  assert.equal(isCurrent('/', '/albums'), false)
})

test('a section is current under it but not on a sibling that shares its prefix', () => {
  assert.equal(isCurrent('/albums', '/albums/42'), true)
  assert.equal(isCurrent('/albums', '/albums-wanted'), false)
})
