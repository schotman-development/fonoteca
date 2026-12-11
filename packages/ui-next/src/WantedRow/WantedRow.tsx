import type { ButtonHTMLAttributes, ReactNode } from 'react'

import { RowCover } from '../RowCover/index.ts'
import styles from './WantedRow.module.css'

export type WantedRowProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children' | 'title'> & {
  readonly title: string
  /** For example "Miles Davis · 1959". */
  readonly byline: string
  /** Why it is wanted, for example "Held only as 128 kbps MP3". */
  readonly why: string
  /** What the shop offers, for example "FLAC 24/96". Shown only where it is on offer. */
  readonly format?: string
  readonly availableOnQobuz?: boolean
  readonly selected?: boolean
  readonly cover?: ReactNode
}

export function WantedRow({
  title,
  byline,
  why,
  format,
  availableOnQobuz = true,
  selected = false,
  cover,
  className,
  type = 'button',
  ...rest
}: WantedRowProps) {
  return (
    <button
      type={type}
      aria-pressed={selected}
      className={className ? `${styles.root} ${className}` : styles.root}
      data-selected={selected || undefined}
      data-availability={availableOnQobuz ? 'on-qobuz' : 'not-on-qobuz'}
      {...rest}
    >
      <RowCover size={40} cover={cover} />
      <span className={styles.text}>
        <span className={styles.title}>{title}</span>
        <span className={styles.byline}>{byline}</span>
      </span>
      <span className={styles.why}>{why}</span>
      <span className={styles.format}>{availableOnQobuz ? format : 'Not on Qobuz'}</span>
    </button>
  )
}
