import type { HTMLAttributes, ReactNode } from 'react'

import { Progress } from '../Progress/index.ts'
import styles from './HealthRow.module.css'

export type HealthRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** The check, for example "Albums with a cover". */
  readonly label: string
  /** The count shown beside the check, for example "412 of 4,118". */
  readonly count: string
  /** 0 to 1. */
  readonly value: number
  readonly meaning?: string | undefined
  /** What to do about the rest, usually a `Link`. */
  readonly action?: ReactNode
}

export function HealthRow({
  label,
  count,
  value,
  meaning,
  action,
  className,
  ...rest
}: HealthRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <div className={styles.header}>
        <span className={styles.label}>{label}</span>
        <span className={styles.count}>{count}</span>
      </div>
      <Progress className={styles.meter} value={value} label={label} />
      {meaning || action ? (
        <div className={styles.footer}>
          <span className={styles.meaning}>{meaning}</span>
          {action}
        </div>
      ) : null}
    </div>
  )
}
