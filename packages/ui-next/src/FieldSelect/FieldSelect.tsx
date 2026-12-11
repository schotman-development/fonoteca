import type { SelectHTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './FieldSelect.module.css'

/** Children are `<option>`s; `aria-label` names it, since the design shows no visible label. */
export type FieldSelectProps = SelectHTMLAttributes<HTMLSelectElement>

export function FieldSelect({ className, children, ...rest }: FieldSelectProps) {
  return (
    <span className={className ? `${styles.root} ${className}` : styles.root}>
      <select className={styles.select} {...rest}>
        {children}
      </select>
      <Icon name="chevron-down" size={16} />
    </span>
  )
}
