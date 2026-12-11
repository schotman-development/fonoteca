import type { HTMLAttributes } from 'react'

import styles from './CompareRow.module.css'

export type CompareRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** The file in the folder. */
  readonly file: string
  readonly fileDuration: string
  /** The track on the edition it is compared with. */
  readonly position: number
  readonly track: string
  readonly trackDuration: string
  /** The two lengths differ by more than a pressing allows. */
  readonly doesNotFit?: boolean
}

export function CompareRow({
  file,
  fileDuration,
  position,
  track,
  trackDuration,
  doesNotFit = false,
  className,
  ...rest
}: CompareRowProps) {
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-fit={doesNotFit ? 'no' : 'yes'}
      {...rest}
    >
      <span className={styles.name}>{file}</span>
      <span className={styles.duration}>{fileDuration}</span>
      <span className={styles.fit}>
        {doesNotFit ? (
          <span className={styles.dot} role="img" aria-label="Length does not fit" />
        ) : null}
      </span>
      <span className={styles.position}>{position}</span>
      <span className={styles.name}>{track}</span>
      <span className={styles.duration}>{trackDuration}</span>
    </div>
  )
}
