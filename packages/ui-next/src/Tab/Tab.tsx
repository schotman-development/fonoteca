import type { ButtonHTMLAttributes, KeyboardEvent, ReactNode } from 'react'

import styles from './Tab.module.css'

export type TabProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'role' | 'aria-selected'> & {
  readonly selected?: boolean
  /** A number shown beside the label, such as how many tracks the tab holds. */
  readonly count?: number
}

export function Tab({
  selected = false,
  count,
  className,
  type = 'button',
  children,
  ...rest
}: TabProps) {
  return (
    <button
      type={type}
      role="tab"
      aria-selected={selected}
      // Roving tabindex: the tablist is one stop in the page's tab order.
      tabIndex={selected ? 0 : -1}
      className={className ? `${styles.root} ${className}` : styles.root}
      {...rest}
    >
      {children}
      {count === undefined ? null : <span className={styles.count}>{count}</span>}
    </button>
  )
}

export type TabListProps = {
  readonly label: string
  readonly children: ReactNode
}

const TAB_SELECTOR = '[role="tab"]'

function targetTab(tabs: readonly HTMLElement[], current: number, key: string) {
  if (key === 'ArrowRight') return tabs[(current + 1) % tabs.length]
  if (key === 'ArrowLeft') return tabs[(current - 1 + tabs.length) % tabs.length]
  if (key === 'Home') return tabs[0]
  if (key === 'End') return tabs[tabs.length - 1]
  return undefined
}

/** Arrow keys move between tabs and select the one reached, as the WAI-ARIA tabs pattern asks. */
export function TabList({ label, children }: TabListProps) {
  function moveFocus(event: KeyboardEvent<HTMLDivElement>) {
    const tabs = Array.from(event.currentTarget.querySelectorAll<HTMLElement>(TAB_SELECTOR))
    const current = tabs.indexOf(document.activeElement as HTMLElement)
    const next = current < 0 ? undefined : targetTab(tabs, current, event.key)
    if (!next) return
    event.preventDefault()
    next.focus()
    next.click()
  }

  return (
    <div role="tablist" aria-label={label} className={styles.list} onKeyDown={moveFocus}>
      {children}
    </div>
  )
}
