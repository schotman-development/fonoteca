import type { HTMLAttributes, ReactNode } from 'react'

import styles from './RecordingGroupHeading.module.css'

export type RecordingGroupHeadingProps = Omit<HTMLAttributes<HTMLHeadingElement>, 'children'> & {
  readonly title: ReactNode
  readonly count: ReactNode
}

export function RecordingGroupHeading({
  title,
  count,
  className,
  ...rest
}: RecordingGroupHeadingProps) {
  return (
    <h3 className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.title}>{title}</span>
      <span className={styles.count}>{count}</span>
    </h3>
  )
}
