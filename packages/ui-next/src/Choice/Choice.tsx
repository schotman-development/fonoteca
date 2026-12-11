import type { InputHTMLAttributes } from 'react'

import styles from './Choice.module.css'

export type ChoiceProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'type'>

/** A radio with its label. Native input, so grouping and arrow keys come from the browser. */
export function Choice({ children, className, ...rest }: ChoiceProps) {
  return (
    <label className={className ? `${styles.root} ${className}` : styles.root}>
      <input type="radio" className={styles.input} {...rest} />
      <span className={styles.label}>{children}</span>
    </label>
  )
}
