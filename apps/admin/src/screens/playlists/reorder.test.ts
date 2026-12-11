import assert from 'node:assert/strict'
import { test } from 'node:test'

import { moved } from './reorder.ts'

test('moving a line down puts it where the target was', () => {
  assert.deepEqual(moved(4, 0, 2), [1, 2, 0, 3])
})

test('moving a line up puts it before the target', () => {
  assert.deepEqual(moved(4, 3, 1), [0, 3, 1, 2])
})
