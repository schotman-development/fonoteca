import type { HTMLAttributes } from 'react'

import styles from './GroupHeading.module.css'

export type GroupHeadingKind = 'group' | 'day' | 'calendar-day'

export type GroupHeadingProps = HTMLAttributes<HTMLHeadingElement> & {
  readonly kind?: GroupHeadingKind
}

/** The label above a run of rows; the kind only changes how much air it needs above it. */
export function GroupHeading({ kind = 'group', className, ...rest }: GroupHeadingProps) {
  return (
    <h3
      className={className ? `${styles.root} ${className}` : styles.root}
      data-kind={kind}
      {...rest}
    />
  )
}
