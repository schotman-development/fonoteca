import { createRoute } from '@tanstack/react-router'

import type { SearchKind } from '../../api/find.ts'
import { rootRoute } from '../../rootRoute.ts'
import { ActivityScreen } from './ActivityScreen.tsx'
import { DownloadsScreen } from './DownloadsScreen.tsx'
import { SearchScreen } from './SearchScreen.tsx'
import { type WantedReasonFilter, WantedScreen } from './WantedScreen.tsx'

const KINDS: readonly SearchKind[] = ['Artist', 'Album', 'Song', 'Work']
const REASONS: readonly WantedReasonFilter[] = ['Upgrade', 'NotHeld']

const text = (value: unknown) => (typeof value === 'string' && value !== '' ? value : undefined)

const searchRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/search',
  validateSearch: (search: Record<string, unknown>) => ({
    q: text(search.q) ?? '',
    kind: KINDS.find((kind) => kind === search.kind),
  }),
  component: function Search() {
    const { q, kind } = searchRoute.useSearch()
    return <SearchScreen q={q} kind={kind} />
  },
})

const wantedRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/wanted',
  validateSearch: (search: Record<string, unknown>) => ({
    reason: REASONS.find((reason) => reason === search.reason),
    open: text(search.open),
  }),
  component: function Wanted() {
    const { reason, open } = wantedRoute.useSearch()
    return <WantedScreen reason={reason} open={open} />
  },
})

const downloadsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/downloads',
  component: DownloadsScreen,
})

const activityRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/activity',
  component: ActivityScreen,
})

export const routes = [searchRoute, wantedRoute, downloadsRoute, activityRoute]
