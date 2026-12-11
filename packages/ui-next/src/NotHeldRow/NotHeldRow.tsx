import parts from '../RowParts/RowParts.module.css'
import { Status } from '../Status/Status.tsx'
import styles from './NotHeldRow.module.css'

export type NotHeldRowProps = {
  readonly performer: string
  readonly album: string
  readonly year: string
  /** Already asked for; shown instead of the Want action. */
  readonly wanted?: boolean
  readonly onWant?: () => void
}

/** A recording of a work that the library does not hold. */
export function NotHeldRow({ performer, album, year, wanted = false, onWant }: NotHeldRowProps) {
  return (
    <div className={`${parts.row} ${styles.root}`}>
      <span className={styles.spacer} />
      <span className={styles.text}>
        <span className={styles.performer}>{performer}</span>
        <span className={parts.meta}>{`${album} · ${year}`}</span>
      </span>
      <span className={styles.state}>
        {wanted ? (
          <Status>Wanted</Status>
        ) : onWant ? (
          <button type="button" className={parts.textButton} onClick={onWant}>
            Want
          </button>
        ) : null}
      </span>
    </div>
  )
}
