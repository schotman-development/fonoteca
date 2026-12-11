import assert from 'node:assert/strict'
import { test } from 'node:test'

import { emptyRules, isComplete, normalised, sameRules, withoutIncomplete } from './smartEdit.ts'

test('a condition without a value is incomplete and is left out of a run', () => {
  const rules = {
    ...emptyRules(1),
    where: {
      match: 'All' as const,
      conditions: [
        { field: 'genre', operator: 'isAnyOf', values: ['Jazz'] },
        { field: 'year', operator: 'is', values: [] },
      ],
      groups: [],
    },
  }
  assert.equal(isComplete(rules.where.conditions[1] as never), false)
  assert.equal(withoutIncomplete(rules).where.conditions.length, 1)
})

test('a match the server spelled in lower case reads as the same match', () => {
  const rules = emptyRules(1)
  const lower = { ...rules, where: { ...rules.where, match: 'any' as never } }
  assert.equal(normalised(lower).where.match, 'Any')
  assert.equal(sameRules(rules, normalised(rules)), true)
})
