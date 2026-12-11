import type { HTMLAttributes, ReactNode } from 'react'

import styles from './ListToolbar.module.css'

export type ListToolbarProps = HTMLAttributes<HTMLDivElement> & {
  /** How many rows the list holds, already formatted. */
  readonly count: ReactNode
}

/** The row above a list: the count on the left, its controls (filter, buttons) on the right. */
export function ListToolbar({ count, children, className, ...rest }: ListToolbarProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.count}>{count}</span>
      <div className={styles.controls}>{children}</div>
    </div>
  )
}
