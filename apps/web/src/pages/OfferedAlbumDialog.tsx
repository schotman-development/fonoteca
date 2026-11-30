import type { components } from '@fonoteca/api-client'
import { describeError } from '@fonoteca/api-client'
import { Badge, Button, Dialog, Stack, Table, TableCell, TableHeaderCell, Text } from '@fonoteca/ui'
import { Link } from '@tanstack/react-router'
import { useEffect, useState } from 'react'

import { useCan } from '../AccountGate.tsx'
import { api } from '../api.ts'
import { useApiQuery } from '../useApiQuery.ts'
import {
  downloadSummary,
  duration,
  fileSize,
  filingSummary,
  isActive,
  jobLine,
  jobState,
  OUTCOMES,
  qualityLabel,
} from './acquire.ts'
import styles from './OfferedAlbumDialog.module.css'

type AlbumSummary = components['schemas']['AlbumSummaryBody']
type DownloadJob = components['schemas']['DownloadJobResponse']
type AlbumUpgrade = components['schemas']['AlbumUpgrade']
type AlbumDownload = components['schemas']['AlbumDownload']
type AlbumReplacement = components['schemas']['AlbumReplacement']
type AlbumFiling = components['schemas']['AlbumFiling']

/** The album this download is meant to replace, when it was launched from one. */
export type Replacing = {
  readonly folder: string
  readonly title: string
  readonly files: number
  readonly formats: readonly string[]
}

type DownloadState =
  | { readonly status: 'idle' }
  | { readonly status: 'asking' }
  | { readonly status: 'job'; readonly job: DownloadJob }
  | { readonly status: 'refused'; readonly replacement: AlbumReplacement | null }
  | { readonly status: 'error'; readonly message: string }

const isJob = (answer: DownloadJob | AlbumUpgrade): answer is DownloadJob => 'state' in answer

/** How often an open dialog asks after its download. The rows are the truth; this is only a look. */
const POLL_MS = 2_000

/**
 * One album, its track list, and the button that spends the subscription.
 *
 * A dialog rather than a route, for the old matching page's reason: the thing being
 * worked is the search result behind it, and dismissing an album should return
 * a person to the row they came from. There is also nothing to link to — a
 * provider's album id is somebody else's identifier for something this
 * catalogue does not hold.
 *
 * **Pressing the button starts a download and does not wait for it.** The
 * server carries it out in the background, so this dialog only watches: close
 * it and the download goes on, and the Downloads shelf on the page shows it.
 *
 * The track list is fetched rather than taken from the search result, because
 * the search does not carry one. That is one request per album opened, which is
 * the right trade: the alternative is a search that fetches thirty track lists
 * to show ten cards.
 */
