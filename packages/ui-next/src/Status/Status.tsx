import type { HTMLAttributes } from 'react'

import styles from './Status.module.css'

export type StatusTone = 'success' | 'warning' | 'danger' | 'accent' | 'muted'

export type StatusProps = HTMLAttributes<HTMLSpanElement> & {
  readonly tone?: StatusTone
}

/** A coloured dot and a word. The word carries the meaning; the dot only echoes it. */
export function Status({ tone = 'muted', className, children, ...rest }: StatusProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-tone={tone}
      {...rest}
    >
      <span className={styles.dot} aria-hidden="true" />
      {children}
    </span>
  )
}
