import type { InputHTMLAttributes } from 'react'

import { ValueChip } from '../ValueChip/index.ts'
import styles from './ValueInput.module.css'

export type ValueInputProps = InputHTMLAttributes<HTMLInputElement> & {
  /** Chosen values of a "several" condition; leave out for a single value. */
  readonly values?: readonly string[]
  readonly onRemoveValue?: (value: string) => void
}

/** `aria-label` names the field. With `values`, each shows as a removable chip before the input. */
export function ValueInput({ values, onRemoveValue, className, ...rest }: ValueInputProps) {
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-kind={values ? 'several' : 'single'}
    >
      {values?.map((value) => (
        <ValueChip key={value} label={value} onRemove={() => onRemoveValue?.(value)} />
      ))}
      <input className={styles.input} {...rest} />
    </div>
  )
}
