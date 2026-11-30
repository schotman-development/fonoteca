import type { components } from '@fonoteca/api-client'

type ProviderInfo = components['schemas']['ProviderInfo']
type OfferedQuality = Pick<
  components['schemas']['OfferedQualityBody'],
  'lossless' | 'bitDepth' | 'sampleRateHz' | 'codec' | 'bitrateKbps'
>
type MissingRecord = components['schemas']['MissingRecord']
type TrackOutcome = components['schemas']['TrackOutcome']
type DownloadJob = components['schemas']['DownloadJobResponse']

/**
 * The English half of the acquisition screen.
 *
 * Imports no React and no stylesheet, so it runs under `node --test` — the same
 * reason `seating.ts` and `openQuestions.ts` are separate files. What lives here
 * is everything a test can assert without a browser: what a provider can do
 * right now, what a quality claim reads as, what an outcome means.
 *
 * The readiness rule is the one worth the file on its own. A provider fails in
 * four places that look identical from a component — one nobody configured, one
 * that cannot be reached, one that searches but cannot download, and one with
 * nowhere to put the bytes — and only the last is obvious from the symptom.
 */

/**
 * What a provider claims the audio is, in the words a person reads.
 *
 * A claim and never a measurement: a provider states a ceiling, and what
 * actually arrives is measured after. Reporting the claim as though it were the
 * result is how a library ends up believing it holds hi-res.
 */
export function qualityLabel(quality: OfferedQuality | null | undefined): string | null {
  if (quality == null) return null

  if (!quality.lossless) {
    const codec = quality.codec?.toUpperCase()
    const parts = [codec, quality.bitrateKbps == null ? null : `${quality.bitrateKbps} kbps`]

    return parts.filter(Boolean).join(' ') || 'Lossy'
  }

  const parts: string[] = []
  if (quality.bitDepth != null) parts.push(`${quality.bitDepth}-bit`)
  if (quality.sampleRateHz != null) parts.push(`${quality.sampleRateHz / 1000} kHz`)

  return parts.length > 0 ? parts.join(' / ') : 'Lossless'
}

export type Readiness =
  | { readonly kind: 'ready'; readonly detail: string }
  | { readonly kind: 'browse-only'; readonly detail: string; readonly settings: readonly string[] }
  | { readonly kind: 'unreachable'; readonly detail: string; readonly settings: readonly string[] }
  | { readonly kind: 'unconfigured'; readonly detail: string; readonly settings: readonly string[] }

/**
 * What a provider can currently do, and what to set if the answer is "less than
 * you wanted".
 *
 * Four states rather than a boolean, because the middle ones are real and are
 * the ones nobody expects: a provider with no download credentials searches
 * perfectly until the moment somebody presses Download, and reporting that as
 * "configured" is what makes the failure arrive at the worst possible time.
 */
export function readiness(provider: ProviderInfo): Readiness {
  const where = [
    `Fonoteca__Acquisition__Providers__${provider.id}__Url`,
    `Fonoteca__Acquisition__Providers__${provider.id}__Token`,
  ]

  if (provider.problem != null) {
    return {
      kind: 'unreachable',
      detail: `${provider.name} did not answer: ${provider.problem}`,
      settings: where,
    }
  }

  if (!provider.configured) {
    return {
      kind: 'unconfigured',
      detail: `${provider.name} is running but has no credentials, so nothing can be searched or downloaded.`,
      settings: [`The credentials of the ${provider.name} provider service`],
    }
  }

  if (!provider.canDownload) {
    return {
      kind: 'browse-only',
      detail: `Searching works. ${provider.name} cannot download without its signing secret.`,
      settings: [`The signing secret of the ${provider.name} provider service`],
    }
  }

  return { kind: 'ready', detail: `${provider.name} is ready.` }
}

export const OUTCOMES: Readonly<
  Record<TrackOutcome, { readonly label: string; readonly tone: 'success' | 'neutral' | 'danger' }>
> = {
  Downloaded: { label: 'Downloaded', tone: 'success' },
  Skipped: { label: 'Skipped', tone: 'neutral' },
  Failed: { label: 'Failed', tone: 'danger' },
}

/** `3:42`, from whole seconds. A provider's stated length, which is a claim rather than a measurement. */
export function duration(seconds: number | null | undefined): string | null {
  if (seconds == null || !Number.isFinite(seconds) || seconds < 0) return null

  const minutes = Math.floor(seconds / 60)
  const remainder = Math.floor(seconds % 60)

  return `${minutes}:${remainder.toString().padStart(2, '0')}`
}

