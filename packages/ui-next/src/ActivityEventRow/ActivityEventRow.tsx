import type { HTMLAttributes, ReactNode } from 'react'

import styles from './ActivityEventRow.module.css'

export type ActivityEventRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** For example "14:05". */
  readonly time: string
  readonly what: string
  /** Where the event leads, usually a `Link` reading "Show". */
  readonly followUp?: ReactNode
}

export function ActivityEventRow({
  time,
  what,
  followUp,
  className,
  ...rest
}: ActivityEventRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.time}>{time}</span>
      <span className={styles.what}>{what}</span>
      {followUp ? <span className={styles.followUp}>{followUp}</span> : null}
    </div>
  )
}
