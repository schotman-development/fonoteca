import type { HTMLAttributes } from 'react'
import type { CoverShape } from '../Cover/index.ts'
import { Icon } from '../Icon/index.ts'
import styles from './MissingCover.module.css'

export type MissingCoverProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  readonly shape?: CoverShape
}

/** The 40px placeholder for a row whose album has no picture at all. */
export function MissingCover({ shape = 'square', className, ...rest }: MissingCoverProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-shape={shape}
      {...rest}
    >
      <Icon name="album" size={20} />
    </span>
  )
}
