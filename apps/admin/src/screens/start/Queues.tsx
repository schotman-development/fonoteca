import { Button, ChangeRow, Choice, Link, PageHead } from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { useEffect, useState } from 'react'

import {
  type Answered,
  type DamagedQuestion,
  type DuplicateQuestion,
  damaged,
  downloads,
  duplicates,
  type IncompleteQuestion,
  incomplete,
  type QueuePlace,
  type WantedAlbum,
  wanted,
} from '../../api/start.ts'
import { clock, dayOnly, plural } from './format.ts'
import { Notice } from './Notice.tsx'
import { QuestionGap, QueueFrame } from './QueueFrame.tsx'
import styles from './Queues.module.css'
import { useLinkTo } from './useLinkTo.ts'
import { useLoad } from './useLoad.ts'

type Question = { readonly id: string }

type QueueKind<TQuestion extends Question> = {
  readonly label: string
  readonly path: string
  readonly emptyText: string
  readonly ids: () => Promise<readonly string[]>
  readonly find: (id: string) => Promise<QueuePlace<TQuestion>>
}

const idsOf = (list: () => Promise<readonly Question[]>) => async () =>
  (await list()).map((q) => q.id)

const DUPLICATES: QueueKind<DuplicateQuestion> = {
  label: 'Duplicates',
  path: '/needs-you/duplicates',
  emptyText: 'No recording is held twice. Nothing to decide here.',
  ids: idsOf(duplicates.list),
  find: duplicates.find,
}
const INCOMPLETE: QueueKind<IncompleteQuestion> = {
  label: 'Incomplete albums',
  path: '/needs-you/incomplete',
  emptyText: 'No album is short of tracks. Nothing to decide here.',
  ids: idsOf(incomplete.list),
  find: incomplete.find,
}
const DAMAGED: QueueKind<DamagedQuestion> = {
  label: 'Damaged files',
  path: '/needs-you/damaged',
  emptyText: 'Every file plays to the end. Nothing to decide here.',
  ids: idsOf(damaged.list),
  find: damaged.find,
}

/** The upgrades the account is told about, in the order the queue walks them. */
async function upgradesOpen(): Promise<readonly WantedAlbum[]> {
  const { albums } = await wanted.list()
  return albums
    .filter((album) => album.reason === 'Upgrade' && album.upgrade)
    .toSorted((a, b) => `${a.artist} ${a.title}`.localeCompare(`${b.artist} ${b.title}`))
}
const UPGRADES: QueueKind<WantedAlbum & { readonly id: string }> = {
  label: 'Upgrades',
  path: '/needs-you/upgrades',
  emptyText: 'No better copy is for sale. Nothing to decide here.',
  ids: async () => (await upgradesOpen()).map((album) => album.upgrade?.heldAlbumId ?? ''),
  // The wanted list has no queue place, so it is worked out here from the list's order.
  find: async (id) => {
    const open = await upgradesOpen()
    const index = open.findIndex((album) => album.upgrade?.heldAlbumId === id)
    const album = open[index]
    if (!album) throw new Error('The question is not open')
    return {
      question: { ...album, id },
      position: index + 1,
      total: open.length,
      previousId: open[index - 1]?.upgrade?.heldAlbumId ?? null,
      nextId: open[index + 1]?.upgrade?.heldAlbumId ?? null,
    }
  },
}

/** Opens a queue at its first question, or says it is empty. */
function QueueStart<TQuestion extends Question>({ kind }: { readonly kind: QueueKind<TQuestion> }) {
  const ids = useLoad(kind.ids, kind.path)
  const navigate = useNavigate()
  const first = ids.status === 'ready' ? ids.data[0] : undefined
  useEffect(() => {
    if (first) void navigate({ to: `${kind.path}/${encodeURIComponent(first)}`, replace: true })
  }, [first, kind.path, navigate])

  if (ids.status === 'ready' && !first) return <EmptyQueue kind={kind} />
  return ids.status === 'failed' ? (
    <Notice onRetry={ids.retry}>{ids.message}</Notice>
  ) : (
    <Notice>Opening the queue…</Notice>
  )
}

function EmptyQueue({ kind }: { readonly kind: QueueKind<Question> }) {
  const link = useLinkTo()
  return (
    <>
      <PageHead trail={[{ label: 'Fonoteca' }, { label: 'Needs you' }]} title={kind.label} />
      <Notice>{kind.emptyText}</Notice>
      <Link {...link('/needs-you')}>Back to Needs you</Link>
    </>
  )
}

