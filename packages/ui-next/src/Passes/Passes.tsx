import type { AnchorHTMLAttributes } from 'react'

import styles from './Passes.module.css'

export type PassesProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'children'> & {
  /** The pass running now, such as "Analysing audio". */
  readonly label: string
  /** 0 to 1. */
  readonly value: number
  /** The page of passes is the one showing. */
  readonly current?: boolean
}

export function Passes({ label, value, current = false, className, ...rest }: PassesProps) {
  const fraction = Number.isFinite(value) ? Math.min(1, Math.max(0, value)) : 0
  const percent = Math.round(fraction * 100)
  return (
    <a
      className={className ? `${styles.root} ${className}` : styles.root}
      aria-current={current ? 'page' : undefined}
      {...rest}
    >
      <span className={styles.line}>
        <span className={styles.label}>{label}</span>
        <span className={styles.percent}>{percent}%</span>
      </span>
      {/* Thinner and quieter than the shared Progress: this is a hint in the margin, not a task. */}
      <span
        className={styles.track}
        role="progressbar"
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={percent}
      >
        <span className={styles.bar} style={{ width: `${percent}%` }} />
      </span>
    </a>
  )
}
