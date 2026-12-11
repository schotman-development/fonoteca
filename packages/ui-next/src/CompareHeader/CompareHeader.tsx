import type { HTMLAttributes } from 'react'

import styles from './CompareHeader.module.css'

export type CompareHeaderProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** Names the folder's side, for example "In the folder". */
  readonly folder: string
  /** Names the album's side, for example "Disc 2 of the album". */
  readonly album: string
}

/** The column heads over a run of `CompareRow`s; it shares their grid so the two line up. */
export function CompareHeader({ folder, album, className, ...rest }: CompareHeaderProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <span className={styles.folder}>{folder}</span>
      <span className={styles.album}>{album}</span>
    </div>
  )
}
