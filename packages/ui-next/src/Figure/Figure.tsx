import type { HTMLAttributes } from 'react'

import styles from './Figure.module.css'

export type FigureProps = Omit<HTMLAttributes<HTMLElement>, 'children'> & {
  readonly value: string
  readonly unit: string
  /** A figure that leads somewhere is a link. */
  readonly href?: string
}

export function Figure({ value, unit, href, className, ...rest }: FigureProps) {
  const classes = className ? `${styles.root} ${className}` : styles.root
  const content = (
    <>
      <span className={styles.value}>{value}</span>
      <span className={styles.unit}>{unit}</span>
    </>
  )
  return href ? (
    <a href={href} className={classes} data-linked {...rest}>
      {content}
    </a>
  ) : (
    <span className={classes} {...rest}>
      {content}
    </span>
  )
}
