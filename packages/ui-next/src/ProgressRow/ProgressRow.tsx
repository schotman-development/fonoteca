import type { HTMLAttributes } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import { Progress } from '../Progress/index.ts'
import styles from './ProgressRow.module.css'

export type ProgressRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  /** Names the process; it also names the bar. */
  readonly label: string
  /** 0 to 1. */
  readonly value: number
  readonly icon?: IconName | undefined
  readonly caption?: string | undefined
}

export function ProgressRow({ label, value, icon, caption, className, ...rest }: ProgressRowProps) {
  const percent = Math.round(Math.min(1, Math.max(0, value)) * 100)
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <div className={styles.header}>
        {icon ? <Icon name={icon} size={18} /> : null}
        <span className={styles.label}>{label}</span>
        <span className={styles.percent}>{percent}%</span>
      </div>
      <Progress className={styles.meter} value={value} label={label} />
      {caption ? <span className={styles.caption}>{caption}</span> : null}
    </div>
  )
}
