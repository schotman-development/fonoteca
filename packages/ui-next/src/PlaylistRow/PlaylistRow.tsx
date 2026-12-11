import type { HTMLAttributes, ReactNode } from 'react'

import { RowCover } from '../RowCover/index.ts'
import styles from './PlaylistRow.module.css'

export type PlaylistRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly name: string
  /** Where the playlist opens. The whole row is the click target. */
  readonly href: string
  readonly summary: string
  readonly cover?: ReactNode
  /** Songs the playlist names that the library no longer holds, usually a `Status`. */
  readonly missing?: ReactNode
  readonly note?: string
}

export function PlaylistRow({
  name,
  href,
  summary,
  cover,
  missing,
  note,
  className,
  ...rest
}: PlaylistRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <RowCover size={48} cover={cover} fallbackIcon="playlist" />
      <div className={styles.text}>
        <a className={styles.link} href={href}>
          {name}
        </a>
        <span className={styles.summary}>{summary}</span>
      </div>
      {missing ? <div className={styles.missing}>{missing}</div> : null}
      {note ? <span className={styles.note}>{note}</span> : null}
    </div>
  )
}