/**
 * Bytes, at one decimal place, in the units a person reads.
 *
 * Binary units against decimal labels is the usual fudge here and it is not
 * worth the argument: what this number is for is "did a whole album arrive",
 * and 1000 versus 1024 never changes that answer.
 */
export function fileSize(bytes: number | null | undefined): string | null {
  if (bytes == null || !Number.isFinite(bytes) || bytes < 0) return null
  if (bytes < 1000) return `${bytes} B`

  const units = ['kB', 'MB', 'GB', 'TB']
  let value = bytes / 1000
  let unit = 0

  while (value >= 1000 && unit < units.length - 1) {
    value /= 1000
    unit += 1
  }

  return `${value.toFixed(1)} ${units[unit]}`
}

/**
 * One line summarising a finished download.
 *
 * Built here rather than in the component because it has to stay honest about
 * three different numbers — what was fetched, what was already there, and what
 * the album actually has. A download reporting "12 tracks" when eleven were
 * skipped and Qobuz lists fourteen is three lies in one sentence.
 */
export function downloadSummary(result: {
  readonly downloaded: number
  readonly trackCount: number
  readonly tracks: readonly { readonly outcome: TrackOutcome }[]
}): string {
  const failed = result.tracks.filter((track) => track.outcome === 'Failed').length
  const skipped = result.tracks.filter((track) => track.outcome === 'Skipped').length

  const parts = [`${result.downloaded} of ${result.trackCount} downloaded`]
  if (skipped > 0) parts.push(`${skipped} skipped`)
  if (failed > 0) parts.push(`${failed} failed`)

  return parts.join(', ')
}

/**
 * What filing a download in the catalogue did, in a sentence (ADR 0011): how
 * many files were filed, and whether their tags were written — or, where
 * nothing was filed, why not.
 */
export function filingSummary(filing: {
  readonly filed: number
  readonly kept: number
  readonly tagsWritten: number
  readonly tagsNotWritten: number
  readonly why: string | null
}): string {
  if (filing.filed === 0) return filing.why ?? 'Nothing was filed in the catalogue.'

  const parts = [`Filed in the catalogue: ${filing.filed} file${filing.filed === 1 ? '' : 's'}.`]

  if (filing.kept > 0) {
    parts.push(`${filing.kept} kept as ${filing.kept === 1 ? 'it was' : 'they were'}.`)
  }

  if (filing.why !== null) parts.push(filing.why)
  else if (filing.tagsNotWritten > 0) {
    parts.push(
      `Tags written to ${filing.tagsWritten}, not to ${filing.tagsNotWritten} — the log says why.`,
    )
  } else parts.push(`Tags written to ${filing.tagsWritten}.`)

  return parts.join(' ')
}

/**
 * Every row not wanting a missing record has to change: the one shown and every
 * other shop product folded into it (`also`) — a hi-res and a CD-quality edition
 * of one record are two rows underneath, and turning off only the first would
 * leave the second on the shelf.
 */
export function unwantedRows(record: MissingRecord): readonly string[] {
  return [record.releaseGroupId, ...(record.also ?? [])]
}

type JobState = { readonly label: string; readonly tone: 'info' | 'success' | 'danger' | 'neutral'; readonly active: boolean }

/** What a download is doing, in a word, and whether it is still going. */
const JOB_STATES: Readonly<Record<string, JobState>> = {
  Queued: { label: 'Queued', tone: 'info', active: true },
  Preparing: { label: 'Preparing', tone: 'info', active: true },
  Importing: { label: 'Importing', tone: 'info', active: true },
  Done: { label: 'Done', tone: 'success', active: false },
  Failed: { label: 'Failed', tone: 'danger', active: false },
  Cancelled: { label: 'Cancelled', tone: 'neutral', active: false },
}

/** A state the server names that this client does not know is shown as it came and treated as over. */
export function jobState(job: Pick<DownloadJob, 'state'>): JobState {
  return JOB_STATES[job.state] ?? { label: job.state, tone: 'neutral', active: false }
}

export function isActive(job: Pick<DownloadJob, 'state'>): boolean {
  return jobState(job).active
}

/**
 * One line about a download in flight: what it is waiting on, from what the
 * server said, or a percentage while a provider prepares.
 */
export function jobLine(job: Pick<DownloadJob, 'state' | 'progress' | 'message'>): string | null {
  if (job.message != null && job.message.length > 0) return job.message
  if (job.state === 'Preparing') return `${Math.round(job.progress * 100)}%`
  if (job.state === 'Queued') return 'Waiting to start.'
  if (job.state === 'Importing') return 'Copying into the library.'

  return null
}