export function OfferedAlbumDialog({
  provider,
  album,
  canDownload,
  replacing,
  onClose,
}: {
  readonly provider: string
  readonly album: AlbumSummary
  readonly canDownload: boolean
  readonly replacing?: Replacing | undefined
  readonly onClose: () => void
}) {
  const admin = useCan('Admin')
  const [download, setDownload] = useState<DownloadState>({ status: 'idle' })

  const detail = useApiQuery(
    () =>
      api.get('/api/acquire/{provider}/albums/{albumId}', {
        params: { path: { provider, albumId: album.id } },
      }),
    [provider, album.id],
  )

  const watched = download.status === 'job' ? download.job : null

  useEffect(() => {
    if (watched === null || !isActive(watched)) return

    const timer = setInterval(() => {
      api
        .get('/api/acquire/downloads/{id}', { params: { path: { id: watched.id } } })
        .then((job) => setDownload({ status: 'job', job }))
        // A look that failed is not a failed download; the next one asks again.
        .catch(() => undefined)
    }, POLL_MS)

    return () => clearInterval(timer)
  }, [watched?.id, watched?.state])

  // `confirmed` is a person saying to replace a folder whose files the API
  // could not show to be this album, `separate` that it is another album —
  // their two answers when it asks.
  async function start({ confirmed = false, separate = false } = {}) {
    setDownload({ status: 'asking' })

    try {
      const params = { path: { provider, albumId: album.id } }

      // Without a folder the API looks for the album in the library itself;
      // a separate album is downloaded as one, whichever way it was reached.
      const answer =
        replacing === undefined || separate
          ? await api.post('/api/acquire/{provider}/albums/{albumId}/download', {
              params: { ...params, query: { confirmed, separate } },
            })
          : await api.post('/api/acquire/{provider}/albums/{albumId}/upgrade', {
              params,
              // The file count travels with the folder so the API can refuse a
              // folder that turns out to hold more than the row said — a row's
              // folder is a prefix, and not every one of them is an album.
              json: { folder: replacing.folder, files: replacing.files, confirmed },
            })

      // Accepted: a download that now has an id. Otherwise the offer was
      // refused before anything was fetched, and the answer says why.
      setDownload(
        isJob(answer)
          ? { status: 'job', job: answer }
          : { status: 'refused', replacement: answer.replacement },
      )
    } catch (cause: unknown) {
      setDownload({ status: 'error', message: describeError(cause) })
    }
  }

  const asking = download.status === 'asking'
  const working = download.status === 'job' && isActive(download.job)
  const verdict = download.status === 'refused' ? download.replacement?.verdict : undefined
  const asked = verdict === 'Unconfirmed' || verdict === 'SameTitle'
  // Downloaded separately it lands in its own Artist/Album: from a search asked
  // about only the folder it would land in, that folder, and refused.
  const separable =
    verdict === 'SameTitle' || (verdict === 'Unconfirmed' && replacing !== undefined)

  return (
    <Dialog
      open
      onClose={onClose}
      size="lg"
      title={album.title}
      description={album.artist ?? undefined}
      footer={
        <Stack gap={8} justify="end" align="center" wrap>
          <Button variant="ghost" onClick={onClose}>
            {download.status === 'job' || download.status === 'refused' ? 'Close' : 'Cancel'}
          </Button>

          {/* The folder asked about may hold another album: this one can land beside it. */}
          {separable && admin ? (
            <Button variant="secondary" onClick={() => void start({ separate: true })}>
              Download as a separate album
            </Button>
          ) : null}

          {admin ? (
            <Button
              variant="primary"
              onClick={() => void start({ confirmed: asked })}
              disabled={
                !canDownload ||
                asking ||
                working ||
                (download.status === 'job' && !asked) ||
                detail.status !== 'ready'
              }
            >
              {asking
                ? 'Asking…'
                : asked
                  ? 'Replace anyway'
                  : working
                    ? 'Downloading…'
                    : download.status === 'job'
                      ? download.job.state === 'Done'
                        ? 'Downloaded'
                        : 'Download again'
                      : replacing !== undefined
                        ? 'Download and replace'
                        : 'Download'}
            </Button>
          ) : null}
        </Stack>
      }
    >
      <Stack direction="column" gap={16}>
        <Stack gap={8} align="center" wrap>
          <Text size="sm" tone="tertiary" family="mono">
            {[
              album.year,
              album.trackCount == null ? null : `${album.trackCount} tracks`,
              detail.status === 'ready' && detail.data.discCount > 1
                ? `${detail.data.discCount} discs`
                : null,
            ]
              .filter(Boolean)
              .join(' · ')}
          </Text>

          {qualityLabel(album.quality) !== null ? (
            <Badge tone={album.quality.lossless ? 'accent' : 'neutral'} size="sm" mono>
              {qualityLabel(album.quality)}
            </Badge>
          ) : null}
        </Stack>

        {/*
          Said before the button is pressed rather than after. Somebody who
          expects an album to appear in the library and finds nothing there will
          go looking for a bug.
        */}
        <Text size="xs" tone="tertiary">
          Downloads land in the library as <code>Artist/Album/NN Title</code>. An album the library
          already holds is downloaded only if this is better or has tracks it is missing, and then
          replaces it. The download runs on the server, so this window can be closed; the Downloads
          list on the Acquire page shows how it is going.
        </Text>

        {/*
          What is about to be given up, named, before the button is pressed —
          not after. The search that opened this dialog was seeded from an
          upgrade row, and nothing stops a person browsing on to an unrelated
          album from here; the folder is the only thing on screen that says which
          one is being traded away.
        */}
        {replacing !== undefined ? (
          <div className={styles.replacing}>
            <Stack direction="column" gap={4} align="start">
              <Stack gap={8} align="center" wrap>
                <Badge tone="warning" size="sm">
                  Replaces
                </Badge>
                <Text size="sm" family="mono">
                  {replacing.folder}
                </Text>
              </Stack>
              <Text size="xs" tone="tertiary">
                {replacing.files} file{replacing.files === 1 ? '' : 's'}
                {replacing.formats.length > 0 ? ` · ${replacing.formats.join(', ')}` : ''}. Its
                files are moved out of the library, not deleted — and only if every track arrives
                and what arrives is better, or as good with the tracks it is missing.
              </Text>
            </Stack>
          </div>
        ) : null}

        {download.status === 'idle' || download.status === 'asking' ? (
          <TrackList state={detail} />
        ) : null}

        <div role="status" aria-live="polite" aria-busy={asking || working}>
          {download.status === 'error' ? (
            <Stack direction="column" gap={4} align="start">
              <Badge tone="danger">The download could not start</Badge>
              <Text size="sm" tone="tertiary">
                {download.message}
              </Text>
            </Stack>
          ) : null}

          {download.status === 'refused' && download.replacement !== null ? (
            <ReplacementResult replacement={download.replacement} filed={false} />
          ) : null}

          {download.status === 'job' ? <JobResult job={download.job} /> : null}
        </div>
      </Stack>
    </Dialog>
  )
}

