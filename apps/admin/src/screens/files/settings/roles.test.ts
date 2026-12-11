import assert from 'node:assert/strict'
import { test } from 'node:test'

import { adminCount, withRole } from './roles.ts'

test('switching a role keeps the ones the form has no box for', () => {
  assert.deepEqual(withRole(['stream', 'comment'], 'upload', true), ['stream', 'comment', 'upload'])
  assert.deepEqual(withRole(['stream', 'comment'], 'stream', false), ['comment'])
})

test('administrators are counted', () => {
  assert.equal(adminCount([{ roles: ['admin'] }, { roles: ['stream'] }]), 1)
})
