import {
  Button,
  ChangeRow,
  CompareHeader,
  CompareRow,
  Dialog,
  Entry,
  FolderFilingSummary,
  type LengthAnswer,
  LengthCheck,
  Link,
  ResultRow,
  SectionHeading,
  Stack,
  Status,
  TitleRow,
} from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { type FormEvent, useEffect, useRef, useState } from 'react'

import {
  type FilingChoice,
  type FilingPlan,
  type FolderComparison,
  type QueuePlace,
  type ReleaseHit,
  songStreamUrl,
  type UnidentifiedQuestion,
  unidentified,
} from '../../api/start.ts'
import { system } from '../../api/system.ts'
import { clock, dayOnly, plural, spoken } from './format.ts'
import { Notice } from './Notice.tsx'
import { QuestionGap, QueueFrame } from './QueueFrame.tsx'
import styles from './Unidentified.module.css'
import { useLoad } from './useLoad.ts'

const QUEUE_PATH = '/needs-you/unidentified'
const QUEUE_LABEL = 'Unidentified folders'
const MILLISECONDS_PER_SECOND = 1000

type Step = 'album' | 'files'
type Place = QueuePlace<UnidentifiedQuestion>

/** Opens the queue at its first question, or says it is empty. */
export function UnidentifiedStart() {
  const list = useLoad(unidentified.list, 'list')
  const navigate = useNavigate()
  const first = list.status === 'ready' ? list.data[0]?.id : undefined
  useEffect(() => {
    if (first) void navigate({ to: `${QUEUE_PATH}/${encodeURIComponent(first)}`, replace: true })
  }, [first, navigate])

  if (list.status === 'ready' && !first) {
    return <Notice>No folder waits for an album. Nothing to decide here.</Notice>
  }
  return list.status === 'failed' ? (
    <Notice onRetry={list.retry}>{list.message}</Notice>
  ) : (
    <Notice>Opening the queue…</Notice>
  )
}

export function UnidentifiedQuestionScreen({ id }: { readonly id: string }) {
  const place = useLoad(() => unidentified.find(id), id)
  if (place.status !== 'ready') return <QuestionGap loaded={place} queuePath={QUEUE_PATH} />
  return <Question key={id} id={id} place={place.data} />
}

