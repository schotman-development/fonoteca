import type { ButtonHTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './SectionHead.module.css'

export type SectionHeadProps = Omit<
  ButtonHTMLAttributes<HTMLButtonElement>,
  'children' | 'title'
> & {
  readonly title: ReactNode
  readonly count?: ReactNode
  readonly note?: ReactNode
  readonly expanded: boolean
  readonly level?: 2 | 3
}

/** A collapsible section's header: the heading holds one button, the disclosure pattern. */
export function SectionHead({
  title,
  count,
  note,
  expanded,
  level = 2,
  className,
  type = 'button',
  ...rest
}: SectionHeadProps) {
  const Heading = `h${level}` as const
  return (
    <Heading className={styles.heading}>
      <button
        type={type}
        aria-expanded={expanded}
        className={className ? `${styles.root} ${className}` : styles.root}
        {...rest}
      >
        <Icon name={expanded ? 'chevron-down' : 'chevron-right'} size={20} />
        <span className={styles.title}>{title}</span>
        {count != null ? <span className={styles.count}>{count}</span> : null}
        {note ? <span className={styles.note}>{note}</span> : null}
      </button>
    </Heading>
  )
}
