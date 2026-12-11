import type { AnchorHTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './Person.module.css'

export type PersonProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'children'> & {
  readonly name: string
  /** What they did here, like "conductor"; it sits outside the link. */
  readonly note?: ReactNode
}

export function Person({ name, note, className, ...rest }: PersonProps) {
  return (
    <span className={className ? `${styles.root} ${className}` : styles.root}>
      <a className={styles.link} {...rest}>
        {name}
        <Icon name="chevron-right" size={14} />
      </a>
      {note ? <span className={styles.note}>{note}</span> : null}
    </span>
  )
}
