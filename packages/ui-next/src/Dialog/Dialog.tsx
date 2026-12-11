import {
  DialogBackdrop,
  DialogClose,
  DialogContent,
  DialogDescription,
  Dialog as DialogRoot,
  DialogTitle,
  DialogTrigger,
} from '@ui-sdk/react/dialog'
import type { ReactElement, ReactNode } from 'react'

import { Button } from '../Button/index.ts'
import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './Dialog.module.css'

export type DialogSize = 'sm' | 'md' | 'lg'

export type DialogProps = {
  readonly title: string
  readonly description?: string
  /** The button that opens it; leave out where `open` is controlled from elsewhere. */
  readonly trigger?: ReactElement
  readonly open?: boolean
  readonly onOpenChange?: (open: boolean) => void
  readonly size?: DialogSize
  /** False while there are unsaved changes: Escape and an outside press then do nothing. */
  readonly dismissible?: boolean
  /** The buttons at the foot, the primary one last. */
  readonly actions?: ReactNode
  /**
   * The first field is focused for you. Do not set `autoFocus`: React applies it
   * before the dialog notes where focus came from, so closing leaves it nowhere.
   */
  readonly children?: ReactNode
}

export function Dialog({
  title,
  description,
  trigger,
  open,
  onOpenChange,
  size = 'md',
  dismissible = true,
  actions,
  children,
}: DialogProps) {
  return (
    <DialogRoot
      dismissible={dismissible}
      {...(open === undefined ? {} : { open })}
      {...(onOpenChange ? { onOpenChange: (next: boolean) => onOpenChange(next) } : {})}
    >
      {trigger ? <DialogTrigger render={trigger} /> : null}
      <DialogBackdrop className={classNames(overlay.backdrop)} />
      {/* A form starts in its first usable field; without one, on the panel itself. */}
      <DialogContent
        className={classNames(overlay.surface, styles.content)}
        data-size={size}
        initialFocus="input:enabled:not([type=hidden]), select:enabled, textarea:enabled"
      >
        <header className={styles.header}>
          <DialogTitle className={classNames(styles.title)}>{title}</DialogTitle>
          <DialogClose render={<Button variant="ghost" size="sm" icon="x" aria-label="Close" />} />
        </header>
        {description || children ? (
          // biome-ignore lint/a11y/noNoninteractiveTabindex: a scroller must be reachable by keyboard
          <div className={styles.body} tabIndex={0}>
            {description ? (
              <DialogDescription className={classNames(styles.description)}>
                {description}
              </DialogDescription>
            ) : null}
            {children}
          </div>
        ) : null}
        {actions ? <footer className={styles.actions}>{actions}</footer> : null}
      </DialogContent>
    </DialogRoot>
  )
}
