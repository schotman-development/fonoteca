import { createRoute, useNavigate } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { ArtistScreen, type ArtistTab } from './ArtistScreen.tsx'
import { ArtistsScreen } from './ArtistsScreen.tsx'
import { ComposerScreen } from './ComposerScreen.tsx'
import { ComposersScreen } from './ComposersScreen.tsx'
import { ARTIST_SHOWS, COMPOSER_SHOWS, type ListSearch, parseListSearch } from './listSearch.ts'

const artistsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/artists',
  validateSearch: (raw: Record<string, unknown>) => parseListSearch(raw, ARTIST_SHOWS),
  component: function Artists() {
    const search = artistsRoute.useSearch()
    const navigate = useNavigate({ from: '/artists' })
    return (
      <ArtistsScreen
        search={search}
        onSearch={(next: ListSearch) =>
          void navigate({ search: parseListSearch(next, ARTIST_SHOWS), replace: true })
        }
      />
    )
  },
})

const artistRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/artists/$artistId',
  validateSearch: (raw: Record<string, unknown>): { tab?: 'biography' } =>
    raw.tab === 'biography' ? { tab: 'biography' } : {},
  component: function Artist() {
    const { artistId } = artistRoute.useParams()
    const { tab } = artistRoute.useSearch()
    const navigate = useNavigate({ from: '/artists/$artistId' })
    const current: ArtistTab = tab ?? 'albums'
    return (
      <ArtistScreen
        id={artistId}
        tab={current}
        onTab={(next) =>
          void navigate({ search: next === 'albums' ? {} : { tab: next }, replace: true })
        }
      />
    )
  },
})

const composersRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/composers',
  validateSearch: (raw: Record<string, unknown>) => parseListSearch(raw, COMPOSER_SHOWS),
  component: function Composers() {
    const search = composersRoute.useSearch()
    const navigate = useNavigate({ from: '/composers' })
    return (
      <ComposersScreen
        search={search}
        onSearch={(next: ListSearch) =>
          void navigate({ search: parseListSearch(next, COMPOSER_SHOWS), replace: true })
        }
      />
    )
  },
})

const composerRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/composers/$composerId',
  component: function Composer() {
    return <ComposerScreen id={composerRoute.useParams().composerId} />
  },
})

export const routes = [artistsRoute, artistRoute, composersRoute, composerRoute]
