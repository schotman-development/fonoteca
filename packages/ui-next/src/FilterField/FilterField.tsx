import type { InputHTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './FilterField.module.css'

export type FilterFieldProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'type'>

export function FilterField({
  className,
  placeholder = 'Filter',
  'aria-label': ariaLabel = 'Filter',
  ...rest
}: FilterFieldProps) {
  return (
    <label className={className ? `${styles.root} ${className}` : styles.root}>
      <Icon name="search" size={16} />
      <input
        type="search"
        className={styles.input}
        placeholder={placeholder}
        aria-label={ariaLabel}
        {...rest}
      />
    </label>
  )
}
