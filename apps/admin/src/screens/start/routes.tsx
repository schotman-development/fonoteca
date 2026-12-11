import { type AnyRoute, createRoute } from '@tanstack/react-router'

import { rootRoute } from '../../rootRoute.ts'
import { Home } from './Home.tsx'
import { NeedsYou } from './NeedsYou.tsx'
import {
  DamagedQuestionScreen,
  DamagedStart,
  DuplicatesQuestion,
  DuplicatesStart,
  IncompleteQuestionScreen,
  IncompleteStart,
  UpgradesQuestion,
  UpgradesStart,
} from './Queues.tsx'
import { UnidentifiedQuestionScreen, UnidentifiedStart } from './Unidentified.tsx'

const route = (path: string, component: () => React.ReactNode) =>
  createRoute({ getParentRoute: () => rootRoute, path, component })

/** A queue is its start (which opens the first question) and one route per question. */
const queue = (
  path: string,
  Start: () => React.ReactNode,
  Question: (props: { readonly id: string }) => React.ReactNode,
) => {
  const question = createRoute({
    getParentRoute: () => rootRoute,
    path: `${path}/$id`,
    component: function QuestionRoute() {
      return <Question id={question.useParams().id} />
    },
  })
  return [route(path, Start), question]
}

/** Routes of this screen group; the shell collects them (see src/routes.ts). */
export const routes: readonly AnyRoute[] = [
  route('/', Home),
  route('/needs-you', NeedsYou),
  ...queue('/needs-you/unidentified', UnidentifiedStart, UnidentifiedQuestionScreen),
  ...queue('/needs-you/duplicates', DuplicatesStart, DuplicatesQuestion),
  ...queue('/needs-you/incomplete', IncompleteStart, IncompleteQuestionScreen),
  ...queue('/needs-you/upgrades', UpgradesStart, UpgradesQuestion),
  ...queue('/needs-you/damaged', DamagedStart, DamagedQuestionScreen),
]
