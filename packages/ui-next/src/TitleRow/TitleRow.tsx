import type { HTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './TitleRow.module.css'

export type TitleRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** The file's track number as printed, for example "01". */
  readonly number: string
  readonly before: string
  readonly after: string
  /** A kept title is drawn quiet; a corrected one is what the person should read. */
  readonly corrected?: boolean
  /** Beside the new title, for example the length check. */
  readonly controls?: ReactNode
}

export function TitleRow({
  number,
  before,
  after,
  corrected = true,
  controls,
  className,
  ...rest
}: TitleRowProps) {
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-corrected={corrected || undefined}
      {...rest}
    >
      <span className={styles.number}>{number}</span>
      <span className={styles.before}>{before}</span>
      <Icon className={styles.arrow} name="arrow-right" size={16} />
      <span className={styles.after}>{after}</span>
      {controls ? <span className={styles.controls}>{controls}</span> : null}
    </div>
  )
}
