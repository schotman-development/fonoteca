import type { AnchorHTMLAttributes } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import styles from './NavItem.module.css'

export type NavItemProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'children'> & {
  readonly icon: IconName
  readonly label: string
  /** The page this item opens is the one showing. */
  readonly current?: boolean
  /** Shown at the right, such as how many things need attention. */
  readonly count?: number
}

export function NavItem({ icon, label, current = false, count, className, ...rest }: NavItemProps) {
  return (
    <a
      className={className ? `${styles.root} ${className}` : styles.root}
      aria-current={current ? 'page' : undefined}
      {...rest}
    >
      <Icon name={icon} size={18} />
      <span className={styles.label}>{label}</span>
      {count === undefined ? null : <span className={styles.count}>{count}</span>}
    </a>
  )
}
