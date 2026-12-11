import type { InputHTMLAttributes } from 'react'

import styles from './Check.module.css'

export type CheckProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'type'>

/** A checkbox with its label. Native input, so the keyboard and form behaviour come from the browser. */
export function Check({ children, className, ...rest }: CheckProps) {
  return (
    <label className={className ? `${styles.root} ${className}` : styles.root}>
      <input type="checkbox" className={styles.input} {...rest} />
      <span className={styles.label}>{children}</span>
    </label>
  )
}
