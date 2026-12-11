import type { HTMLAttributes } from 'react'

import styles from './Avatar.module.css'

export type AvatarSize = 28 | 32 | 48

export type AvatarProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  /** The account's name; the first letters of its first two words are drawn. The name itself sits beside the avatar. */
  readonly name: string
  readonly size?: AvatarSize
}

const MOST_INITIALS = 2

function initialsOf(name: string): string {
  return name
    .trim()
    .split(/\s+/)
    .slice(0, MOST_INITIALS)
    .map((word) => word.charAt(0))
    .join('')
    .toLocaleUpperCase()
}

export function Avatar({ name, size = 32, className, ...rest }: AvatarProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-size={size}
      aria-hidden="true"
      {...rest}
    >
      {initialsOf(name)}
    </span>
  )
}
