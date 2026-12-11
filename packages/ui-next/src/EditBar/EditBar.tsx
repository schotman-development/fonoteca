import type { ReactNode } from 'react'

import styles from './EditBar.module.css'

export type EditBarProps = {
  /** What is pending, such as "1 change"; leave out to show the note alone. */
  readonly summary?: string
  /** Why nothing will happen yet, such as "Dry run: writes are off". */
  readonly note?: string
  /** The buttons that save or discard. */
  readonly children?: ReactNode
}

export function EditBar({ summary, note, children }: EditBarProps) {
  return (
    <section className={styles.root} aria-label="Pending edits">
      {summary ? <strong className={styles.summary}>{summary}</strong> : null}
      {note ? <span className={styles.note}>{note}</span> : null}
      <div className={styles.actions}>{children}</div>
    </section>
  )
}
