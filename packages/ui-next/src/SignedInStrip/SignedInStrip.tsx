import type { HTMLAttributes, ReactNode } from 'react'

import { Avatar } from '../Avatar/index.ts'
import styles from './SignedInStrip.module.css'

export type SignedInStripProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly name: string
  /** For example "Signed in as chris". */
  readonly caption: string
  /** What the person can do with their own account: change the password, sign out. */
  readonly children?: ReactNode
}

export function SignedInStrip({ name, caption, children, className, ...rest }: SignedInStripProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <Avatar name={name} size={48} />
      <div className={styles.who}>
        <span className={styles.name}>{name}</span>
        <span className={styles.caption}>{caption}</span>
      </div>
      <div className={styles.actions}>{children}</div>
    </div>
  )
}
