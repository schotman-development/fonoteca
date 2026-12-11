import type { ButtonHTMLAttributes } from 'react'

import styles from './Pill.module.css'

export type PillProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'aria-pressed'> & {
  readonly active?: boolean
}

/** A filter chip: a toggle button, so its state is announced as pressed. */
export function Pill({ active = false, className, type = 'button', ...rest }: PillProps) {
  return (
    <button
      type={type}
      aria-pressed={active}
      data-active={active || undefined}
      className={className ? `${styles.root} ${className}` : styles.root}
      {...rest}
    />
  )
}
