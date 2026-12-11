import { Outlet, useNavigate, useRouterState } from '@tanstack/react-router'

import { needsYou } from '../api/needsYou.ts'
import { passes } from '../api/passes.ts'
import { useAccount } from '../session/SessionGate.tsx'
import { usePolled } from '../usePolled.ts'
import { AppHeader } from './AppHeader.tsx'
import { AppSidebar } from './AppSidebar.tsx'
import { runningPass } from './passFeed.ts'
import styles from './Shell.module.css'
import { chooseTheme } from './theme.ts'

const NEEDS_YOU_POLL_MS = 30_000
const PASSES_POLL_MS = 3_000

/** The frame around every route: sidebar, header and, between them, the screen. */
export function Shell() {
  const account = useAccount()
  const navigate = useNavigate()
  const pathname = useRouterState({ select: (state) => state.location.pathname })
  const needsYouTotal = usePolled(needsYou.total, NEEDS_YOU_POLL_MS)
  const feed = usePolled(passes.feed, PASSES_POLL_MS)
  const go = (path: string) => void navigate({ to: path })

  return (
    <div className={styles.root}>
      <AppSidebar
        pathname={pathname}
        needsYouCount={needsYouTotal?.total}
        passes={runningPass(feed)}
        onNavigate={go}
      />
      <div className={styles.column}>
        <AppHeader accountName={account.displayName} onNavigate={go} onTheme={chooseTheme} />
        <main className={styles.main}>
          <Outlet />
        </main>
      </div>
    </div>
  )
}
