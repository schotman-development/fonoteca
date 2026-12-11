import { type AnyRoute, createRouter } from '@tanstack/react-router'

import { rootRoute } from './rootRoute.ts'

type RouteModule = { readonly routes: readonly AnyRoute[] }

/**
 * Every `src/screens/<group>/routes.tsx` exports `routes`; they are gathered
 * here so a group is added by creating its folder and never by editing a
 * shared file.
 */
const groups = import.meta.glob<RouteModule>('./screens/*/routes.tsx', { eager: true })

export const router = createRouter({
  routeTree: rootRoute.addChildren(Object.values(groups).flatMap((group) => group.routes)),
})

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
