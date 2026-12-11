import type { HTMLAttributes, ReactNode } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import styles from './RowCover.module.css'

export type RowCoverSize = 32 | 40 | 48

export type RowCoverProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  readonly size?: RowCoverSize
  /** The artwork, filling the frame. Left out, the frame shows `fallbackIcon` instead. */
  readonly cover?: ReactNode
  readonly fallbackIcon?: IconName
}

/**
 * The square art frame every list row shares. It takes the cover as a slot so
 * rows do not depend on how a cover is drawn.
 */
export function RowCover({
  size = 40,
  cover,
  fallbackIcon = 'album',
  className,
  ...rest
}: RowCoverProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-size={size}
      data-empty={cover == null || undefined}
      aria-hidden="true"
      {...rest}
    >
      {cover ?? <Icon name={fallbackIcon} size={size === 32 ? 16 : 20} />}
    </span>
  )
}
