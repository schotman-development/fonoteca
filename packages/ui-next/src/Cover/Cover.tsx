import type { CSSProperties, HTMLAttributes } from 'react'

import styles from './Cover.module.css'

export type CoverShape = 'square' | 'round'

export type CoverProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  /** The album or artist the picture belongs to; its first letter is the fallback. */
  readonly name: string
  readonly src?: string | undefined
  readonly shape?: CoverShape
  /** Edge length in px. */
  readonly size?: number
}

export function Cover({ name, src, shape = 'square', size = 64, className, ...rest }: CoverProps) {
  const sizeVariable = { '--cover-size': `${size}px` } as CSSProperties
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-shape={shape}
      style={sizeVariable}
      {...rest}
    >
      {/* The name sits beside the cover in every screen, so the picture is decoration. */}
      {src ? (
        <img className={styles.image} src={src} alt="" loading="lazy" />
      ) : (
        <span className={styles.monogram} aria-hidden="true">
          {name.trim().charAt(0).toLocaleUpperCase()}
        </span>
      )}
    </span>
  )
}
