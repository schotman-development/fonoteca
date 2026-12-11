import type { SelectHTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './OperatorSelect.module.css'

/** Children are `<option>`s; `aria-label` names it. */
export type OperatorSelectProps = SelectHTMLAttributes<HTMLSelectElement>

export function OperatorSelect({ className, children, ...rest }: OperatorSelectProps) {
  return (
    <span className={className ? `${styles.root} ${className}` : styles.root}>
      <select className={styles.select} {...rest}>
        {children}
      </select>
      <Icon name="chevron-down" size={14} />
    </span>
  )
}
