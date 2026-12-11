import type { HTMLAttributes } from 'react'

import styles from './Progress.module.css'

export type ProgressProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** 0 to 1. */
  readonly value: number
  /** Names what is progressing; a bar with no name is announced as only a number. */
  readonly label: string
}

export function Progress({ value, label, className, ...rest }: ProgressProps) {
  const fraction = Number.isFinite(value) ? Math.min(1, Math.max(0, value)) : 0
  return (
    <div
      role="progressbar"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(fraction * 100)}
      className={className ? `${styles.root} ${className}` : styles.root}
      {...rest}
    >
      <div className={styles.bar} style={{ width: `${fraction * 100}%` }} />
    </div>
  )
}
