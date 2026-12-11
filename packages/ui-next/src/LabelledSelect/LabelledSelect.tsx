import { type SelectHTMLAttributes, useId } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './LabelledSelect.module.css'

export type LabelledSelectProps = Omit<SelectHTMLAttributes<HTMLSelectElement>, 'id'> & {
  readonly label: string
}

/** Children are `<option>`s. */
export function LabelledSelect({ label, className, children, ...rest }: LabelledSelectProps) {
  const selectId = useId()
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root}>
      <label className={styles.label} htmlFor={selectId}>
        {label}
      </label>
      <span className={styles.box}>
        <select id={selectId} className={styles.select} {...rest}>
          {children}
        </select>
        <Icon name="chevron-down" size={14} />
      </span>
    </div>
  )
}
