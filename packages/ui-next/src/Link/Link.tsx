import type { AnchorHTMLAttributes } from 'react'

import styles from './Link.module.css'

export type LinkProps = AnchorHTMLAttributes<HTMLAnchorElement> & {
  readonly size?: 'sm' | 'md'
}

/**
 * A plain anchor in the accent colour. A router link renders this through its
 * own `<a>`, so nothing here knows about routing.
 */
export function Link({ size = 'md', className, ...rest }: LinkProps) {
  return (
    <a
      className={className ? `${styles.root} ${className}` : styles.root}
      data-size={size}
      {...rest}
    />
  )
}
