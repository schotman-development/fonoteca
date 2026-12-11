import type { InputHTMLAttributes } from 'react'

import styles from './ScopeOption.module.css'

export type ScopeOptionProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'type' | 'children'> & {
  readonly label: string
}

/** One choice of a scope switch. A native radio, so arrow keys and grouping come from the browser. */
export function ScopeOption({ label, className, ...rest }: ScopeOptionProps) {
  return (
    <label className={className ? `${styles.root} ${className}` : styles.root}>
      <input type="radio" className={styles.input} {...rest} />
      <span className={styles.label}>{label}</span>
    </label>
  )
}