function Question({ id, place }: { readonly id: string; readonly place: Place }) {
  const folder = place.question
  const navigate = useNavigate()
  const [step, setStep] = useState<Step>('album')
  const [release, setRelease] = useState<ReleaseHit>()
  const [disc, setDisc] = useState<number>()
  const [leftOut, setLeftOut] = useState<ReadonlySet<string>>(new Set())
  const [problem, setProblem] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [searching, setSearching] = useState(false)

  const facts = useLoad(system.facts, 'facts')
  const writesAllowed = facts.status === 'ready' ? facts.data.fileWritesAllowed : true
  const candidates = useLoad(() => unidentified.candidates(id), id)
  const compared = useLoad(
    () => (release ? unidentified.compare(id, release.id, disc) : Promise.resolve(undefined)),
    `${id}:${release?.id}:${disc}`,
  )
  const comparison = release && compared.status === 'ready' ? compared.data : undefined
  // `useLoad` keeps the last answer while the next is read; Continue waits for the one that was asked.
  const comparisonIsCurrent =
    comparison !== undefined &&
    comparison.release.id === release?.id &&
    (disc === undefined || comparison.disc === disc)

  // The best hit of the folder's own tags is the proposal; a person changes it, never has to start it.
  useEffect(() => {
    if (!release && candidates.status === 'ready') setRelease(candidates.data[0])
  }, [release, candidates])

  const unseated = comparison?.seats.filter((seat) => !seat.track).map((seat) => seat.file.id) ?? []
  const choice: FilingChoice | undefined =
    release && comparison
      ? {
          release: release.id,
          disc: comparison.disc,
          leftOut: [...new Set([...leftOut, ...unseated])],
        }
      : undefined

  const plan = useLoad(
    () =>
      step === 'files' && choice ? unidentified.preview(id, choice) : Promise.resolve(undefined),
    `${id}:${step}:${choice?.release}:${choice?.disc}:${choice?.leftOut.join(',')}`,
  )

  const go = (nextId: string | null) =>
    void navigate({ to: nextId ? `${QUEUE_PATH}/${encodeURIComponent(nextId)}` : '/needs-you' })

  const answer = async (act: () => Promise<{ readonly nextId: string | null }>) => {
    setBusy(true)
    setProblem(undefined)
    try {
      go((await act()).nextId)
    } catch (error) {
      setProblem(error instanceof Error ? error.message : 'The answer was not taken')
    } finally {
      setBusy(false)
    }
  }

  const choose = (hit: ReleaseHit) => {
    setRelease(hit)
    setDisc(undefined)
    setLeftOut(new Set())
    setSearching(false)
    setStep('album')
  }

  const fileIt = (chosen: FilingChoice) =>
    answer(async () => {
      const answered = await unidentified.file(id, chosen)
      await unidentified.write(id)
      return answered
    })

  const title =
    step === 'album'
      ? `Which album is the folder ${folder.path}?`
      : `File the folder ${folder.path} as ${discName(comparison).replace(/^Disc/, 'disc')}`

  const skip = (
    <Button
      variant="ghost"
      disabled={busy}
      onClick={() => void answer(() => unidentified.skip(id))}
    >
      Skip
    </Button>
  )

  return (
    <>
      <QueueFrame
        queueLabel={QUEUE_LABEL}
        queuePath={QUEUE_PATH}
        place={place}
        title={title}
        problem={problem}
        note={
          step === 'album'
            ? 'Step 1 of 2'
            : `Step 2 of 2${writesAllowed ? '' : ' · Dry run: writes are off, so nothing moves yet. Undo it later from History.'}`
        }
        actions={
          step === 'album' ? (
            <>
              {skip}
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() => void answer(() => unidentified.notAnAlbum(id))}
              >
                Not an album
              </Button>
              <Button
                variant="primary"
                disabled={!comparisonIsCurrent || busy}
                onClick={() => setStep('files')}
              >
                Continue
              </Button>
            </>
          ) : (
            <>
              <Button variant="ghost" disabled={busy} onClick={() => setStep('album')}>
                Back
              </Button>
              {skip}
              <Button
                variant="primary"
                disabled={!choice || plan.status !== 'ready' || busy}
                onClick={() => choice && void fileIt(choice)}
              >
                File this folder
              </Button>
            </>
          )
        }
      >
        <FolderFilingSummary
          from={{ name: folder.path, details: fromDetails(folder, step) }}
          to={{
            name: release ? discName(comparison, release) : 'No album chosen',
            details: release ? toDetails(comparison, release) : ['Search for the album'],
          }}
          action={
            <Link
              href="#change"
              onClick={(event) => {
                event.preventDefault()
                setSearching(true)
              }}
            >
              Change
            </Link>
          }
        />
        {step === 'album' ? (
          <AlbumStep
            candidates={candidates}
            release={release}
            compared={compared}
            comparison={comparison}
            onDisc={setDisc}
          />
        ) : (
          <FilesStep plan={plan} leftOut={leftOut} onLeftOut={setLeftOut} />
        )}
      </QueueFrame>
      <ChooseDialog id={id} open={searching} onOpenChange={setSearching} onChoose={choose} />
    </>
  )
}

function discName(comparison: FolderComparison | undefined, hit?: ReleaseHit): string {
  if (!comparison) return hit?.title ?? 'the album you choose'
  return comparison.release.discCount > 1
    ? `Disc ${comparison.disc} of ${comparison.release.title}`
    : comparison.release.title
}

function fromDetails(folder: UnidentifiedQuestion, step: Step): string[] {
  const held = [
    plural(folder.fileCount, 'file'),
    folder.format,
    step === 'album' ? spoken(folder.duration) : null,
  ]
  if (step === 'files') {
    const root = folder.path.split('/')[0]
    return [`${held.filter(Boolean).join(' · ')} · in ${root} since ${dayOnly(folder.added)}`]
  }
  const tagged = [folder.album, folder.artist, folder.disc ? `disc ${folder.disc}` : null].filter(
    Boolean,
  )
  const missing = [
    folder.year ? null : 'Year',
    folder.hasMusicBrainzId ? null : 'MusicBrainz id',
  ].filter((part): part is string => part !== null)
  return [
    held.filter(Boolean).join(' · '),
    ...(tagged.length > 0 ? [`Tagged ${tagged.join(' · ')}`] : []),
    ...(missing.length > 0 ? [`${missing.join(' and ')} missing`] : []),
  ]
}