/** What a started download is doing now, and — once it is over — what it did. */
export function JobResult({ job }: { readonly job: DownloadJob }) {
  const state = jobState(job)
  const line = jobLine(job)
  const result = job.result

  return (
    <Stack direction="column" gap={12}>
      <Stack gap={8} align="center" wrap>
        <Badge tone={state.tone}>{state.label}</Badge>
        {line !== null ? (
          <Text size="sm" tone="tertiary">
            {line}
          </Text>
        ) : null}
      </Stack>

      {result?.download != null ? <Result result={result.download} /> : null}
      {result?.replacement != null ? (
        <ReplacementResult
          replacement={result.replacement}
          filed={(result.filing?.filed ?? 0) > 0}
        />
      ) : null}
      {result?.filing != null ? <FilingResult filing={result.filing} /> : null}
    </Stack>
  )
}

function TrackList({
  state,
}: {
  readonly state: ReturnType<typeof useApiQuery<components['schemas']['AlbumBody']>>
}) {
  if (state.status === 'loading') {
    return (
      <Text tone="tertiary" role="status">
        Reading the track list…
      </Text>
    )
  }

  if (state.status === 'error') {
    return (
      <Stack direction="column" gap={4} align="start" role="status">
        <Badge tone="danger">Could not read the track list</Badge>
        <Text size="sm" tone="tertiary">
          {state.message}
        </Text>
      </Stack>
    )
  }

  return (
    /*
      tabIndex, so a keyboard can reach the overflow. The rows are text — no
      focusable descendant — and a scroll container without one is a box set's
      track list that only a mouse can read. Dialog.tsx pays for the same lesson
      in its own source; axe calls it `scrollable-region-focusable`.
    */
    // biome-ignore lint/a11y/noNoninteractiveTabindex: a scrollable region with no focusable content must be focusable, or its overflow is unreachable by keyboard
    <div className={styles.scroll} tabIndex={0}>
      <Table density="compact">
        <caption className={styles.caption}>
          <Text size="xs" tone="tertiary">
            {state.data.tracks.length} track{state.data.tracks.length === 1 ? '' : 's'}
          </Text>
        </caption>
        <thead>
          <tr>
            <TableHeaderCell numeric>#</TableHeaderCell>
            <TableHeaderCell>Title</TableHeaderCell>
            <TableHeaderCell numeric>Length</TableHeaderCell>
          </tr>
        </thead>
        <tbody>
          {state.data.tracks.map((track) => (
            <tr key={track.id}>
              <TableCell numeric>
                <Text size="xs" family="mono" tone="tertiary">
                  {state.data.discCount > 1 ? `${track.disc}-${track.position}` : track.position}
                </Text>
              </TableCell>
              <TableCell>
                <Stack gap={8} align="center" wrap>
                  <Text size="sm">{track.title}</Text>
                  {track.available ? null : (
                    <Badge tone="warning" size="sm">
                      Not offered
                    </Badge>
                  )}
                </Stack>
              </TableCell>
              <TableCell numeric>
                <Text size="xs" family="mono" tone="tertiary">
                  {duration(track.durationMs == null ? null : track.durationMs / 1000) ?? '—'}
                </Text>
              </TableCell>
            </tr>
          ))}
        </tbody>
      </Table>
    </div>
  )
}

/**
 * What actually happened, per track.
 *
 * Per track rather than a total, because the API deliberately does not fail an
 * album over one track: a compilation with one unlicensed song is still eleven
 * songs worth having, and the only way to know which is which is to say so.
 */
