import type { HTMLAttributes, ReactNode } from 'react'

import { Button } from '../Button/index.ts'
import styles from './RuleRow.module.css'

export type RuleRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** The field being tested: a select, or the field picker once it exists. */
  readonly field: ReactNode
  readonly operator: ReactNode
  readonly value: ReactNode
  /** Names the rule for the remove button, for example "Genre is Jazz". */
  readonly ruleName: string
  readonly onRemove?: () => void
}

/**
 * Three slots rather than three controls: the row only lays them out, and a
 * plain `select` or `input` dropped into one is dressed by this row's styles.
 */
export function RuleRow({
  field,
  operator,
  value,
  ruleName,
  onRemove,
  className,
  ...rest
}: RuleRowProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <div className={styles.field}>{field}</div>
      <div className={styles.operator}>{operator}</div>
      <div className={styles.value}>{value}</div>
      <span className={styles.remove}>
        <Button
          variant="ghost"
          size="sm"
          icon="x"
          aria-label={`Remove rule: ${ruleName}`}
          onClick={onRemove}
        />
      </span>
    </div>
  )
}
