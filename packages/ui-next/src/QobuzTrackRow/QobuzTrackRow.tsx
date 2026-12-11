import type { HTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './QobuzTrackRow.module.css'

export type QobuzTrackRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children' | 'title'> & {
  readonly number: number
  readonly title: string
  /** For example "4:32". */
  readonly duration: string
  /** The library already holds this track. */
  readonly held?: boolean
}

export function QobuzTrackRow({
  number,
  title,
  duration,
  held = false,
  className,
  ...rest
}: QobuzTrackRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.number}>{number}</span>
      <span className={styles.title}>{title}</span>
      <span className={styles.held}>
        {held ? <Icon name="check" size={16} label="Already in the library" /> : null}
      </span>
      <span className={styles.duration}>{duration}</span>
    </div>
  )
}
