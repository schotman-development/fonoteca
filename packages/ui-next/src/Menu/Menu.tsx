import {
  MenuContent,
  MenuItem,
  Menu as MenuRoot,
  MenuSeparator,
  MenuTrigger,
} from '@ui-sdk/react/menu'
import type { ReactElement } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './Menu.module.css'

export type MenuAction = {
  readonly value: string
  readonly label: string
  /** A second line saying what the action found or does. */
  readonly detail?: string
  /** How many things sit behind the action; zero recedes. */
  readonly count?: number
  readonly icon?: IconName
  readonly tone?: 'default' | 'danger'
  readonly disabled?: boolean
}

export type MenuEntry = MenuAction | { readonly separator: string }

export type MenuProps = {
  readonly trigger: ReactElement
  readonly entries: readonly MenuEntry[]
  readonly onAction: (value: string) => void
}

export function Menu({ trigger, entries, onAction }: MenuProps) {
  return (
    <MenuRoot onAction={(value) => onAction(value)}>
      <MenuTrigger render={trigger} />
      <MenuContent
        className={classNames(overlay.surface, styles.content)}
        sideOffset={4}
        align="start"
      >
        {entries.map((entry) =>
          'separator' in entry ? (
            <MenuSeparator key={entry.separator} className={classNames(styles.separator)} />
          ) : (
            <Action key={entry.value} action={entry} />
          ),
        )}
      </MenuContent>
    </MenuRoot>
  )
}

function Action({ action }: { readonly action: MenuAction }) {
  const { value, label, detail, count, icon, tone = 'default', disabled = false } = action
  return (
    <MenuItem
      value={value}
      disabled={disabled}
      className={classNames(styles.item)}
      data-tone={tone}
      data-empty={count === 0 || undefined}
    >
      {icon ? <Icon name={icon} size={18} className={styles.icon} /> : null}
      <span className={styles.text}>
        <span className={styles.label}>{label}</span>
        {detail ? <span className={styles.detail}>{detail}</span> : null}
      </span>
      {count === undefined ? null : <span className={styles.count}>{count}</span>}
    </MenuItem>
  )
}
