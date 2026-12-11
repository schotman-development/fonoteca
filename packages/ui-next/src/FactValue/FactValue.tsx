import type { HTMLAttributes, ReactNode } from 'react'

import styles from './FactValue.module.css'

export type FactValueProps = HTMLAttributes<HTMLDivElement> & {
  /** Qualifies the value, like where a date is only approximate. */
  readonly note?: ReactNode
}

export function FactValue({ note, children, className, ...rest }: FactValueProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.value}>{children}</span>
      {note ? <span className={styles.note}>{note}</span> : null}
    </div>
  )
}
