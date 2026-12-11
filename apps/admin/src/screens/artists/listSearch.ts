/** Scope, sort and filter of a people list live in the address, so Back lands on the list as it was left. */
export type ListSearch = { readonly q?: string; readonly show?: string; readonly sort?: string }

export const ARTIST_SHOWS = [
  { value: 'all', label: 'All', server: 'All' },
  { value: 'following', label: 'Following', server: 'Following' },
  { value: 'album-artists', label: 'Album artists', server: 'AlbumArtists' },
] as const

export const COMPOSER_SHOWS = [
  { value: 'all', label: 'All', server: 'All' },
  { value: 'following', label: 'Following', server: 'Following' },
] as const

export const SORTS = [
  { value: 'name', label: 'Name', server: 'Name' },
  { value: 'albums', label: 'Most albums', server: 'MostAlbums' },
] as const

type Choice = { readonly value: string; readonly server: string }

export function parseListSearch(
  raw: Record<string, unknown>,
  shows: readonly Choice[],
): ListSearch {
  const q = typeof raw.q === 'string' && raw.q !== '' ? raw.q : undefined
  const show = shows.find((choice) => choice.value === raw.show && choice.value !== 'all')
  const sort = SORTS.find((choice) => choice.value === raw.sort && choice.value !== 'name')
  return {
    ...(q ? { q } : {}),
    ...(show ? { show: show.value } : {}),
    ...(sort ? { sort: sort.value } : {}),
  }
}

/** The server's name for what the address says, with the defaults the address leaves out. */
export function serverNames<S extends Choice>(search: ListSearch, shows: readonly S[]) {
  return {
    show: shows.find((choice) => choice.value === search.show)?.server ?? 'All',
    sort: SORTS.find((choice) => choice.value === search.sort)?.server ?? 'Name',
  }
}

/** "1 album", "2 albums". */
export function counted(count: number, singular: string): string {
  return `${count.toLocaleString('en')} ${singular}${count === 1 ? '' : 's'}`
}

/** "1685–1750", "born 1932", or nothing where neither year is known. */
export function lifeSpan(born: number | null, died: number | null): string {
  if (born !== null && died !== null) return `${born}–${died}`
  if (born !== null) return `born ${born}`
  if (died !== null) return `died ${died}`
  return ''
}
