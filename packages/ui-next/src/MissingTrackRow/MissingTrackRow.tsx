import type { HTMLAttributes } from 'react'

import { Button } from '../Button/index.ts'
import { Link } from '../Link/index.ts'
import { RowCover } from '../RowCover/index.ts'
import { Status } from '../Status/index.ts'
import styles from './MissingTrackRow.module.css'

export type MissingTrackRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly position: number
  readonly title: string
  /** The path the playlist file still names, which is all that is left of the song. */
  readonly file: string
  readonly artist: string
  /** For example "4:08"; empty where the file kept no length. */
  readonly duration: string
  /** Where "Find file" leads, so a person can look for the song or relink it. */
  readonly findHref: string
  readonly onRemove?: () => void
}

/** A line of a playlist whose song the library no longer holds. */
export function MissingTrackRow({
  position,
  title,
  file,
  artist,
  duration,
  findHref,
  onRemove,
  className,
  ...rest
}: MissingTrackRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.position} aria-hidden="true">
        {position}
      </span>
      <RowCover size={32} fallbackIcon="file" />
      <span className={styles.text}>
        <span className={styles.title}>{title}</span>
        <span className={styles.file}>{file}</span>
      </span>
      <span className={styles.meta}>{artist}</span>
      <span className={styles.state}>
        <Status tone="warning">Not in the vault</Status>
        <Link size="sm" href={findHref}>
          Find file
        </Link>
      </span>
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
