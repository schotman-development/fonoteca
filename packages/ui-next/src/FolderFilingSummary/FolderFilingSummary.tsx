import type { ReactNode } from 'react'

import { Cover } from '../Cover/index.ts'
import { Icon } from '../Icon/index.ts'
import styles from './FolderFilingSummary.module.css'

export type FolderFilingSummaryProps = {
  readonly from: {
    readonly name: string
    /** One line each: what the folder holds, what its tags say, what they lack. */
    readonly details: readonly string[]
  }
  readonly to: {
    readonly name: string
    readonly details: readonly string[]
    /** The album's picture; without one the first letter stands in. */
    readonly coverSrc?: string | undefined
  }
  /** Beside the target, usually a `Link` that returns to the choice. */
  readonly action?: ReactNode
}

/** A folder and the album it would be filed as, side by side. */
export function FolderFilingSummary({ from, to, action }: FolderFilingSummaryProps) {
  return (
    <div className={styles.root}>
      <section className={styles.side} aria-label="From">
        <span className={styles.label}>From</span>
        <div className={styles.body}>
          <span className={styles.folderIcon} aria-hidden="true">
            <Icon name="folder" size={28} />
          </span>
          <Lines name={from.name} details={from.details} />
        </div>
      </section>
      <Icon className={styles.arrow} name="arrow-right" size={20} />
      <section className={styles.side} aria-label="To">
        <span className={styles.label}>To</span>
        <div className={styles.body}>
          <Cover name={to.name} src={to.coverSrc} size={56} />
          <Lines name={to.name} details={to.details} />
          {action ? <span className={styles.action}>{action}</span> : null}
        </div>
      </section>
    </div>
  )
}

function Lines({ name, details }: { readonly name: string; readonly details: readonly string[] }) {
  return (
    <span className={styles.lines}>
      <span className={styles.name}>{name}</span>
      {details.map((line) => (
        <span key={line} className={styles.detail}>
          {line}
        </span>
      ))}
    </span>
  )
}
