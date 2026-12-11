import type { HTMLAttributes } from 'react'

import { Cover } from '../Cover/index.ts'
import styles from './Mosaic.module.css'

export type MosaicCover = { readonly name: string; readonly src?: string | undefined }

export type MosaicProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  /** The first four are drawn; a playlist or artist with fewer leaves the corners empty. */
  readonly covers: readonly MosaicCover[]
  readonly size?: 48 | 64
  /** Chip shows through the corners a short collage leaves; none leaves them bare. */
  readonly backing?: 'chip' | 'none'
}

const CELLS = 4

export function Mosaic({ covers, size = 48, backing = 'chip', className, ...rest }: MosaicProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-size={size}
      data-backing={backing}
      {...rest}
    >
      {covers.slice(0, CELLS).map((cover) => (
        <Cover
          key={cover.name}
          className={styles.cell}
          name={cover.name}
          src={cover.src}
          size={size / 2}
        />
      ))}
    </span>
  )
}
