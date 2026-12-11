import type { AnchorHTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './KindRow.module.css'

export type KindRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'children'> & {
  readonly href: string
  readonly kind: string
  readonly meaning: string
  readonly count: number
}

/** One kind of problem and how many files have it. Nothing sits beside the link, so the anchor is the row. */
export function KindRow({ kind, meaning, count, className, ...rest }: KindRowProps) {
  return (
    <a className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.text}>
        <span className={styles.kind}>{kind}</span>
        <span className={styles.meaning}>{meaning}</span>
      </span>
      <span className={styles.count}>{count.toLocaleString('en')}</span>
      <Icon className={styles.chevron} name="chevron-right" size={18} />
    </a>
  )
}
