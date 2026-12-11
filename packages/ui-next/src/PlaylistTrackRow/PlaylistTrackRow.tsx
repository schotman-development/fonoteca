import type { HTMLAttributes, ReactNode } from 'react'

import { Button } from '../Button/index.ts'
import { Icon } from '../Icon/index.ts'
import { RowCover } from '../RowCover/index.ts'
import styles from './PlaylistTrackRow.module.css'

export type PlaylistTrackRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly position: number
  readonly title: string
  readonly artist: string
  readonly album: string
  /** For example "4:32". */
  readonly duration: string
  readonly cover?: ReactNode
  readonly onListen?: () => void
  readonly onRemove?: () => void
}

export function PlaylistTrackRow({
  position,
  title,
  artist,
  album,
  duration,
  cover,
  onListen,
  onRemove,
  className,
  ...rest
}: PlaylistTrackRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.position} aria-hidden="true">
        <span className={styles.number}>{position}</span>
        <Icon className={styles.grip} name="grip" size={18} />
      </span>
      <span className={styles.art}>
        <RowCover size={32} cover={cover} />
        <button
          type="button"
          className={styles.listen}
          aria-label={`Listen to ${title}`}
          onClick={onListen}
        >
          <Icon name="play" size={16} />
        </button>
      </span>
      <span className={styles.title}>{title}</span>
      <span className={styles.meta}>{artist}</span>
      <span className={styles.meta}>{album}</span>
      <span className={styles.duration}>{duration}</span>
      <span className={styles.remove}>
        <Button
          variant="ghost"
          size="sm"
          icon="x"
          aria-label={`Remove ${title} from the playlist`}
          onClick={onRemove}
        />
      </span>
    </div>
  )
}
