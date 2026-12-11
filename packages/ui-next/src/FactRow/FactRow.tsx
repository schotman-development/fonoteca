import type { HTMLAttributes, ReactNode } from 'react'

import styles from './FactRow.module.css'

export type FactRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly label: string
  /** One or more values; each child sits on its own line. */
  readonly children: ReactNode
}

export function FactRow({ label, children, className, ...rest }: FactRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.label}>{label}</span>
      <div className={styles.values}>{children}</div>
    </div>
  )
}
