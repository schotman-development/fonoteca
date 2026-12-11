import type { HTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './ValueChip.module.css'

export type ValueChipProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  readonly label: string
  readonly onRemove: () => void
}

export function ValueChip({ label, onRemove, className, ...rest }: ValueChipProps) {
  return (
    <span className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      {label}
      <button
        type="button"
        className={styles.remove}
        aria-label={`Remove ${label}`}
        onClick={onRemove}
      >
        <Icon name="x" size={14} />
      </button>
    </span>
  )
}
