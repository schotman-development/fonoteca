import { Button, Stack } from '@fonoteca/ui-next'

import styles from './Notice.module.css'

export type NoticeProps = {
  readonly children: string
  /** Offered where trying again can help. */
  readonly onRetry?: () => void
}

/** A sentence where a screen has nothing to draw: loading, empty, offline. */
export function Notice({ children, onRetry }: NoticeProps) {
  return (
    <Stack direction="column" gap={12} align="start" className={styles.root} role="status">
      <p className={styles.text}>{children}</p>
      {onRetry ? <Button onClick={onRetry}>Try again</Button> : null}
    </Stack>
  )
}
