import type {
  Credit,
  CreditedSong,
  CreditGroup,
  HistoryEntry,
  JournalKind,
  PartialDate,
  TagField,
  TagPlan,
  WriteOutcome,
} from '../../api/albums.ts'

const SECONDS_PER_MINUTE = 60
const SECONDS_PER_HOUR = 3600
const SECONDS_PER_DAY = 86_400

/** Seconds in a .NET TimeSpan text: "00:09:27", "1.02:03:04", "00:00:05.5". */
export function durationSeconds(text: string): number {
  const [daysPart, clock] =
    text.includes('.') && text.indexOf('.') < text.indexOf(':')
      ? [text.slice(0, text.indexOf('.')), text.slice(text.indexOf('.') + 1)]
      : ['0', text]
  const [hours = 0, minutes = 0, seconds = 0] = (clock ?? '').split(':').map(Number)
  return (
    Number(daysPart) * SECONDS_PER_DAY +
    hours * SECONDS_PER_HOUR +
    minutes * SECONDS_PER_MINUTE +
    Math.round(seconds)
  )
}

/** "9:27", or "1:16:05" from an hour up. */
export function clockText(totalSeconds: number): string {
  const hours = Math.floor(totalSeconds / SECONDS_PER_HOUR)
  const minutes = Math.floor((totalSeconds % SECONDS_PER_HOUR) / SECONDS_PER_MINUTE)
  const seconds = totalSeconds % SECONDS_PER_MINUTE
  const pad = (value: number) => String(value).padStart(2, '0')
  return hours > 0 ? `${hours}:${pad(minutes)}:${pad(seconds)}` : `${minutes}:${pad(seconds)}`
}

export const durationText = (text: string | null): string =>
  text === null ? '' : clockText(durationSeconds(text))

export const plural = (count: number, one: string, many = `${one}s`): string =>
  `${count} ${count === 1 ? one : many}`

/** "2022", "2022-01", "2022-01-01": a date is as complete as it was stated. */
export function dateText(date: PartialDate | null): string {
  if (date === null) return ''
  const pad = (value: number) => String(value).padStart(2, '0')
  return [
    String(date.year),
    date.month === null ? null : pad(date.month),
    date.day === null ? null : pad(date.day),
  ]
    .filter((part) => part !== null)
    .join('-')
}

/** Values the list inputs show: several joined with "; ", as the tag editor does. */
export const LIST_SEPARATOR = '; '
export const joinValues = (values: readonly string[]): string => values.join(LIST_SEPARATOR)
export const splitValues = (text: string): string[] =>
  text
    .split(';')
    .map((value) => value.trim())
    .filter((value) => value !== '')

const capitalised = (text: string) => text.charAt(0).toLocaleUpperCase() + text.slice(1)

/** "Tenor saxophone" for a performer's instrument, "Producer" for any other part. */
export function roleName(credit: Credit): string {
  const isPerformer = credit.role.toLowerCase() === 'performer'
  return capitalised(isPerformer && credit.subRole ? credit.subRole : credit.role)
}

/** The credits of one line-up by role, in the order the roles first appear. */
export function creditsByRole(credits: readonly Credit[]): { role: string; people: Credit[] }[] {
  const roles = new Map<string, Credit[]>()
  for (const credit of credits) {
    const role = roleName(credit)
    roles.set(role, [...(roles.get(role) ?? []), credit])
  }
  return [...roles].map(([role, people]) => ({ role, people }))
}

/** "Track 6", "Tracks 7 and 8", "Tracks 1 to 5": a group's songs by their numbers where they have them. */
export function groupHeading(group: CreditGroup): string {
  const numbers = group.songs.map((song: CreditedSong) => song.track)
  if (numbers.length === 0 || numbers.some((number) => number === null)) {
    return group.songs.map((song) => song.title).join(', ')
  }
  const [first, ...rest] = numbers as number[]
  const last = rest.at(-1)
  if (last === undefined) return `Track ${first}`
  return rest.length === 1 ? `Tracks ${first} and ${last}` : `Tracks ${first} to ${last}`
}

const JOURNAL_TITLES: Record<JournalKind, string> = {
  TagsWritten: 'Tags written',
  Renamed: 'Renamed',
  Trashed: 'Trashed',
  Uploaded: 'Uploaded',
}

export const eventTitle = (entry: HistoryEntry): string =>
  entry.isUndone ? `${JOURNAL_TITLES[entry.kind]} (undone)` : JOURNAL_TITLES[entry.kind]

/** What stepping back to `entry` reverts: it and every newer entry still standing. Newest first in `history`. */
export function undoableFrom(
  history: readonly HistoryEntry[],
  entry: HistoryEntry,
): HistoryEntry[] {
  const index = history.findIndex((candidate) => candidate.id === entry.id)
  return history.slice(0, index + 1).filter((each) => !each.isUndone && !each.isDryRun)
}

export function dayText(atUtc: string, now: Date): string {
  const at = new Date(atUtc)
  const sameDay = (a: Date, b: Date) => a.toDateString() === b.toDateString()
  if (sameDay(at, now)) return 'Today'
  const label = at.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })
  return at.getFullYear() === now.getFullYear() ? label : `${label} ${at.getFullYear()}`
}

export const timeText = (atUtc: string): string =>
  new Date(atUtc).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })

export function outcomeOf(outcome: WriteOutcome): 'Written' | 'DryRun' | 'NothingToDo' {
  if (outcome === 0) return 'Written'
  if (outcome === 1) return 'DryRun'
  if (outcome === 2) return 'NothingToDo'
  return outcome
}

const FIELD_NAMES: Record<TagField, string> = {
  Title: 'Title',
  Artist: 'Artist',
  Album: 'Album',
  AlbumArtist: 'Album artist',
  Composer: 'Composer',
  Genre: 'Genres',
  Date: 'Released',
  Track: 'Track',
  Disc: 'Disc',
  TitleSort: 'Title sort',
  ArtistSort: 'Artist sort',
  AlbumSort: 'Sort as',
  AlbumArtistSort: 'Album artist sort',
  Label: 'Label',
  Comment: 'Comment',
  ReleaseId: 'Release id',
  RecordingId: 'Recording id',
}

/** "Genres on 9 files; Title on 1 file": which fields move, and how many files each moves in. */
export function planSummary(plan: TagPlan): string {
  const counts = new Map<TagField, number>()
  for (const file of plan.files) {
    for (const change of file.changes) counts.set(change.field, (counts.get(change.field) ?? 0) + 1)
  }
  return [...counts]
    .map(([field, count]) => `${FIELD_NAMES[field]} on ${plural(count, 'file')}`)
    .join('; ')
}
