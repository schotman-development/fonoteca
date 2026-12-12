import assert from 'node:assert/strict'
import { test } from 'node:test'

import { creditLines } from './workCredits.ts'

test('credits of one role share a line, lyricists apart from composers', () => {
  assert.deepEqual(
    creditLines([
      { role: 'Composer', name: 'Randy Newman' },
      { role: 'Lyricist', name: 'Paul Williams' },
      { role: 'Composer', name: 'Lee Morgan' },
    ]),
    [
      { role: 'Composer', names: 'Randy Newman, Lee Morgan' },
      { role: 'Lyricist', names: 'Paul Williams' },
    ],
  )
  assert.deepEqual(creditLines([]), [])
})