function Result({ result }: { readonly result: AlbumDownload }) {
  /*
    Asked of the whole set, not of each row. AlbumDownload carries no disc
    count, so a per-track `discNumber > 1` prints "1, 2, 3" for disc one and
    "2-1, 2-2" for disc two in the same column — two numbering schemes in one
    table. TrackList gets this right from the album; this is the same question
    asked of what came back.
  */
  const multiDisc = result.tracks.some((track) => track.discNumber > 1)

  return (
    <Stack direction="column" gap={8} align="start">
      <Stack gap={8} align="center" wrap>
        <Badge tone={result.downloaded === 0 ? 'warning' : 'success'}>
          {downloadSummary(result)}
        </Badge>
        <Text size="xs" tone="tertiary" family="mono">
          {result.folder}
        </Text>
      </Stack>

      {/* biome-ignore lint/a11y/noNoninteractiveTabindex: see TrackList — the overflow is unreachable by keyboard without it */}
      <div className={styles.scroll} tabIndex={0}>
        <Table density="compact">
          <thead>
            <tr>
              <TableHeaderCell numeric>#</TableHeaderCell>
              <TableHeaderCell>Title</TableHeaderCell>
              <TableHeaderCell>Outcome</TableHeaderCell>
              <TableHeaderCell>Quality</TableHeaderCell>
              <TableHeaderCell numeric>Size</TableHeaderCell>
            </tr>
          </thead>
          <tbody>
            {result.tracks.map((track) => {
              const outcome = OUTCOMES[track.outcome]

              return (
                <tr key={track.trackId}>
                  <TableCell numeric>
                    <Text size="xs" family="mono" tone="tertiary">
                      {multiDisc ? `${track.discNumber}-${track.trackNumber}` : track.trackNumber}
                    </Text>
                  </TableCell>
                  <TableCell>
                    <Text size="sm">{track.title}</Text>
                  </TableCell>
                  <TableCell>
                    <Stack gap={8} align="center" wrap>
                      <Badge tone={outcome.tone} size="sm">
                        {outcome.label}
                      </Badge>
                      {track.detail != null ? (
                        <Text size="xs" tone="tertiary">
                          {track.detail}
                        </Text>
                      ) : null}
                    </Stack>
                  </TableCell>
                  {/*
                    What was SERVED, not what was asked for. Qobuz give the best
                    encoding a release has up to the request, so a 24/192 ask
                    against a CD master returns 16/44.1 — and the album's
                    advertised ceiling above is the wrong number to show here.
                    Reporting the request as the result is how a library ends up
                    believing it holds hi-res.
                  */}
                  <TableCell>
                    <Text size="xs" family="mono" tone="tertiary">
                      {qualityLabel(track.quality) ?? '—'}
                    </Text>
                  </TableCell>
                  <TableCell numeric>
                    <Text size="xs" family="mono" tone="tertiary">
                      {fileSize(track.sizeBytes) ?? '—'}
                    </Text>
                  </TableCell>
                </tr>
              )
            })}
          </tbody>
        </Table>
      </div>
    </Stack>
  )
}

/**
 * What happened to the album this download was meant to replace.
 *
 * Every outcome gets a sentence, including the ones that did nothing, because
 * "downloaded" and "downloaded and replaced" leave the library in states a
 * person has to act on differently — two copies against one — and the difference
 * is invisible from the download summary alone. The API's own `detail` is
 * shown verbatim rather than re-worded here: it is the only place that knows
 * which of the four refusals happened and with what numbers.
 */
function ReplacementResult({
  replacement,
  filed,
}: {
  readonly replacement: AlbumReplacement
  readonly filed: boolean
}) {
  const replaced = replacement.archived > 0

  return (
    <Stack direction="column" gap={4} align="start">
      <Badge tone={replaced ? 'success' : 'warning'}>
        {replaced
          ? `Replaced — ${replacement.archived} file${replacement.archived === 1 ? '' : 's'} moved out of the library`
          : 'Nothing was replaced'}
      </Badge>

      {replaced ? (
        <Text size="sm" tone="tertiary">
          The old album is at <code>{replacement.archivedTo}</code>, keeping its folders — move it
          back to undo this.{filed ? null : ' Run a library scan to catalogue what replaced it.'}
        </Text>
      ) : (
        <Text size="sm" tone="tertiary">
          {replacement.detail}
        </Text>
      )}
    </Stack>
  )
}

/**
 * Where the download went in the catalogue (ADR 0011): filed under the album
 * the shop named, with its tags written — or why it was left for the passes.
 */
function FilingResult({ filing }: { readonly filing: AlbumFiling }) {
  return (
    <Stack direction="column" gap={4} align="start">
      <Text size="sm">{filingSummary(filing)}</Text>
      <Stack gap={8} align="center" wrap>
        <Text size="xs" tone="tertiary" family="mono">
          {filing.folder}
        </Text>
        {filing.albumId !== null && filing.filed > 0 ? (
          <Link to="/library/albums/$albumId" params={{ albumId: filing.albumId }}>
            <Text size="sm">Open the album</Text>
          </Link>
        ) : null}
      </Stack>
    </Stack>
  )
}
