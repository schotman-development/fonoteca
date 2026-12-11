import type { AlbumHealth, AlbumSort, AlbumStatus } from '../../api/albums.ts'

/** What the Albums list keeps in the address, so Back lands on the list as it was left. */
export type AlbumsSearch = {
  readonly q?: string | undefined
  readonly sort?: AlbumSort | undefined
  readonly status?: AlbumStatus | undefined
  readonly health?: AlbumHealth | undefined
}

export const SORTS: readonly { readonly value: AlbumSort; readonly label: string }[] = [
  { value: 'RecentlyAdded', label: 'Recently added' },
  { value: 'Name', label: 'Title' },
  { value: 'Artist', label: 'Artist' },
  { value: 'Year', label: 'Year' },
]

export const STATUSES: readonly { readonly value: AlbumStatus; readonly label: string }[] = [
  { value: 'Unidentified', label: 'Unidentified' },
  { value: 'Duplicate', label: 'Duplicate' },
  { value: 'Upgrade', label: 'Upgrade' },
]

export const HEALTHS: readonly { readonly value: AlbumHealth; readonly label: string }[] = [
  { value: 'NoMusicBrainz', label: 'Not on MusicBrainz' },
  { value: 'Incomplete', label: 'No genre or label' },
  { value: 'NoCover', label: 'No cover' },
]

const oneOf = <T extends string>(options: readonly { readonly value: T }[], raw: unknown) =>
  options.find((option) => option.value === raw)?.value

/** An address is typed by hand: anything that is not one of the known values is dropped. */
export function validateAlbumsSearch(raw: Record<string, unknown>): AlbumsSearch {
  const q = typeof raw.q === 'string' && raw.q !== '' ? raw.q : undefined
  const sort = oneOf(SORTS, raw.sort)
  const status = oneOf(STATUSES, raw.status)
  const health = oneOf(HEALTHS, raw.health)
  return {
    ...(q === undefined ? {} : { q }),
    ...(sort === undefined || sort === 'RecentlyAdded' ? {} : { sort }),
    ...(status === undefined ? {} : { status }),
    ...(health === undefined ? {} : { health }),
  }
}
