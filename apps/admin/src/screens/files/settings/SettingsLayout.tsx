import { SettingsNavItem } from '@fonoteca/ui-next'
import type { ReactNode } from 'react'

import styles from './SettingsLayout.module.css'

const PAGES = [
  { href: '/settings/accounts', label: 'Accounts' },
  { href: '/settings/api-keys', label: 'API keys' },
  { href: '/settings/connections', label: 'Connections' },
  { href: '/settings/library', label: 'Library' },
  { href: '/settings/appearance', label: 'Appearance' },
] as const

/** The settings pages' left menu and the column beside it. */
export function SettingsLayout({
  current,
  children,
}: {
  readonly current: string
  readonly children: ReactNode
}) {
  return (
    <div className={styles.root}>
      <nav className={styles.nav} aria-label="Settings">
        {PAGES.map((page) => (
          <SettingsNavItem key={page.href} href={page.href} current={page.href === current}>
            {page.label}
          </SettingsNavItem>
        ))}
      </nav>
      <div className={styles.content}>{children}</div>
    </div>
  )
}