type AnswerFn = (act: () => Promise<Answered>) => Promise<void>

/** Reads one question and gives the screen the way to answer it: one request, then on to the next. */
function QuestionPage<TQuestion extends Question>({
  kind,
  id,
  render,
}: {
  readonly kind: QueueKind<TQuestion>
  readonly id: string
  readonly render: (
    question: TQuestion,
    place: QueuePlace<TQuestion>,
    answer: AnswerFn,
    state: { busy: boolean; problem: string | undefined },
  ) => React.ReactNode
}) {
  const place = useLoad(() => kind.find(id), `${kind.path}:${id}`)
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string>()
  if (place.status !== 'ready') return <QuestionGap loaded={place} queuePath={kind.path} />

  const answer: AnswerFn = async (act) => {
    setBusy(true)
    setProblem(undefined)
    try {
      const { nextId } = await act()
      void navigate({ to: nextId ? `${kind.path}/${encodeURIComponent(nextId)}` : '/needs-you' })
    } catch (error) {
      setProblem(error instanceof Error ? error.message : 'The answer was not taken')
    } finally {
      setBusy(false)
    }
  }
  return render(place.data.question, place.data, answer, { busy, problem })
}

/** Skipping gives the next question and keeps nothing, so it is the place's own next. */
const skipTo = (place: QueuePlace<Question>): Promise<Answered> =>
  Promise.resolve({ nextId: place.nextId })

export const DuplicatesStart = () => <QueueStart kind={DUPLICATES} />
export const IncompleteStart = () => <QueueStart kind={INCOMPLETE} />
export const UpgradesStart = () => <QueueStart kind={UPGRADES} />
export const DamagedStart = () => <QueueStart kind={DAMAGED} />

const megabytes = (bytes: number) => `${(bytes / 1e6).toFixed(1)} MB`

export function DuplicatesQuestion({ id }: { readonly id: string }) {
  return (
    <QuestionPage
      kind={DUPLICATES}
      id={id}
      render={(question, place, answer, { busy, problem }) => (
        <KeepCopy
          key={id}
          question={question}
          place={place}
          answer={answer}
          busy={busy}
          problem={problem}
        />
      )}
    />
  )
}

function KeepCopy({
  question,
  place,
  answer,
  busy,
  problem,
}: {
  readonly question: DuplicateQuestion
  readonly place: QueuePlace<DuplicateQuestion>
  readonly answer: AnswerFn
  readonly busy: boolean
  readonly problem: string | undefined
}) {
  const [keep, setKeep] = useState<string>()
  return (
    <QueueFrame
      queueLabel={DUPLICATES.label}
      queuePath={DUPLICATES.path}
      place={place}
      title={`Which copy of ${question.title} stays?`}
      problem={problem}
      note="Nothing is removed. The other copies are for Files to trash."
      actions={
        <>
          <Button variant="ghost" disabled={busy} onClick={() => void answer(() => skipTo(place))}>
            Skip
          </Button>
          <Button
            variant="primary"
            disabled={!keep || busy}
            onClick={() =>
              keep &&
              void answer(() => duplicates.answer(question.id, 'decision', { copyId: keep }))
            }
          >
            Keep this copy
          </Button>
        </>
      }
    >
      <p className={styles.lead}>{[question.artist, question.album].filter(Boolean).join(' · ')}</p>
      <fieldset className={styles.copies}>
        <legend className={styles.legend}>Copies</legend>
        {question.copies.map((copy) => (
          <div key={copy.id} className={styles.copy}>
            <Choice
              name="copy"
              value={copy.id}
              checked={keep === copy.id}
              onChange={() => setKeep(copy.id)}
            >
              {copy.path}
            </Choice>
            <span className={styles.facts}>
              {[copy.format, megabytes(copy.size), copy.duration ? clock(copy.duration) : null]
                .filter(Boolean)
                .join(' · ')}
            </span>
          </div>
        ))}
      </fieldset>
    </QueueFrame>
  )
}

