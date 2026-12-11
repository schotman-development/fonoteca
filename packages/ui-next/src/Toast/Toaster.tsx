import {
  Toast,
  ToastAction,
  ToastClose,
  ToastDescription,
  type Toaster as ToastQueue,
  ToastRegion,
  ToastTitle,
  type ToastType,
} from '@ui-sdk/react/toast'

import type { ReactNode } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './Toaster.module.css'

export type ToasterProps = {
  /** Which queue to show; without one it is the queue `toast()` adds to. */
  readonly toaster?: ToastQueue<ReactNode>
}

const ICON_BY_TYPE: Partial<Record<ToastType, IconName>> = {
  success: 'check',
  error: 'alert',
  warning: 'alert',
}

/** Mount once near the app's root, then call `toast()` from anywhere. */
export function Toaster({ toaster }: ToasterProps) {
  return (
    <ToastRegion {...(toaster ? { toaster } : {})} className={classNames(styles.region)} expanded>
      {(item) => {
        const icon = item.type ? ICON_BY_TYPE[item.type] : undefined
        return (
          <Toast className={classNames(overlay.surface, styles.toast)}>
            {icon ? <Icon name={icon} size={18} className={styles.icon} /> : null}
            <div className={styles.text}>
              <ToastTitle className={classNames(styles.title)} />
              <ToastDescription className={classNames(styles.description)} />
              {/* Under the message, so a long label cannot squeeze it. */}
              {item.action || item.cancel ? (
                <div className={styles.actions}>
                  {item.action ? <ToastAction className={classNames(styles.action)} /> : null}
                  {item.cancel ? (
                    <ToastClose
                      className={classNames(styles.action)}
                      {...(item.cancel.onCancel ? { action: item.cancel.onCancel } : {})}
                    >
                      {item.cancel.label}
                    </ToastClose>
                  ) : null}
                </div>
              ) : null}
            </div>
            {item.dismissible === false ? null : (
              <ToastClose className={classNames(styles.close)} aria-label="Dismiss">
                <Icon name="x" size={16} />
              </ToastClose>
            )}
          </Toast>
        )
      }}
    </ToastRegion>
  )
}
