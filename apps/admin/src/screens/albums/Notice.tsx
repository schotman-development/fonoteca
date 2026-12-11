import type { ReactNode } from 'react'

import styles from './Notice.module.css'

/** What a list or a tab says in place of rows: loading, a failure, nothing there, no match. */
export function Notice({
  title,
  text,
  children,
}: {
  readonly title: string
  readonly text: string
  readonly children?: ReactNode
}) {
  return (
    <div className={styles.root} role="status">
      <h2 className={styles.title}>{title}</h2>
      <p className={styles.text}>{text}</p>
      {children}
    </div>
  )
}
