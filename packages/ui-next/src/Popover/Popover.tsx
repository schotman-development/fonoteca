import {
  PopoverContent,
  Popover as PopoverRoot,
  PopoverTitle,
  PopoverTrigger,
} from '@ui-sdk/react/popover'
import type { ReactElement, ReactNode } from 'react'

import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './Popover.module.css'

export type PopoverProps = {
  readonly trigger: ReactElement
  readonly title: string
  readonly children: ReactNode
  readonly align?: 'start' | 'center' | 'end'
}

/** A small panel beside its trigger, for a task too small for a dialog. */
export function Popover({ trigger, title, children, align = 'start' }: PopoverProps) {
  return (
    <PopoverRoot>
      <PopoverTrigger render={trigger} />
      <PopoverContent
        className={classNames(overlay.surface, styles.content)}
        sideOffset={4}
        align={align}
      >
        <PopoverTitle className={classNames(styles.title)}>{title}</PopoverTitle>
        {children}
      </PopoverContent>
    </PopoverRoot>
  )
}
