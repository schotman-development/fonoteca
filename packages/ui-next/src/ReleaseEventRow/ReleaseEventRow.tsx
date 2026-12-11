import type { AnchorHTMLAttributes } from 'react'
import parts from '../RowParts/RowParts.module.css'
import { Status } from '../Status/Status.tsx'
import styles from './ReleaseEventRow.module.css'

export type ReleaseEventRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly title: string
  /** "Artist · Kind". */
  readonly detail: string
  /** Whether the library already holds the release. */
  readonly held?: boolean
  readonly following?: boolean
  readonly onWant?: () => void
}

/** A release announced for a followed artist, with the action to ask for it. */
export function ReleaseEventRow({
  title,
  detail,
  held = false,
  following = false,
  onWant,
  className,
  ...rest
}: ReleaseEventRowProps) {
  return (
    <div
      className={`${parts.row} ${parts.interactive} ${styles.root}`}
      data-held={held || undefined}
    >
      <span className={styles.bar} aria-hidden="true" />
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={parts.title}>{title}</span>
        </a>
        <span className={parts.detail}>{detail}</span>
      </span>
      {following ? <span className={styles.following}>Following</span> : null}
      <span className={styles.state}>
        {held ? (
          <Status>In library</Status>
        ) : onWant ? (
          <button
            type="button"
            className={`${parts.textButton} ${parts.above} ${parts.reveal}`}
            onClick={onWant}
          >
            Want
          </button>
        ) : null}
      </span>
    </div>
  )
}
