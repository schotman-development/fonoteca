import assert from 'node:assert/strict'
import { test } from 'node:test'

import { isThemeSetting } from './theme.ts'

test('only the three theme states are settings', () => {
  assert.ok(['light', 'dark', 'system'].every(isThemeSetting))
  assert.equal(isThemeSetting('auto'), false)
  assert.equal(isThemeSetting(null), false)
})
