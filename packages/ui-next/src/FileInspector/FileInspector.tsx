import type { ReactNode } from 'react'

import { Button } from '../Button/index.ts'
import styles from './FileInspector.module.css'

export type FileInspectorProps = {
  /** The file's name, as the list shows it. */
  readonly title: string
  /** A cover, drawn square at the left of the head; leave out for a file with none. */
  readonly cover?: ReactNode
  /** Under the title, for example a link to the album. */
  readonly link?: ReactNode
  readonly onClose: () => void
  /** The player, the quality line and the facts. */
  readonly children?: ReactNode
  /** The buttons at the foot; the last one sits apart at the right. */
  readonly actions?: ReactNode
}

/** The panel beside the file list: what the selected file is, and what can be done with it. */
export function FileInspector({
  title,
  cover,
  link,
  onClose,
  children,
  actions,
}: FileInspectorProps) {
  return (
    <aside className={styles.root} aria-label={`About ${title}`}>
      <header className={styles.head}>
        {cover}
        <div className={styles.who}>
          <h2 className={styles.title}>{title}</h2>
          {link}
        </div>
        <Button variant="ghost" size="sm" icon="x" aria-label="Close" onClick={onClose} />
      </header>
      <div className={styles.body}>{children}</div>
      {actions ? <footer className={styles.actions}>{actions}</footer> : null}
    </aside>
  )
}
