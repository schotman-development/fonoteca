import type { AnchorHTMLAttributes, ReactNode } from 'react'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './WorkRow.module.css'

const MAX_COVERS = 4

export type WorkRowCover = { readonly albumId: string; readonly picture?: ReactNode }

export type WorkRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly title: string
  /** Composer and lyricist names. */
  readonly writers: string
  /** The sleeves of albums holding a recording; only the first four are shown. */
  readonly covers?: readonly WorkRowCover[]
  /** e.g. "3 recordings". */
  readonly recordings: string
}

/** A musical work in the works list. */
export function WorkRow({
  title,
  writers,
  covers = [],
  recordings,
  className,
  ...rest
}: WorkRowProps) {
  return (
    <div className={`${parts.row} ${parts.interactive} ${styles.root}`}>
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={parts.title}>{title}</span>
        </a>
        <span className={parts.detail}>{writers}</span>
      </span>
      <span className={styles.albums} aria-hidden="true">
        {covers.slice(0, MAX_COVERS).map(({ albumId, picture }) => (
          <RowCover key={albumId} size={28}>
            {picture}
          </RowCover>
        ))}
      </span>
      <span className={`${parts.meta} ${styles.recordings}`} data-strong>
        {recordings}
      </span>
    </div>
  )
}
