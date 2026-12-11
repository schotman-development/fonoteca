import { type AnyRoute, createRoute } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { FilesScreen } from './FilesScreen.tsx'
import { accountsRoutes } from './settings/routes.tsx'

const rootsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/files',
  component: () => <FilesScreen folderId={null} />,
})

const folderRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/files/$folderId',
  component: function Folder() {
    return <FilesScreen folderId={folderRoute.useParams().folderId} />
  },
})

/** Routes of this screen group; the shell collects them (see src/routes.ts). */
export const routes: readonly AnyRoute[] = [rootsRoute, folderRoute, ...accountsRoutes]
