import assert from 'node:assert/strict'
import { test } from 'node:test'

import { ARTIST_SHOWS, counted, lifeSpan, parseListSearch, serverNames } from './listSearch.ts'

test('defaults are left out of the address', () => {
  assert.deepEqual(parseListSearch({ show: 'all', sort: 'name', q: '' }, ARTIST_SHOWS), {})
})

test('an unknown scope is ignored', () => {
  assert.deepEqual(parseListSearch({ show: 'nobody' }, ARTIST_SHOWS), {})
  assert.deepEqual(parseListSearch({ show: 'album-artists', sort: 'albums' }, ARTIST_SHOWS), {
    show: 'album-artists',
    sort: 'albums',
  })
})

test('the server is told its own names', () => {
  assert.deepEqual(serverNames({ show: 'album-artists', sort: 'albums' }, ARTIST_SHOWS), {
    show: 'AlbumArtists',
    sort: 'MostAlbums',
  })
  assert.deepEqual(serverNames({}, ARTIST_SHOWS), { show: 'All', sort: 'Name' })
})

test('counts and life spans read as the design does', () => {
  assert.equal(counted(1, 'album'), '1 album')
  assert.equal(counted(41, 'work'), '41 works')
  assert.equal(lifeSpan(1685, 1750), '1685–1750')
  assert.equal(lifeSpan(1932, null), 'born 1932')
  assert.equal(lifeSpan(null, null), '')
})
