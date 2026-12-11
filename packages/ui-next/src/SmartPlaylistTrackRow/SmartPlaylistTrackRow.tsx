import type { HTMLAttributes, ReactNode } from 'react'

import { RowCover } from '../RowCover/index.ts'
import styles from './SmartPlaylistTrackRow.module.css'

export type SmartPlaylistTrackRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly title: string
  readonly artist: string
  readonly album: string
  /** For example "4:32". */
  readonly duration: string
  /** For example "FLAC 24/96". */
  readonly format: string
  readonly cover?: ReactNode
}

/** A song the rules chose. There is nothing to edit on it: the rules are the only way in or out. */
export function SmartPlaylistTrackRow({
  title,
  artist,
  album,
  duration,
  format,
  cover,
  className,
  ...rest
}: SmartPlaylistTrackRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <RowCover size={32} cover={cover} />
      <span className={styles.title}>{title}</span>
      <span className={styles.meta}>{artist}</span>
      <span className={styles.meta}>{album}</span>
      <span className={styles.duration}>{duration}</span>
      <span className={styles.meta}>{format}</span>
    </div>
  )
}
