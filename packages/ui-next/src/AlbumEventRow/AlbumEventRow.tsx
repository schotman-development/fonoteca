import parts from '../RowParts/RowParts.module.css'
import { Status } from '../Status/Status.tsx'
import styles from './AlbumEventRow.module.css'

export type AlbumEventRowProps = {
  /** e.g. "Today". */
  readonly day: string
  readonly time: string
  readonly event: string
  readonly detail: string
  /** Offers to undo the album back to just before this event. */
  readonly onUndo?: () => void
  /** The event only reported what it would have done. */
  readonly dryRun?: boolean
}

/** One entry of an album's history. */
export function AlbumEventRow({
  day,
  time,
  event,
  detail,
  onUndo,
  dryRun = false,
}: AlbumEventRowProps) {
  return (
    <div className={`${parts.row} ${parts.interactive} ${styles.root}`}>
      <span className={styles.when}>
        <span className={parts.meta} data-strong>
          {day}
        </span>
        <span className={parts.meta}>{time}</span>
      </span>
      <span className={parts.text}>
        <span className={parts.title}>{event}</span>
        <span className={parts.detail}>{detail}</span>
      </span>
      <span className={styles.state}>
        {dryRun ? <Status>Dry run</Status> : null}
        {onUndo ? (
          <button type="button" className={parts.textButton} onClick={onUndo}>
            Undo to here
          </button>
        ) : null}
      </span>
    </div>
  )
}
