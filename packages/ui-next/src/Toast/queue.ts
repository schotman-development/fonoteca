import {
  createToaster as createUiToaster,
  type Toaster as ToastQueue,
  toast as uiToast,
} from '@ui-sdk/react/toast'
import type { ReactNode } from 'react'

const DEFAULT_DURATION = 5000

/*
 * An error has to be read and an Undo has to be reachable, so neither times
 * out. UI SDK takes one duration per queue, hence the correction after the fact;
 * a duration the caller chose is left alone.
 */
function keepUntilAnswered<Queue extends ToastQueue<ReactNode>>(queue: Queue): Queue {
  queue.subscribe(() => {
    for (const item of queue.toasts()) {
      const needsAnswer = item.type === 'error' || item.action !== undefined
      if (needsAnswer && item.duration === DEFAULT_DURATION) {
        queue.update(item.id, { duration: Number.POSITIVE_INFINITY })
      }
    }
  })
  return queue
}

/** A queue of its own, for a second region or a story. */
export const createToaster = ({ duration = DEFAULT_DURATION }: { duration?: number } = {}) =>
  keepUntilAnswered(createUiToaster({ duration }))

/** The queue a `Toaster` with no `toaster` prop shows. */
export const toast = keepUntilAnswered(uiToast)
