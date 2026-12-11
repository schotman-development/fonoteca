import type { DetailsHTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './Disclosure.module.css'

export type DisclosureProps = Omit<DetailsHTMLAttributes<HTMLDetailsElement>, 'children'> & {
  /** What the person opens it for, "Run one step by hand". */
  readonly label: string
  readonly children: ReactNode
}

/** A native `details`, so the keyboard, the state and the announcement are the platform's. */
export function Disclosure({ label, children, className, ...rest }: DisclosureProps) {
  return (
    <details className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <summary className={styles.summary}>
        <Icon name="chevron-right" size={16} className={styles.chevron} />
        {label}
      </summary>
      <div className={styles.body}>{children}</div>
    </details>
  )
}
