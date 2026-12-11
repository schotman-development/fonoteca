import type { AnchorHTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/Icon.tsx'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './AlbumRow.module.css'

export type AlbumRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly title: string
  readonly artist: string
  readonly year: string
  /** e.g. "12 tracks". */
  readonly tracks: string
  /** e.g. "FLAC 24/96". */
  readonly format: string
  /** Usually a Status. */
  readonly status?: ReactNode
  /** A folder the catalogue has no album for: a folder icon instead of a cover, a quieter title. */
  readonly folder?: boolean
  readonly cover?: ReactNode
  readonly onListen?: () => void
}

/** One album in the library table. */
export function AlbumRow({
  title,
  artist,
  year,
  tracks,
  format,
  status,
  folder = false,
  cover,
  onListen,
  className,
  ...rest
}: AlbumRowProps) {
  return (
    <div
      className={`${parts.row} ${parts.interactive} ${styles.root}`}
      data-folder={folder || undefined}
    >
      <RowCover
        placeholderIcon="folder"
        onListen={folder ? undefined : onListen}
        listenLabel={`Play ${title}`}
      >
        {folder ? undefined : cover}
      </RowCover>
      <a
        className={
          className ? `${parts.link} ${styles.title} ${className}` : `${parts.link} ${styles.title}`
        }
        {...rest}
      >
        {title}
      </a>
      <span className={`${parts.meta} ${styles.artist}`} data-strong>
        {artist}
      </span>
      <span className={`${parts.meta} ${styles.year}`}>{year}</span>
      <span className={`${parts.meta} ${styles.tracks}`}>{tracks}</span>
      <span className={`${parts.meta} ${styles.format}`}>{format}</span>
      <span className={styles.status}>{status}</span>
      <span className={`${parts.chevron} ${parts.reveal}`}>
        <Icon name="chevron-right" size={16} />
      </span>
    </div>
  )
}