export function IncompleteQuestionScreen({ id }: { readonly id: string }) {
  const link = useLinkTo()
  return (
    <QuestionPage
      kind={INCOMPLETE}
      id={id}
      render={(question, place, answer, { busy, problem }) => (
        <QueueFrame
          queueLabel={INCOMPLETE.label}
          queuePath={INCOMPLETE.path}
          place={place}
          title={`${question.title} holds ${question.held} of ${plural(question.expected, 'track')}`}
          problem={problem}
          note="Accepting keeps the album as it is for as long as it holds what it holds now."
          actions={
            <>
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() => void answer(() => skipTo(place))}
              >
                Skip
              </Button>
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() => void answer(() => incomplete.answer(question.id, 'decision'))}
              >
                Accept the album as it is
              </Button>
              <Button
                variant="primary"
                onClick={
                  link(
                    `/search?q=${encodeURIComponent(`${question.artist ?? ''} ${question.title}`.trim())}`,
                  ).onClick
                }
              >
                Find the files
              </Button>
            </>
          }
        >
          <p className={styles.lead}>{question.artist}</p>
          {question.missing.length === 0 ? (
            <Notice>The files carry no track numbers to say which are missing.</Notice>
          ) : (
            <ol className={styles.missing} aria-label="Missing tracks">
              {question.missing.map((track) => (
                <li key={`${track.disc}-${track.position}`}>
                  <span className={styles.position}>{track.position}</span>
                  {track.title}
                </li>
              ))}
            </ol>
          )}
        </QueueFrame>
      )}
    />
  )
}

export function DamagedQuestionScreen({ id }: { readonly id: string }) {
  const link = useLinkTo()
  return (
    <QuestionPage
      kind={DAMAGED}
      id={id}
      render={(question, place, answer, { busy, problem }) => (
        <QueueFrame
          queueLabel={DAMAGED.label}
          queuePath={DAMAGED.path}
          place={place}
          title={`${question.title} no longer plays to the end`}
          problem={problem}
          note="Leaving it out stops the question until the file changes."
          actions={
            <>
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() => void answer(() => skipTo(place))}
              >
                Skip
              </Button>
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() => void answer(() => damaged.answer(question.id, 'decision'))}
              >
                Leave it out
              </Button>
              <Button
                variant="primary"
                onClick={
                  link(
                    `/search?q=${encodeURIComponent(`${question.artist ?? ''} ${question.album ?? question.title}`.trim())}`,
                  ).onClick
                }
              >
                Replace it
              </Button>
            </>
          }
        >
          <p className={styles.lead}>
            {[question.artist, question.album].filter(Boolean).join(' · ')}
          </p>
          <div>
            <ChangeRow
              what="File"
              kind="path"
              before={question.path}
              after="Does not play to the end"
            />
            <ChangeRow
              what="The decoder said"
              before={question.message}
              after={`Checked ${dayOnly(question.checkedUtc)}`}
            />
          </div>
        </QueueFrame>
      )}
    />
  )
}

export function UpgradesQuestion({ id }: { readonly id: string }) {
  return (
    <QuestionPage
      kind={UPGRADES}
      id={id}
      render={(question, place, answer, { busy, problem }) => {
        const offer = question.offers.find((candidate) => candidate.canDownload)
        const heldAlbumId = question.upgrade?.heldAlbumId ?? id
        return (
          <QueueFrame
            queueLabel={UPGRADES.label}
            queuePath={UPGRADES.path}
            place={place}
            title={`A better copy of ${question.title} is for sale`}
            problem={problem}
            note="Buying downloads the album and replaces the copy you hold."
            actions={
              <>
                <Button
                  variant="ghost"
                  disabled={busy}
                  onClick={() => void answer(() => skipTo(place))}
                >
                  Skip
                </Button>
                <Button
                  variant="ghost"
                  disabled={busy}
                  onClick={() =>
                    void answer(async () => {
                      await wanted.dismiss(question.artist, question.title)
                      return { nextId: place.nextId }
                    })
                  }
                >
                  Keep what you have
                </Button>
                <Button
                  variant="primary"
                  disabled={!offer || busy}
                  onClick={() =>
                    offer &&
                    void answer(async () => {
                      await downloads.start(offer.providerId, offer.albumId, heldAlbumId)
                      return { nextId: place.nextId }
                    })
                  }
                >
                  Buy it
                </Button>
              </>
            }
          >
            <p className={styles.lead}>
              {[question.artist, question.year].filter(Boolean).join(' · ')}
            </p>
            <ChangeRow
              what="Quality"
              before={question.upgrade?.heldFormat ?? ''}
              after={question.upgrade?.offeredFormat ?? ''}
            />
            {offer ? null : <Notice>No provider can download it now.</Notice>}
          </QueueFrame>
        )
      }}
    />
  )
}
