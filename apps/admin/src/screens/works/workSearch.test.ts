import assert from 'node:assert/strict'
import { test } from 'node:test'

import { parseWorkSearch, recordingsText, serverSort } from './workSearch.ts'

test('the defaults stay out of the address', () => {
  assert.deepEqual(parseWorkSearch({ q: '', sort: 'title' }), {})
  assert.deepEqual(parseWorkSearch({ q: 'misty', sort: 'recordings', other: 1 }), {
    q: 'misty',
    sort: 'recordings',
  })
  assert.equal(serverSort({ sort: 'recordings' }), 'MostRecordings')
  assert.equal(serverSort({}), 'Title')
})

test('one recording is singular', () => {
  assert.equal(recordingsText(1), '1 recording')
  assert.equal(recordingsText(1234), '1,234 recordings')
})
