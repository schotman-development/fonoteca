import type { HTMLAttributes } from 'react'

import { Avatar } from '../Avatar/index.ts'
import { Button } from '../Button/index.ts'
import { Menu, type MenuEntry } from '../Menu/index.ts'
import styles from './AccountRow.module.css'

export type AccountRowProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly name: string
  /** For example "Admin, Cover art, Upload". */
  readonly roles: string
  /** The signed-in account is marked "You". */
  readonly isYou?: boolean
  readonly onOpenActions?: () => void
  /** What the row's menu offers; with these the button opens that menu rather than calling `onOpenActions`. */
  readonly actions?: readonly MenuEntry[]
  readonly onAction?: (value: string) => void
}

export function AccountRow({
  name,
  roles,
  isYou = false,
  onOpenActions,
  actions,
  onAction,
  className,
  ...rest
}: AccountRowProps) {
  const actionsButton = (
    <Button
      variant="ghost"
      size="sm"
      icon="more"
      aria-label={`Actions for ${name}`}
      onClick={onOpenActions}
    />
  )
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <Avatar name={name} size={32} />
      <span className={styles.who}>
        <span className={styles.name}>{name}</span>
        {isYou ? <span className={styles.you}>You</span> : null}
      </span>
      <span className={styles.roles}>{roles}</span>
      {actions ? (
        <Menu trigger={actionsButton} entries={actions} onAction={(value) => onAction?.(value)} />
      ) : (
        actionsButton
      )}
    </div>
  )
}
