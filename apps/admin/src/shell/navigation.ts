import type { IconName } from '@fonoteca/ui-next'

export type Destination = {
  readonly path: string
  readonly label: string
  readonly icon: IconName
}

/**
 * The one list of sections, read by the sidebar and the command palette, so a
 * new screen cannot reach one and miss the other.
 */
export const DESTINATIONS = {
  home: { path: '/', label: 'Home', icon: 'home' },
  artists: { path: '/artists', label: 'Artists', icon: 'artist' },
  composers: { path: '/composers', label: 'Composers', icon: 'composer' },
  albums: { path: '/albums', label: 'Albums', icon: 'album' },
  works: { path: '/works', label: 'Works', icon: 'work' },
  playlists: { path: '/playlists', label: 'Playlists', icon: 'playlist' },
  files: { path: '/files', label: 'Files', icon: 'folder' },
  wanted: { path: '/wanted', label: 'Wanted', icon: 'cart' },
  downloads: { path: '/downloads', label: 'Downloads', icon: 'download' },
  needsYou: { path: '/needs-you', label: 'Needs you', icon: 'inbox' },
  settings: { path: '/settings', label: 'Settings', icon: 'settings' },
  activity: { path: '/activity', label: 'Activity', icon: 'activity' },
  find: { path: '/find', label: 'Find', icon: 'search' },
} as const satisfies Record<string, Destination>

const D = DESTINATIONS

export const SIDEBAR_GROUPS: readonly (readonly Destination[])[] = [
  [D.home],
  [D.artists, D.composers, D.albums, D.works, D.playlists],
  [D.files, D.wanted, D.downloads],
]

export const SIDEBAR_FOOTER: readonly Destination[] = [D.needsYou, D.settings]

/** A path is current on itself and under it; the home path only on itself. */
export function isCurrent(destination: string, pathname: string): boolean {
  return destination === '/'
    ? pathname === '/'
    : pathname === destination || pathname.startsWith(`${destination}/`)
}
