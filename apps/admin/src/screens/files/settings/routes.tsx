import { createRoute, redirect } from '@tanstack/react-router'

import { rootRoute } from '../../../rootRoute.ts'
import { AccountsScreen } from './AccountsScreen.tsx'
import { ApiKeysScreen } from './ApiKeysScreen.tsx'
import { AppearanceScreen } from './AppearanceScreen.tsx'
import { NotOfferedScreen } from './NotOfferedScreen.tsx'

const settingsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/settings',
  beforeLoad: () => {
    throw redirect({ to: '/settings/accounts' })
  },
})

const accountsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/settings/accounts',
  component: AccountsScreen,
})

const page = (path: string, component: () => React.JSX.Element) =>
  createRoute({ getParentRoute: () => rootRoute, path, component })

export const accountsRoutes = [
  settingsRoute,
  accountsRoute,
  page('/settings/api-keys', ApiKeysScreen),
  page('/settings/appearance', AppearanceScreen),
  page('/settings/connections', () => (
    <NotOfferedScreen
      path="/settings/connections"
      title="Connections"
      text="The server offers no connections to set up yet. ListenBrainz and download providers are configured in the server's settings file."
    />
  )),
  page('/settings/library', () => (
    <NotOfferedScreen
      path="/settings/library"
      title="Library"
      text="The server offers no library settings over the API yet. Music roots and the paths it writes to are set in the server's settings file."
    />
  )),
]
