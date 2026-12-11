import type { ButtonHTMLAttributes } from 'react'

import { Icon } from '../Icon/index.ts'
import { Kbd } from '../Kbd/index.ts'
import styles from './CommandCenter.module.css'

export type CommandCenterProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> & {
  /** What was typed; empty shows the prompt and the shortcut instead. */
  readonly query?: string
  readonly placeholder?: string
  readonly shortcut?: string
  /** Called by the clear button, which appears only while there is a query. */
  readonly onClear?: () => void
}

/**
 * The header's search field. It is the trigger of the command palette, not an
 * input of its own, so what opens is the caller's to host.
 */
export function CommandCenter({
  query = '',
  placeholder = 'Search or run a command',
  shortcut = '⌘K',
  onClear,
  className,
  type = 'button',
  ...rest
}: CommandCenterProps) {
  const searching = query !== ''
  return (
    <div
      className={className ? `${styles.root} ${className}` : styles.root}
      data-searching={searching || undefined}
    >
      <button type={type} className={styles.trigger} {...rest}>
        <Icon name="search" size={18} />
        <span className={styles.text}>{searching ? query : placeholder}</span>
        {searching ? null : <Kbd>{shortcut}</Kbd>}
      </button>
      {searching ? (
        <button type="button" className={styles.clear} aria-label="Clear search" onClick={onClear}>
          <Icon name="x" size={16} />
        </button>
      ) : null}
    </div>
  )
}
