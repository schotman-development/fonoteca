import type { ReactNode } from 'react'

import styles from './RecordHeader.module.css'

export type RecordHeaderProps = {
  /** An album has a small square cover; an artist a larger round portrait; a playlist a mosaic. */
  readonly kind: 'album' | 'artist' | 'playlist'
  /** The picture, sized by the header; a Cover fills it. A work has none, and the header draws no frame for it. */
  readonly cover?: ReactNode
  readonly title: string
  /** One line of facts, such as "Miles Davis · 1959 · 5 tracks · FLAC 24/96". */
  readonly facts: string
  /** A small control beside the title, such as the pencil that renames it. */
  readonly titleAction?: ReactNode
  /** Buttons at the right of the title, such as Following and more. */
  readonly actions?: ReactNode
  /** A TabList for the record's sections. */
  readonly tabs?: ReactNode
}

export function RecordHeader({
  kind,
  cover,
  title,
  facts,
  titleAction,
  actions,
  tabs,
}: RecordHeaderProps) {
  return (
    <header className={styles.root} data-kind={kind}>
      <div className={styles.identity}>
        {cover ? <div className={styles.cover}>{cover}</div> : null}
        <div className={styles.names}>
          {titleAction ? (
            <div className={styles.titleLine}>
              <h1 className={styles.title}>{title}</h1>
              {titleAction}
            </div>
          ) : (
            <h1 className={styles.title}>{title}</h1>
          )}
          <p className={styles.facts}>{facts}</p>
        </div>
        {actions ? <div className={styles.actions}>{actions}</div> : null}
      </div>
      {tabs}
    </header>
  )
}