function filesGainingIds(gaining: number, fileCount: number): string {
  if (gaining === 1) return 'the file'
  return gaining === fileCount ? `all ${gaining} files` : plural(gaining, 'file')
}

function toDetails(comparison: FolderComparison | undefined, hit: ReleaseHit): string[] {
  const artist = comparison?.release.artist ?? hit.artistCredit
  const year = comparison?.release.year ?? (hit.date ? Number(hit.date.slice(0, 4)) : null)
  const tracks = comparison?.release.trackCount ?? hit.trackCount
  return [
    [artist, year, tracks != null ? plural(tracks, 'track') : null].filter(Boolean).join(' · '),
  ]
}

const millisecondsClock = (milliseconds: number | null) =>
  milliseconds == null ? '–' : clock(`00:00:${Math.round(milliseconds / MILLISECONDS_PER_SECOND)}`)

function AlbumStep({
  candidates,
  release,
  compared,
  comparison,
  onDisc,
}: {
  readonly candidates: ReturnType<typeof useLoad<readonly ReleaseHit[]>>
  readonly release: ReleaseHit | undefined
  readonly compared: ReturnType<typeof useLoad<FolderComparison | undefined>>
  readonly comparison: FolderComparison | undefined
  readonly onDisc: (disc: number) => void
}) {
  if (!release) {
    if (candidates.status === 'loading')
      return <Notice>Asking MusicBrainz which album this may be…</Notice>
    if (candidates.status === 'failed')
      return <Notice onRetry={candidates.retry}>{candidates.message}</Notice>
    return (
      <Notice>No album matches what the files are tagged. Use Change to search for one.</Notice>
    )
  }
  if (!comparison) {
    return compared.status === 'failed' ? (
      <Notice onRetry={compared.retry}>{compared.message}</Notice>
    ) : (
      <Notice>Laying the files beside the album…</Notice>
    )
  }

  const allFit = comparison.fitCount === comparison.fileCount
  return (
    <section className={styles.compare} aria-label="Beside the album">
      <SectionHeading
        level={2}
        note={
          <Status tone={allFit ? 'success' : 'warning'}>
            {comparison.fitCount} of {comparison.fileCount} files fit within 2 s
          </Status>
        }
      >
        {`Beside ${discName(comparison).replace(/^Disc/, 'disc')}`}
      </SectionHeading>
      {comparison.discs.length > 1 ? (
        <Stack gap={8} wrap className={styles.discs}>
          {comparison.discs.map((option) => (
            <Button
              key={option.position}
              size="sm"
              variant={option.position === comparison.disc ? 'tinted' : 'ghost'}
              aria-pressed={option.position === comparison.disc}
              onClick={() => onDisc(option.position)}
            >
              {`Disc ${option.position} · ${option.fitCount} fit`}
            </Button>
          ))}
        </Stack>
      ) : null}
      <CompareHeader
        folder="In the folder"
        album={
          comparison.release.discCount > 1 ? `Disc ${comparison.disc} of the album` : 'The album'
        }
      />
      {comparison.seats.map((seat) => (
        <CompareRow
          key={seat.file.id}
          file={seat.file.title}
          fileDuration={clock(seat.file.length)}
          position={seat.position}
          track={seat.track?.title ?? 'No track here'}
          trackDuration={millisecondsClock(seat.track?.lengthMilliseconds ?? null)}
          doesNotFit={!seat.fits}
        />
      ))}
    </section>
  )
}

