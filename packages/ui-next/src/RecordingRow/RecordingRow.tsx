import type { AnchorHTMLAttributes, ReactNode } from 'react'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './RecordingRow.module.css'

export type RecordingRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly performer: string
  readonly album: string
  readonly year: string
  readonly duration: string
  readonly format: string
  readonly cover?: ReactNode
  readonly onListen?: () => void
}

/** One recording of a work. */
export function RecordingRow({
  performer,
  album,
  year,
  duration,
  format,
  cover,
  onListen,
  className,
  ...rest
}: RecordingRowProps) {
  return (
    <div className={`${parts.row} ${parts.interactive} ${styles.root}`}>
      <RowCover onListen={onListen} listenLabel={`Play ${performer}`}>
        {cover}
      </RowCover>
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={parts.title}>{performer}</span>
        </a>
        <span className={parts.detail}>{album}</span>
      </span>
      <span className={`${parts.meta} ${styles.year}`}>{year}</span>
      <span className={`${parts.meta} ${styles.duration}`} data-strong>
        {duration}
      </span>
      <span className={`${parts.meta} ${styles.format}`}>{format}</span>
    </div>
  )
}
