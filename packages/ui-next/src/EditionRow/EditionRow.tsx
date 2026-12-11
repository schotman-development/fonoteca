import type { ReactNode } from 'react'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import { Status } from '../Status/Status.tsx'
import styles from './EditionRow.module.css'

export type EditionRowProps = {
  readonly year: string
  readonly label: string
  readonly catalogueNumber?: string
  readonly note?: string
  /** e.g. "CD", "Vinyl". */
  readonly medium: string
  readonly tracks: string
  /** An edition the library holds shows its sleeve and a marker; one it does not hold shows neither. */
  readonly held?: boolean
  readonly cover?: ReactNode
}

/** One pressing of an album. Informational: nothing in it is a control. */
export function EditionRow({
  year,
  label,
  catalogueNumber,
  note,
  medium,
  tracks,
  held = false,
  cover,
}: EditionRowProps) {
  return (
    <div className={`${parts.row} ${styles.root}`} data-held={held || undefined}>
      {held ? <RowCover size={48}>{cover}</RowCover> : <span className={styles.spacer} />}
      <span className={styles.year}>{year}</span>
      <span className={parts.text}>
        <span className={styles.label}>
          <span className={styles.labelName}>{label}</span>
          {catalogueNumber ? <span className={styles.catalogue}>{catalogueNumber}</span> : null}
        </span>
        {note ? <span className={parts.detail}>{note}</span> : null}
      </span>
      <span className={`${parts.meta} ${styles.medium}`} data-strong>
        {medium}
      </span>
      <span className={`${parts.meta} ${styles.tracks}`}>{tracks}</span>
      <span className={styles.state}>{held ? <Status tone="accent">Your copy</Status> : null}</span>
    </div>
  )
}