function FilesStep({
  plan,
  leftOut,
  onLeftOut,
}: {
  readonly plan: ReturnType<typeof useLoad<FilingPlan | undefined>>
  readonly leftOut: ReadonlySet<string>
  readonly onLeftOut: (next: ReadonlySet<string>) => void
}) {
  const player = useRef<HTMLAudioElement>(null)
  if (plan.status !== 'ready' || !plan.data) {
    return plan.status === 'failed' ? (
      <Notice onRetry={plan.retry}>{plan.message}</Notice>
    ) : (
      <Notice>Working out what filing changes…</Notice>
    )
  }
  const filing = plan.data
  const kept = filing.titles.filter((row) => !row.isLeftOut && row.albumTitle !== null).length

  const play = (fileId: string) => {
    const audio = player.current
    if (!audio) return
    audio.src = songStreamUrl(fileId)
    void audio.play()
  }
  const answerFor = (fileId: string): LengthAnswer => (leftOut.has(fileId) ? 'leave-out' : 'keep')
  const answer = (fileId: string, value: LengthAnswer) => {
    const next = new Set(leftOut)
    if (value === 'leave-out') next.add(fileId)
    else next.delete(fileId)
    onLeftOut(next)
  }

  return (
    <section className={styles.changes} aria-label="What changes">
      <SectionHeading level={2}>What changes</SectionHeading>
      <div>
        <ChangeRow what="Folder" kind="path" before={filing.fromFolder} after={filing.toFolder} />
        <ChangeRow
          what="Album"
          before={filing.album.from ?? 'missing'}
          after={filing.album.to ?? 'missing'}
        />
        <ChangeRow
          what="Album artist"
          before={filing.albumArtist.from ?? 'missing'}
          after={filing.albumArtist.to ?? 'missing'}
        />
        <ChangeRow
          what="Year"
          before={filing.year.from?.toString() ?? 'missing'}
          after={filing.year.to?.toString() ?? 'missing'}
        />
        <ChangeRow
          what="Disc"
          before={filing.discFrom?.toString() ?? 'missing'}
          after={`${filing.disc} of ${filing.discCount}`}
        />
        <ChangeRow
          what="MusicBrainz ids"
          before="missing"
          after={`Added to ${filesGainingIds(filing.filesGainingIds, filing.titles.length)}`}
        />
        <ChangeRow
          what="Track titles"
          before="As downloaded"
          after={`${filing.titlesCorrected} of ${kept} corrected to the album`}
        />
      </div>
      <div>
        {filing.titles.map((row) => (
          <TitleRow
            key={row.fileId}
            number={String(row.position).padStart(2, '0')}
            before={row.fileTitle}
            after={
              row.isLeftOut ? 'Left out' : (row.albumTitle ?? 'No track on the disc: left out')
            }
            corrected={row.isCorrected}
            {...(row.albumTitle !== null && (!row.fits || row.isLeftOut)
              ? {
                  controls: (
                    <LengthCheck
                      name={`length-${row.fileId}`}
                      message={`runs ${clock(row.fileLength)}, album ${clock(row.trackLength)}`}
                      keepLabel={`Track ${row.position}`}
                      answer={answerFor(row.fileId)}
                      onAnswer={(value) => answer(row.fileId, value)}
                      onPlay={() => play(row.fileId)}
                    />
                  ),
                }
              : {})}
          />
        ))}
      </div>
      {/* biome-ignore lint/a11y/useMediaCaption: a preview of the file's own audio */}
      <audio ref={player} className={styles.player} />
    </section>
  )
}

function ChooseDialog({
  id,
  open,
  onOpenChange,
  onChoose,
}: {
  readonly id: string
  readonly open: boolean
  readonly onOpenChange: (open: boolean) => void
  readonly onChoose: (hit: ReleaseHit) => void
}) {
  const [text, setText] = useState('')
  const [asked, setAsked] = useState<string>()
  const hits = useLoad(
    () => (open ? unidentified.candidates(id, asked) : Promise.resolve([])),
    `${id}:${open}:${asked}`,
  )
  const search = (event: FormEvent) => {
    event.preventDefault()
    setAsked(text.trim() || undefined)
  }
  return (
    <Dialog
      title="Which album is it?"
      description="Search MusicBrainz by title and artist, or paste a release id."
      open={open}
      onOpenChange={onOpenChange}
      size="lg"
    >
      <form onSubmit={search}>
        <Entry label="Search" value={text} onChange={(event) => setText(event.target.value)} />
      </form>
      <div className={styles.hits}>
        {hits.status === 'loading' ? <Notice>Asking MusicBrainz…</Notice> : null}
        {hits.status === 'failed' ? <Notice onRetry={hits.retry}>{hits.message}</Notice> : null}
        {hits.status === 'ready' && hits.data.length === 0 ? (
          <Notice>No album matches.</Notice>
        ) : null}
        {hits.status === 'ready'
          ? hits.data.map((hit) => (
              <ResultRow
                key={hit.id}
                href="#choose"
                title={hit.title}
                detail={[
                  hit.artistCredit,
                  hit.date?.slice(0, 4),
                  hit.trackCount != null ? plural(hit.trackCount, 'track') : null,
                  hit.country,
                ]
                  .filter(Boolean)
                  .join(' · ')}
                onClick={(event) => {
                  event.preventDefault()
                  onChoose(hit)
                }}
              />
            ))
          : null}
      </div>
    </Dialog>
  )
}
