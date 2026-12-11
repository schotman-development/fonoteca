import { Icon } from '../Icon/Icon.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './TrackRow.module.css'

export type TrackRowProps = {
  readonly number: number
  readonly title: string
  /** A second line; its presence makes the row two lines tall. */
  readonly performer?: string
  readonly duration: string
  readonly format: string
  readonly onPlay: () => void
}

/** A track on an album page: the whole row plays it. */
export function TrackRow({ number, title, performer, duration, format, onPlay }: TrackRowProps) {
  return (
    <div
      className={`${parts.row} ${parts.interactive} ${styles.root}`}
      data-two-lines={performer ? '' : undefined}
    >
      <span className={parts.number} data-swap="">
        <span>{number}</span>
        <Icon name="play" size={16} />
      </span>
      <span className={parts.text}>
        <button type="button" className={parts.link} onClick={onPlay} aria-label={`Play ${title}`}>
          <span className={`${parts.title} ${styles.title}`}>{title}</span>
        </button>
        {performer ? <span className={parts.detail}>{performer}</span> : null}
      </span>
      <span className={`${parts.meta} ${styles.duration}`}>{duration}</span>
      <span className={`${parts.meta} ${styles.format}`}>{format}</span>
    </div>
  )
}
