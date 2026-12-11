import type { HTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import styles from './FlowStep.module.css'

export type FlowStepProps = Omit<HTMLAttributes<HTMLSpanElement>, 'children'> & {
  readonly label: string
  /** The step being run now; later steps are shown quieter. */
  readonly current?: boolean
  /** Draws the chevron that joins this step to the one before it. */
  readonly afterAnother?: boolean
}

export function FlowStep({
  label,
  current = false,
  afterAnother = false,
  className,
  ...rest
}: FlowStepProps) {
  return (
    <span
      className={className ? `${styles.root} ${className}` : styles.root}
      data-current={current || undefined}
      aria-current={current ? 'step' : undefined}
      {...rest}
    >
      {afterAnother ? <Icon name="chevron-right" size={12} /> : null}
      {label}
    </span>
  )
}
