import type { PlaylistItem } from '../../api/playlists.ts'

const SECONDS_PER_MINUTE = 60
const MINUTES_PER_HOUR = 60

/** A song's length as "4:08"; empty where the file kept none. */
export function trackLength(seconds: number | null): string {
  if (seconds === null) return ''
  const minutes = Math.floor(seconds / SECONDS_PER_MINUTE)
  return `${minutes}:${String(seconds % SECONDS_PER_MINUTE).padStart(2, '0')}`
}

/** A playlist's whole length as "5 h 59 min", or "44 min" under the hour. */
export function totalLength(seconds: number): string {
  const totalMinutes = Math.round(seconds / SECONDS_PER_MINUTE)
  const hours = Math.floor(totalMinutes / MINUTES_PER_HOUR)
  const minutes = totalMinutes % MINUTES_PER_HOUR
  return hours === 0 ? `${minutes} min` : `${hours} h ${minutes} min`
}

export const tracksOf = (count: number) =>
  `${count.toLocaleString('en-GB')} ${count === 1 ? 'track' : 'tracks'}`

/** "114 tracks · 5 h 59 min", led by "Smart" for a smart playlist. */
export function summaryOf(
  item: Pick<PlaylistItem, 'isSmart' | 'songCount' | 'durationSeconds'>,
): string {
  const facts = `${tracksOf(item.songCount)} · ${totalLength(item.durationSeconds)}`
  return item.isSmart ? `Smart · ${facts}` : facts
}

/** "19 Nov"; the year only when it is not this one. */
export function shortDate(iso: string, now: Date = new Date()): string {
  const date = new Date(iso)
  const day = date.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })
  return date.getFullYear() === now.getFullYear() ? day : `${day} ${date.getFullYear()}`
}

/** The note at the right of a row: smart playlists keep themselves up to date, files carry a date. */
export function noteOf(item: Pick<PlaylistItem, 'isSmart' | 'changed'>, now?: Date): string {
  return item.isSmart ? 'Kept up to date' : `Updated ${shortDate(item.changed, now)}`
}

export const missingOf = (count: number) => `${count.toLocaleString('en-GB')} missing`
