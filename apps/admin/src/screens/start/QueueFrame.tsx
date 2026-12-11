import { EditBar, Link, PageHead, Pager } from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import type { ReactNode } from 'react'

import { Notice } from './Notice.tsx'
import styles from './QueueFrame.module.css'
import { useLinkTo, useRouterClicks } from './useLinkTo.ts'
import type { Loaded } from './useLoad.ts'

export type Place = {
  readonly position: number
  readonly total: number
  readonly previousId: string | null
  readonly nextId: string | null
}

export type QueueFrameProps = {
  /** "Unidentified folders", the last step of the trail. */
  readonly queueLabel: string
  readonly queuePath: string
  readonly place: Place
  readonly title: string
  readonly children: ReactNode
  /** The bar's note, for example "Step 1 of 2". */
  readonly note: string
  /** The buttons, the primary one last. */
  readonly actions: ReactNode
  /** What the last answer was refused for. */
  readonly problem?: string | undefined
}

const TRAIL_START = [
  { label: 'Fonoteca', href: '/' },
  { label: 'Needs you', href: '/needs-you' },
] as const

/** The page every question of a queue shares: trail and pager above, the question, the bar pinned below. */
export function QueueFrame({
  queueLabel,
  queuePath,
  place,
  title,
  children,
  note,
  actions,
  problem,
}: QueueFrameProps) {
  const navigate = useNavigate()
  const followLinks = useRouterClicks()
  const go = (id: string) => void navigate({ to: `${queuePath}/${encodeURIComponent(id)}` })
  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: only hands the kit's plain anchors to the router
    // biome-ignore lint/a11y/useKeyWithClickEvents: the anchors inside are keyboard-operable already
    <div className={styles.root} onClick={followLinks}>
      <PageHead
        kind="record"
        trail={[...TRAIL_START, { label: queueLabel }]}
        controls={
          <Pager
            position={place.position}
            total={place.total}
            {...(place.previousId ? { onPrevious: () => go(place.previousId as string) } : {})}
            {...(place.nextId ? { onNext: () => go(place.nextId as string) } : {})}
          />
        }
      />
      <h1 className={styles.title}>{title}</h1>
      <div className={styles.body}>{children}</div>
      <div className={styles.bar}>
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
        <EditBar note={note}>{actions}</EditBar>
      </div>
    </div>
  )
}

/** What stands where a question's page would be: loading, offline, or no longer open. */
export function QuestionGap({
  loaded,
  queuePath,
}: {
  readonly loaded: Exclude<Loaded<unknown>, { readonly status: 'ready' }>
  readonly queuePath: string
}) {
  const link = useLinkTo()
  const followLinks = useRouterClicks()
  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: only hands the kit's plain anchors to the router
    // biome-ignore lint/a11y/useKeyWithClickEvents: the anchors inside are keyboard-operable already
    <div onClick={followLinks}>
      <PageHead trail={[...TRAIL_START, { label: 'Question' }]} title="Needs you" />
      {loaded.status === 'loading' ? (
        <Notice>Opening the question…</Notice>
      ) : (
        <Notice onRetry={loaded.retry}>{loaded.message}</Notice>
      )}
      <Link {...link(queuePath)}>Back to the queue</Link>
    </div>
  )
}
