import { type AnyRoute, createRoute } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { PlaylistPage } from './PlaylistPage.tsx'
import { NEW_SMART_PATH, PlaylistsScreen } from './PlaylistsScreen.tsx'
import { SmartPlaylist } from './SmartPlaylist.tsx'

const playlistsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/playlists',
  component: PlaylistsScreen,
})

/** A smart playlist being written: it has a name and no file until it is saved. */
const newSmartRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: NEW_SMART_PATH,
  validateSearch: (raw: Record<string, unknown>) => ({
    name: typeof raw.name === 'string' ? raw.name : '',
  }),
  component: function NewSmart() {
    const { name } = newSmartRoute.useSearch()
    return <SmartPlaylist newName={name} />
  },
})

const playlistRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/playlists/$id',
  component: function Playlist() {
    const { id } = playlistRoute.useParams()
    return <PlaylistPage id={id} />
  },
})

/** Routes of this screen group; the shell collects them (see src/routes.ts). */
export const routes: readonly AnyRoute[] = [playlistsRoute, newSmartRoute, playlistRoute]
