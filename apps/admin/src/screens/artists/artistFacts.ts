import type { ArtistFacts, ArtistLink, Relationship } from '../../api/artists.ts'

const MONTHS = [
  'January',
  'February',
  'March',
  'April',
  'May',
  'June',
  'July',
  'August',
  'September',
  'October',
  'November',
  'December',
]

const PARTIAL_DATE = /^(\d{4})(?:-(\d{2}))?(?:-(\d{2}))?$/

/** A date as MusicBrainz states it, no more precise than it was: "1977", "May 1977", "8 May 1977". */
export function partialDate(date: string | null): string | null {
  const match = date ? PARTIAL_DATE.exec(date) : null
  if (!match) return date
  const [, year, month, day] = match
  const monthName = month ? MONTHS[Number(month) - 1] : undefined
  return [day ? String(Number(day)) : undefined, monthName, year].filter(Boolean).join(' ')
}

const yearOf = (date: string | null) => (date ? date.slice(0, 4) : null)

/** The line under an artist's name: "Person · United States · born 1977". */
export function artistSubtitle(facts: ArtistFacts | null, genres: readonly string[]): string {
  if (!facts) return genres.join(', ')
  const begin = yearOf(facts.begin)
  const end = yearOf(facts.end)
  const person = facts.type === 'Person'
  const span = begin
    ? facts.ended && end
      ? `${begin}–${end}`
      : `${person ? 'born' : 'formed'} ${begin}`
    : null
  return [facts.type, facts.country ?? facts.area, span].filter(Boolean).join(' · ')
}

/** "2009–2013 · electric guitar, original", as a relationship line shows its dates and qualifiers. */
export function relationshipNote(entry: Relationship): { years: string; qualifiers: string } {
  const begin = yearOf(entry.begin)
  const end = yearOf(entry.end)
  const years = begin ? (end && end !== begin ? `${begin}–${end}` : (end ?? begin)) : (end ?? '')
  return { years, qualifiers: entry.qualifiers.join(', ') }
}

export function ratingText(rating: ArtistFacts['rating']): string | null {
  return rating ? `${rating.value.toFixed(2)} of 5 from ${rating.votes} votes` : null
}

const LINK_KIND_ORDER = [
  'Official',
  'Social',
  'Streaming',
  'Buy',
  'Databases',
  'Lyrics',
  'Concerts',
  'Images',
  'Other',
]

const SITE_NAMES: Readonly<Record<string, string>> = {
  youtube: 'YouTube',
  spotify: 'Spotify',
  apple: 'Apple Music',
  amazon: 'Amazon Music',
  tidal: 'Tidal',
  qobuz: 'Qobuz',
  deezer: 'Deezer',
  last: 'Last.fm',
  rateyourmusic: 'Rate Your Music',
  allmusic: 'AllMusic',
  imdb: 'IMDb',
  viaf: 'VIAF',
  musixmatch: 'Musixmatch',
  setlist: 'Setlist.fm',
  x: 'X',
  twitter: 'X',
  soundcloud: 'SoundCloud',
  whosampled: 'WhoSampled',
  secondhandsongs: 'SecondHandSongs',
}

/** What a link is called: the site's name, the address for the artist's own page, the file for an image. */
export function linkLabel(link: ArtistLink): string {
  let address: URL
  try {
    address = new URL(link.url)
  } catch {
    return link.url
  }
  const host = address.hostname.replace(/^www\./, '')
  if (link.kind === 'Official')
    return `${host}${address.pathname === '/' ? '' : address.pathname}`.replace(/\/$/, '')
  if (link.kind === 'Images')
    return decodeURIComponent(address.pathname.split('/').pop() ?? host).replace(/^File:/, '')
  const parts = host.split('.')
  const name = parts.length > 1 ? (parts[parts.length - 2] ?? host) : host
  return SITE_NAMES[name] ?? name.charAt(0).toUpperCase() + name.slice(1)
}

/** Links by the group the biography prints them under, in the order it prints them. */
export function linkGroups(
  links: readonly ArtistLink[],
): { kind: string; links: readonly ArtistLink[] }[] {
  return LINK_KIND_ORDER.flatMap((kind) => {
    const inKind = links.filter((link) => link.kind === kind)
    return inKind.length > 0 ? [{ kind, links: inKind }] : []
  })
}

/** A biography is stored as paragraphs separated by blank lines. */
export const paragraphsOf = (text: string): string[] =>
  text
    .split(/\n\s*\n/)
    .map((paragraph) => paragraph.trim())
    .filter(Boolean)
