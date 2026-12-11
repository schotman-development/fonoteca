import { createRoute, useNavigate } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { WorkScreen } from './WorkScreen.tsx'
import { WorksScreen } from './WorksScreen.tsx'
import { parseWorkSearch, type WorkSearch } from './workSearch.ts'

const worksRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/works',
  validateSearch: parseWorkSearch,
  component: function Works() {
    const search = worksRoute.useSearch()
    const navigate = useNavigate({ from: '/works' })
    return (
      <WorksScreen
        search={search}
        onSearch={(next: WorkSearch) =>
          void navigate({ search: parseWorkSearch(next), replace: true })
        }
      />
    )
  },
})

const workRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/works/$workId',
  component: function Work() {
    return <WorkScreen id={workRoute.useParams().workId} />
  },
})

export const routes = [worksRoute, workRoute]
