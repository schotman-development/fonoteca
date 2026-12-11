import type { HTMLAttributes } from 'react'

import { Button } from '../Button/index.ts'
import { Icon } from '../Icon/index.ts'
import { Progress } from '../Progress/index.ts'
import styles from './UploadRow.module.css'

export type UploadState = 'sending' | 'waiting'

export type UploadRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly state: UploadState
  /** The folder being sent. */
  readonly name: string
  /** For example "Into Uploads/Jazz". */
  readonly destination: string
  /** 0 to 1, while sending. */
  readonly value?: number
  readonly caption?: string
  /** Waiting rows: for example "Waiting for 2 uploads ahead". */
  readonly note?: string
  readonly onCancel?: () => void
}

export function UploadRow({
  state,
  name,
  destination,
  value = 0,
  caption,
  note,
  onCancel,
  className,
  ...rest
}: UploadRowProps) {
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-state={state}
      {...rest}
    >
      <Icon className={styles.icon} name="folder" size={20} />
      <span className={styles.name}>{name}</span>
      <span className={styles.destination}>{destination}</span>
      <div className={styles.status}>
        {state === 'sending' ? (
          <>
            <Progress className={styles.meter} value={value} label={`Sending ${name}`} />
            {caption ? <span className={styles.caption}>{caption}</span> : null}
          </>
        ) : (
          <span className={styles.note}>{note}</span>
        )}
      </div>
      <span className={styles.actions}>
        <Button
          variant="ghost"
          size="sm"
          icon="x"
          aria-label={`Cancel the upload of ${name}`}
          onClick={onCancel}
        />
      </span>
    </div>
  )
}
