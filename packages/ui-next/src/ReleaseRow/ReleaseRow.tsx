import type { AnchorHTMLAttributes, ReactNode } from 'react'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import { Status } from '../Status/Status.tsx'
import styles from './ReleaseRow.module.css'

export type ReleaseRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly title: string
  readonly year: string
  /** Whether the library holds this release; a release it does not hold reads quieter. */
  readonly held?: boolean
  /** Already asked for; shown instead of the Want action. */
  readonly wanted?: boolean
  readonly cover?: ReactNode
  /** Offers the Want action on a release that is not held. */
  readonly onWant?: () => void
}

/** A release in an artist's discography. */
export function ReleaseRow({
  title,
  year,
  held = true,
  wanted = false,
  cover,
  onWant,
  className,
  ...rest
}: ReleaseRowProps) {
  const offersWant = !held && !wanted && onWant
  return (
    <div
      className={`${parts.row} ${parts.interactive} ${styles.root}`}
      data-held={held || undefined}
    >
      <RowCover>{cover}</RowCover>
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={`${parts.title} ${styles.title}`}>{title}</span>
        </a>
        <span className={styles.facts}>
          <span className={parts.meta}>{year}</span>
          {wanted ? <Status>Wanted</Status> : null}
        </span>
      </span>
      {offersWant ? (
        <button
          type="button"
          className={`${parts.textButton} ${parts.above} ${parts.reveal}`}
          onClick={onWant}
        >
          Want
        </button>
      ) : null}
    </div>
  )
}
