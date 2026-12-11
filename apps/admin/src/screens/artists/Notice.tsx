import { Button } from '@fonoteca/ui-next'
import type { ReactNode } from 'react'

import styles from './Notice.module.css'
import type { Remote } from './useRemote.ts'

export type NoticeProps = {
  readonly title: string
  readonly children?: ReactNode
  readonly action?: { readonly label: string; readonly onClick: () => void }
}

/** What a screen says in place of its list: nothing yet, nothing found, or the server cannot be reached. */
export function Notice({ title, children, action }: NoticeProps) {
  return (
    <div className={styles.root} role="status">
      <p className={styles.title}>{title}</p>
      {children ? <p className={styles.detail}>{children}</p> : null}
      {action ? (
        <Button variant="secondary" onClick={action.onClick}>
          {action.label}
        </Button>
      ) : null}
    </div>
  )
}

export function Loading({ what }: { readonly what: string }) {
  return <Notice title={`Loading ${what}`} />
}

/** The notice for a failed read: the network is named as such, a refusal says what the server said. */
export function FailedNotice({
  remote,
  retry,
}: {
  readonly remote: Extract<Remote<never>, { status: 'failed' }>
  readonly retry: () => void
}) {
  return (
    <Notice
      title={remote.offline ? 'Offline' : 'Could not load this'}
      action={{ label: 'Try again', onClick: retry }}
    >
      {remote.message}
    </Notice>
  )
}
