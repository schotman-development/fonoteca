import {
  AlertDialog,
  AlertDialogBackdrop,
  AlertDialogClose,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogTitle,
  createConfirm,
} from '@ui-sdk/react/alert-dialog'
import type { MouseEvent } from 'react'

import { Button } from '../Button/index.ts'
import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './ConfirmDialog.module.css'

export type ConfirmQuestion = {
  readonly title: string
  readonly description?: string
  /** Names the act, "Replace 12 files", never just "OK". */
  readonly confirmLabel: string
  readonly cancelLabel?: string
  /** Danger is for what takes music or files away. */
  readonly tone?: 'default' | 'danger'
}

/** Create once; `await ask(question)` is true only when the person agreed. */
export const createQuestions = () => createConfirm<ConfirmQuestion>()

export type ConfirmDialogProps = {
  readonly ask: ReturnType<typeof createQuestions>
}

function ignoreRepeatedClick(event: MouseEvent) {
  if (event.detail > 1) {
    event.preventDefault()
    event.stopPropagation()
  }
}

/** The one place the questions `ask` raises are shown. Mount it near the app's root. */
export function ConfirmDialog({ ask }: ConfirmDialogProps) {
  return (
    <AlertDialog controller={ask.controller}>
      <AlertDialogBackdrop className={classNames(overlay.backdrop)} />
      <AlertDialogContent<ConfirmQuestion> className={classNames(overlay.surface, styles.content)}>
        {({ payload }) =>
          payload ? (
            <>
              <AlertDialogTitle className={classNames(styles.title)}>
                {payload.title}
              </AlertDialogTitle>
              {payload.description ? (
                // biome-ignore lint/a11y/noNoninteractiveTabindex: a scroller must be reachable by keyboard
                <div className={styles.body} tabIndex={0}>
                  <AlertDialogDescription className={classNames(styles.description)}>
                    {payload.description}
                  </AlertDialogDescription>
                </div>
              ) : null}
              {/* The next queued question opens under the pointer: without this, the
                  second half of a double-click agrees to it unread. */}
              <div className={styles.actions} onClickCapture={ignoreRepeatedClick}>
                {/* First, so it takes focus: Enter on a question must not agree to it. */}
                <AlertDialogClose render={<Button />}>
                  {payload.cancelLabel ?? 'Cancel'}
                </AlertDialogClose>
                <AlertDialogClose
                  value="confirm"
                  render={<Button variant={payload.tone === 'danger' ? 'danger' : 'primary'} />}
                >
                  {payload.confirmLabel}
                </AlertDialogClose>
              </div>
            </>
          ) : null
        }
      </AlertDialogContent>
    </AlertDialog>
  )
}
