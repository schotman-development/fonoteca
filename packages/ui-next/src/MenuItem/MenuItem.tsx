import type { HTMLAttributes } from 'react'

import styles from './MenuItem.module.css'

export type MenuItemProps = Omit<HTMLAttributes<HTMLDivElement>, 'role' | 'children'> & {
  readonly label: string
  /** What the option found, such as "3 albums". */
  readonly detail: string
  /** How many suggestions sit behind the option. */
  readonly count: number
  readonly selected?: boolean
}

/** An option of a listbox; the listbox, and the combobox that owns it, belong to the caller. */
export function MenuItem({
  label,
  detail,
  count,
  selected = false,
  className,
  ...rest
}: MenuItemProps) {
  return (
    <div
      role="option"
      tabIndex={-1}
      aria-selected={selected}
      data-empty={count === 0 || undefined}
      className={className ? `${styles.root} ${className}` : styles.root}
      {...rest}
    >
      <span className={styles.text}>
        <span className={styles.label}>{label}</span>
        <span className={styles.detail}>{detail}</span>
      </span>
      <span className={styles.count}>{count}</span>
    </div>
  )
}
