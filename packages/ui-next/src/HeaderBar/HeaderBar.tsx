import type { ReactNode } from 'react'

import { Avatar } from '../Avatar/index.ts'
import { Button } from '../Button/index.ts'
import styles from './HeaderBar.module.css'

export type HeaderBarProps = {
  /** The command center; the bar only places it. */
  readonly search: ReactNode
  /** The signed-in account's name; its first letter is drawn. */
  readonly accountName: string
  readonly onBack?: () => void
  readonly onForward?: () => void
}

export function HeaderBar({ search, accountName, onBack, onForward }: HeaderBarProps) {
  return (
    <header className={styles.root}>
      <Button variant="ghost" size="sm" icon="chevron-left" aria-label="Back" onClick={onBack} />
      <Button
        variant="ghost"
        size="sm"
        icon="chevron-right"
        aria-label="Forward"
        onClick={onForward}
      />
      <div className={styles.search}>{search}</div>
      <Avatar name={accountName} className={styles.account} />
    </header>
  )
}
