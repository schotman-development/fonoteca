import { type AnyRoute, createRoute } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { ALBUM_TABS, AlbumPage, type AlbumTab } from './AlbumPage.tsx'
import { AlbumsPage } from './AlbumsPage.tsx'
import { validateAlbumsSearch } from './albumsSearch.ts'

const albumsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/albums',
  validateSearch: validateAlbumsSearch,
  component: AlbumsPage,
})

const albumRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/albums/$id',
  validateSearch: (raw: Record<string, unknown>): { tab?: AlbumTab } => {
    const tab = ALBUM_TABS.find((each) => each.value === raw.tab)?.value
    return tab === undefined || tab === 'tracks' ? {} : { tab }
  },
  component: AlbumPage,
})

/** Routes of this screen group; the shell collects them (see src/routes.ts). */
export const routes: readonly AnyRoute[] = [albumsRoute, albumRoute]
