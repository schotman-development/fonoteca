import type { HTMLAttributes, ReactNode } from 'react'

import { Button } from '../Button/index.ts'
import { Link } from '../Link/index.ts'
import { Progress } from '../Progress/index.ts'
import { RowCover } from '../RowCover/index.ts'
import styles from './DownloadRow.module.css'

export type DownloadState = 'downloading' | 'queued' | 'failed' | 'finished'

export type DownloadRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children' | 'title'> & {
  readonly state: DownloadState
  readonly title: string
  /** For example "Miles Davis · FLAC 24/96". */
  readonly byline: string
  /** Where the album will be, or went: "New album", "Replaces 128 kbps MP3". */
  readonly landing: string
  /** The folder it lands in; left out once finished. */
  readonly folder?: string
  readonly cover?: ReactNode
  /** 0 to 1, while downloading. */
  readonly value?: number
  /** Beside the bar while downloading, for example "7 of 9 tracks". */
  readonly caption?: string
  /** Queued and finished rows: for example "Waiting for the library". */
  readonly note?: string
  /** Failed rows: why. */
  readonly reason?: string
  /** Finished rows: where "Open album" goes. */
  readonly openHref?: string
  readonly onPause?: () => void
  readonly onCancel?: () => void
  readonly onRetry?: () => void
}

export function DownloadRow({
  state,
  title,
  byline,
  landing,
  folder,
  cover,
  value = 0,
  caption,
  note,
  reason,
  openHref,
  onPause,
  onCancel,
  onRetry,
  className,
  ...rest
}: DownloadRowProps) {
  const canBeStopped = state === 'downloading' || state === 'queued'
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-state={state}
      {...rest}
    >
      <RowCover size={40} cover={cover} fallbackIcon={state === 'failed' ? 'alert' : 'album'} />
      <div className={styles.text}>
        <span className={styles.title}>{title}</span>
        <span className={styles.byline}>{byline}</span>
      </div>
      <div className={styles.landing}>
        <span className={styles.landingText}>{landing}</span>
        {folder && state !== 'finished' ? <span className={styles.folder}>{folder}</span> : null}
      </div>
      <div className={styles.status}>
        {state === 'downloading' ? (
          <>
            <Progress className={styles.meter} value={value} label={`Downloading ${title}`} />
            {caption ? <span className={styles.caption}>{caption}</span> : null}
          </>
        ) : null}
        {state === 'failed' ? (
          <span className={styles.reason}>
            <span className={styles.dot} aria-hidden="true" />
            {reason}
          </span>
        ) : null}
        {state === 'queued' || state === 'finished' ? (
          <span className={styles.note}>{note}</span>
        ) : null}
      </div>
      <div className={styles.actions}>
        {canBeStopped ? (
          <span className={styles.stoppers}>
            <Button
              variant="ghost"
              size="sm"
              icon="pause"
              aria-label={`Pause ${title}`}
              onClick={onPause}
            />
            <Button
              variant="ghost"
              size="sm"
              icon="x"
              aria-label={`Cancel ${title}`}
              onClick={onCancel}
            />
          </span>
        ) : null}
        {state === 'failed' ? (
          <button type="button" className={styles.textAction} onClick={onRetry}>
            Retry
          </button>
        ) : null}
        {state === 'finished' && openHref ? <Link href={openHref}>Open album</Link> : null}
      </div>
    </div>
  )
}
