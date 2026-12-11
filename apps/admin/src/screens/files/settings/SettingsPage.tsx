import { PageHead } from '@fonoteca/ui-next'
import type { ReactNode } from 'react'
import { SettingsLayout } from './SettingsLayout.tsx'
import styles from './SettingsPage.module.css'

/** A settings page: the head, the menu and the column the page's own content goes in. */
export function SettingsPage({
  path,
  title,
  children,
}: {
  readonly path: string
  readonly title: string
  readonly children: ReactNode
}) {
  return (
    <div className={styles.frame}>
      <PageHead trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Settings' }]} title={title} />
      <SettingsLayout current={path}>{children}</SettingsLayout>
    </div>
  )
}
