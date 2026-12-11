import type { DownloadJob, DownloadStateName, SearchHit, WantedAlbum } from '../../api/find.ts'
import { DOWNLOAD_STATES } from '../../api/find.ts'

const SEPARATOR = ' · '
const KIND_LABEL = { Artist: 'Artist', Album: 'Album', Song: 'Track', Work: 'Work' } as const

export function downloadState(job: Pick<DownloadJob, 'state'>): DownloadStateName {
  return typeof job.state === 'number' ? (DOWNLOAD_STATES[job.state] ?? 'Failed') : job.state
}

/** "Type · detail", from only what the library holds about the hit. */
export function searchDetail(hit: SearchHit): string {
  const parts: string[] = [KIND_LABEL[hit.kind]]
  if (hit.kind === 'Artist') {
    if (hit.count !== null) parts.push(`${hit.count} ${hit.count === 1 ? 'album' : 'albums'}`)
  } else if (hit.kind === 'Song') {
    const onAlbum = hit.album ? `on ${hit.album}${hit.year ? ` (${hit.year})` : ''}` : null
    parts.push([hit.artist, onAlbum].filter(Boolean).join(', '))
  } else {
    if (hit.artist) parts.push(hit.artist)
    if (hit.kind === 'Album' && hit.year) parts.push(String(hit.year))
    if (hit.releaseTypes.some((type) => type.toLowerCase() === 'live')) parts.push('Live')
  }
  return parts.filter(Boolean).join(SEPARATOR)
}

/** Where a hit opens; a work has no page yet. */
export function searchTarget(hit: SearchHit): string | undefined {
  if (hit.kind === 'Artist' && hit.id) return `/artists/${hit.id}`
  if (hit.kind === 'Album' && hit.id) return `/albums/${hit.id}`
  if (hit.kind === 'Song' && hit.albumId) return `/albums/${hit.albumId}`
  return undefined
}

export function wantedWhy(album: WantedAlbum): string {
  if (album.reason === 'Upgrade')
    return `Upgrade, you hold ${album.upgrade?.heldFormat ?? 'a lower quality'}`
  if (album.reason === 'Requested') return 'Not in your library, you asked for it'
  return 'Not in your library, by an artist you follow'
}

export function wantedKey(album: WantedAlbum): string {
  return `${album.artist}\u0000${album.title}`
}

/** The offer the row opens: the first one a provider can download, else the first. */
export function bestOffer(album: WantedAlbum) {
  return album.offers.find((offer) => offer.canDownload) ?? album.offers[0]
}

export function formatBytes(bytes: number): string {
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let value = bytes
  let unit = 0
  while (value >= 1000 && unit < units.length - 1) {
    value /= 1000
    unit += 1
  }
  return `${value.toFixed(unit < 2 ? 0 : 1)} ${units[unit]}`
}

export function formatEta(seconds: number): string {
  if (seconds < 60) return 'under a minute left'
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `${minutes} min left`
  return `${Math.floor(minutes / 60)} h ${minutes % 60} min left`
}

export function formatDuration(milliseconds: number | null): string {
  if (milliseconds === null) return ''
  const total = Math.round(milliseconds / 1000)
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`
}

const pad = (value: number) => String(value).padStart(2, '0')

export function clockTime(iso: string): string {
  const date = new Date(iso)
  return `${pad(date.getHours())}:${pad(date.getMinutes())}`
}

const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

function startOfDay(date: Date): number {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()
}

/** Today, Yesterday, the weekday within a week, else the date. */
export function dayLabel(date: Date, now: Date): string {
  const days = Math.round((startOfDay(now) - startOfDay(date)) / 86_400_000)
  if (days <= 0) return 'Today'
  if (days === 1) return 'Yesterday'
  if (days < 7) return WEEKDAYS[date.getDay()] ?? ''
  return date.toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' })
}

/** "Today 11:20", "Yesterday", a weekday. */
export function finishedNote(iso: string, now: Date): string {
  const date = new Date(iso)
  const label = dayLabel(date, now)
  return label === 'Today' ? `Today ${clockTime(iso)}` : label
}

/** "Artist / Album (year)", the folder a job lands in. */
export function landingFolder(job: DownloadJob): string {
  return `${job.artist} / ${job.title}${job.year ? ` (${job.year})` : ''}`
}

/** A .NET TimeSpan as the server writes it ("00:25:10", "1.02:00:00") in a person's words. */
export function spanLabel(span: string | null): string | null {
  const match = span?.match(/^(?:(\d+)\.)?(\d+):(\d+):(\d+)/)
  if (!match) return null
  const minutes = Number(match[1] ?? 0) * 1440 + Number(match[2]) * 60 + Number(match[3])
  if (minutes < 1) return 'under a minute'
  return minutes < 60
    ? `about ${minutes} min`
    : `about ${Math.floor(minutes / 60)} h ${minutes % 60} min`
}

const STEP_LABEL: Readonly<Record<string, string>> = {
  Scan: 'Scanning the library',
  Identify: 'Identifying files',
  Enrich: 'Enriching the catalogue',
  Attribute: 'Matching albums',
  Probe: 'Probing audio',
  Analyze: 'Analyzing audio',
  'Write tags': 'Writing tags',
}

export const stepLabel = (pass: string): string => STEP_LABEL[pass] ?? pass

/** Where a "Show" follow-up leads: the album, else the folder in Files. */
export function showTarget(
  scope: { kind: string; id: string } | null,
  targetId: string | undefined,
): string {
  if (scope?.kind === 'Album') return `/albums/${scope.id}`
  const folder = scope?.id ?? targetId
  return folder ? `/files/${encodeURIComponent(folder)}` : '/files'
}
