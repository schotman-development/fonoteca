import type { AnchorHTMLAttributes } from 'react'

import styles from './SettingsNavItem.module.css'

export type SettingsNavItemProps = AnchorHTMLAttributes<HTMLAnchorElement> & {
  readonly current?: boolean
}

export function SettingsNavItem({ current = false, className, ...rest }: SettingsNavItemProps) {
  return (
    <a
      className={className ? `${styles.root} ${className}` : styles.root}
      aria-current={current ? 'page' : undefined}
      {...rest}
    />
  )
}
