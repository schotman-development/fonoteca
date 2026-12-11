import type { HTMLAttributes } from 'react'

import parts from '../RowParts/RowParts.module.css'
import styles from './RoleRow.module.css'

export type RoleRowProps = HTMLAttributes<HTMLDivElement> & {
  /** e.g. "Producer". */
  readonly roleName: string
}

/** A credit role beside the people who held it; the people are the children. */
export function RoleRow({ roleName, children, className, ...rest }: RoleRowProps) {
  return (
    <div className={`${parts.row} ${styles.root}${className ? ` ${className}` : ''}`} {...rest}>
      <span className={`${parts.meta} ${styles.role}`}>{roleName}</span>
      <div className={styles.people}>{children}</div>
    </div>
  )
}
