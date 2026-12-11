import type { HTMLAttributes, ReactNode } from 'react'

import styles from './SectionHeading.module.css'

export type SectionHeadingProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly children: ReactNode
  readonly note?: ReactNode
  readonly level?: 2 | 3 | 4
}

export function SectionHeading({
  children,
  note,
  level = 3,
  className,
  ...rest
}: SectionHeadingProps) {
  const Heading = `h${level}` as const
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <Heading className={styles.heading}>{children}</Heading>
      {note ? <span className={styles.note}>{note}</span> : null}
    </div>
  )
}
