import { createRootRoute } from '@tanstack/react-router'

import { Shell } from './shell/Shell.tsx'

/** Every screen group's routes hang from this, so the shell wraps each of them. */
export const rootRoute = createRootRoute({ component: Shell })
