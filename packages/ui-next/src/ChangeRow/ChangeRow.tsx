import type { HTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './ChangeRow.module.css'

export type ChangeValueKind = 'text' | 'path'

export type ChangeRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** What changes, for example "Album artist". */
  readonly what: string
  readonly before: string
  readonly after: string
  /** A path is set smaller than a tag value so more of it fits. */
  readonly kind?: ChangeValueKind
}

export function ChangeRow({
  what,
  before,
  after,
  kind = 'text',
  className,
  ...rest
}: ChangeRowProps) {
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-kind={kind}
      {...rest}
    >
      <span className={styles.what}>{what}</span>
      <span className={styles.before}>
        <span className={styles.hidden}>Was </span>
        {before}
      </span>
      <Icon className={styles.arrow} name="arrow-right" size={16} />
      <span className={styles.after}>
        <span className={styles.hidden}>Becomes </span>
        {after}
      </span>
    </div>
  )
}
