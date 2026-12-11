import assert from 'node:assert/strict'
import { test } from 'node:test'

import type { ArtistFacts } from '../../api/artists.ts'
import {
  artistSubtitle,
  linkLabel,
  paragraphsOf,
  partialDate,
  relationshipNote,
} from './artistFacts.ts'

const person = {
  type: 'Person',
  country: 'United States',
  area: null,
  begin: '1977-05-08',
  end: null,
  ended: false,
} as ArtistFacts

test('a date is never more precise than stated', () => {
  assert.equal(partialDate('1977'), '1977')
  assert.equal(partialDate('1977-05'), 'May 1977')
  assert.equal(partialDate('1977-05-08'), '8 May 1977')
  assert.equal(partialDate(null), null)
})

test('the subtitle reads type, country and years', () => {
  assert.equal(artistSubtitle(person, []), 'Person · United States · born 1977')
  assert.equal(
    artistSubtitle({ ...person, type: 'Group', ended: true, end: '1990' }, []),
    'Group · United States · 1977–1990',
  )
  assert.equal(artistSubtitle(null, ['Blues', 'Rock']), 'Blues, Rock')
})

test('a relationship names its years and qualifiers', () => {
  const entry = {
    name: 'x',
    targetKind: 'Artist',
    id: '1',
    begin: '2009',
    end: '2013',
    qualifiers: ['electric guitar', 'original'],
  }
  assert.deepEqual(relationshipNote(entry), {
    years: '2009–2013',
    qualifiers: 'electric guitar, original',
  })
  assert.deepEqual(relationshipNote({ ...entry, begin: null, end: null, qualifiers: [] }), {
    years: '',
    qualifiers: '',
  })
})

test('a link is named by its site, or its address where it is the artist’s own', () => {
  const link = (kind: string, url: string) => ({ kind, type: '', url, ended: false })
  assert.equal(linkLabel(link('Streaming', 'https://open.spotify.com/artist/1')), 'Spotify')
  assert.equal(linkLabel(link('Official', 'https://www.jbonamassa.com/')), 'jbonamassa.com')
  assert.equal(
    linkLabel(link('Images', 'https://commons.wikimedia.org/wiki/File:Joe.jpg')),
    'Joe.jpg',
  )
})

test('paragraphs split on blank lines', () => {
  assert.deepEqual(paragraphsOf('a\n\n b \n\n\nc'), ['a', 'b', 'c'])
})
