import {
  ActivityEventRow,
  Button,
  Disclosure,
  FlowStep,
  GroupHeading,
  Link,
  PageHead,
  Progress,
} from '@fonoteca/ui-next'
import { useState } from 'react'

import { type ActivityPage, activity, type LibraryEvent } from '../../api/find.ts'
import { ApiError } from '../../api/http.ts'
import { passes } from '../../api/passes.ts'
import styles from './find.module.css'
import { clockTime, dayLabel, showTarget, spanLabel, stepLabel } from './findText.ts'
import { useRead } from './useRead.ts'

const FLOW_POLL_MS = 3_000

const message = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The server did not answer'

export function ActivityScreen() {
  const flow = useRead(passes.flow, 'flow', FLOW_POLL_MS)
  const [refused, setRefused] = useState<string | null>(null)

  const start = async (pass?: string) => {
    setRefused(null)
    try {
      await passes.startFlow(pass)
      if (flow.status === 'ready') flow.reload()
    } catch (error) {
      setRefused(message(error))
    }
  }

  const view = flow.status === 'ready' ? flow.data : undefined
  const running = view?.status.running ?? null
  const progress = running?.progress ?? null
  const finished = view?.lastFullRunFinishedUtc ? new Date(view.lastFullRunFinishedUtc) : null
  const now = new Date()

  return (
    <div className={styles.page}>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Activity' }]}
        title="Activity"
        controls={
          <>
            {view ? (
              <span className={styles.summary}>
                {view.fileWritesAllowed
                  ? 'Tags are written to files'
                  : 'Dry run: tags are not written to files'}
              </span>
            ) : null}
            <Button
              variant="ghost"
              size="sm"
              icon="play"
              disabled={!view || view.isFlowRunning}
              onClick={() => void start()}
            >
              Run now
            </Button>
          </>
        }
      />
      {flow.status === 'failed' ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          The flow could not be read: {flow.message}{' '}
          <Button size="sm" onClick={flow.reload}>
            Try again
          </Button>
        </p>
      ) : null}
      {refused ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          {refused}
        </p>
      ) : null}
      {view ? (
        <>
          <p className={styles.about}>
            {view.runsAfterScan
              ? 'Fonoteca keeps the library up to date by itself. It runs the whole flow after every scan.'
              : 'Fonoteca runs the whole flow when you ask it to.'}
            {finished
              ? ` The last full run finished ${dayLabel(finished, now).toLowerCase()} at ${clockTime(finished.toISOString())}.`
              : ' The flow has not run to its end yet.'}
          </p>
          {running ? (
            <div className={styles.run}>
              <div className={styles.runFacts}>
                <span>
                  {stepLabel(running.pass)}
                  {progress?.itemsTotal
                    ? `, ${progress.itemsDone ?? 0} of ${progress.itemsTotal}`
                    : ''}
                </span>
                <span>
                  Step {running.step} of {running.steps}
                  {spanLabel(progress?.estimatedRemaining ?? null)
                    ? ` · ${spanLabel(progress?.estimatedRemaining ?? null)} left`
                    : ''}
                </span>
              </div>
              <Progress
                value={progress?.itemsTotal ? (progress.itemsDone ?? 0) / progress.itemsTotal : 0}
                label={stepLabel(running.pass)}
              />
            </div>
          ) : null}
          <div className={styles.flow}>
            {view.status.steps.map((step, index) => (
              <FlowStep
                key={step.pass}
                label={step.pass}
                current={step.state === 'Running'}
                afterAnother={index > 0}
              />
            ))}
          </div>
          <Disclosure label="Run one step by hand">
            <div className={styles.steps}>
              {view.status.steps.map((step) => (
                <Button
                  key={step.pass}
                  size="sm"
                  disabled={step.state === 'NotAvailable' || view.isFlowRunning}
                  onClick={() => void start(step.pass)}
                >
                  {step.pass}
                </Button>
              ))}
            </div>
          </Disclosure>
        </>
      ) : null}
      <History />
    </div>
  )
}

function History() {
  const first = useRead(() => activity.page(null), 'activity')
  const [older, setOlder] = useState<readonly ActivityPage[]>([])
  const [loading, setLoading] = useState(false)
  const [refused, setRefused] = useState<string | null>(null)

  if (first.status === 'loading') {
    return (
      <p className={styles.note} role="status">
        Loading what the server did
      </p>
    )
  }
  if (first.status === 'failed') {
    return (
      <p className={`${styles.note} ${styles.error}`} role="alert">
        The history could not be read: {first.message}{' '}
        <Button size="sm" onClick={first.reload}>
          Try again
        </Button>
      </p>
    )
  }

  const pages = [first.data, ...older]
  const days = pages.flatMap((page) => page.days)
  const next = pages[pages.length - 1]?.next ?? null
  const now = new Date()

  const loadOlder = async () => {
    if (!next) return
    setLoading(true)
    try {
      const page = await activity.page(next)
      setOlder((have) => [...have, page])
    } catch (error) {
      setRefused(message(error))
    }
    setLoading(false)
  }

  const undo = async (event: LibraryEvent) => {
    setRefused(null)
    try {
      await activity.undo(event.id)
      setOlder([])
      first.reload()
    } catch (error) {
      setRefused(message(error))
    }
  }

  if (days.length === 0) return <p className={styles.note}>Nothing has happened yet.</p>
  return (
    <div>
      {refused ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          {refused}
        </p>
      ) : null}
      {days.map((day) => (
        <section key={day.date} aria-label={dayLabel(new Date(`${day.date}T12:00:00`), now)}>
          <GroupHeading kind="day">{dayLabel(new Date(`${day.date}T12:00:00`), now)}</GroupHeading>
          {day.events.map((event) => (
            <ActivityEventRow
              key={event.id}
              time={clockTime(event.atUtc)}
              what={event.sentence}
              {...(event.followUp?.kind === 'Show'
                ? {
                    followUp: (
                      <Link size="sm" href={showTarget(event.scope, event.followUp.targetIds[0])}>
                        Show
                      </Link>
                    ),
                  }
                : event.followUp?.kind === 'Undo'
                  ? {
                      followUp: (
                        <Link
                          size="sm"
                          href="#undo"
                          onClick={(click) => {
                            click.preventDefault()
                            void undo(event)
                          }}
                        >
                          Undo
                        </Link>
                      ),
                    }
                  : {})}
            />
          ))}
        </section>
      ))}
      {next ? (
        <Button variant="ghost" size="sm" disabled={loading} onClick={() => void loadOlder()}>
          Show older
        </Button>
      ) : null}
    </div>
  )
}
