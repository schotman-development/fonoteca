/** Seconds in a .NET TimeSpan text ("00:04:28.5", "1.02:00:00"); 0 where there is none. */
export function secondsOf(span: string | null | undefined): number {
  if (!span) return 0
  const [dayPart, rest] =
    span.includes('.') && span.indexOf('.') < span.indexOf(':') ? span.split(/\.(.+)/) : ['0', span]
  const [hours = '0', minutes = '0', seconds = '0'] = (rest ?? '').split(':')
  return Number(dayPart) * 86_400 + Number(hours) * 3600 + Number(minutes) * 60 + Number(seconds)
}

/** "4:28" for a song, "1:02:03" past an hour. */
export function clock(span: string | null | undefined): string {
  if (!span) return '–'
  const total = Math.round(secondsOf(span))
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor((total % 3600) / 60)
  const seconds = String(total % 60).padStart(2, '0')
  return hours > 0
    ? `${hours}:${String(minutes).padStart(2, '0')}:${seconds}`
    : `${minutes}:${seconds}`
}

/** "1 h 11 min" for a folder's length. */
export function spoken(span: string | null | undefined): string {
  const minutes = Math.round(secondsOf(span) / 60)
  return minutes >= 60 ? `${Math.floor(minutes / 60)} h ${minutes % 60} min` : `${minutes} min`
}

export function gigabytes(bytes: number): string {
  return `${Math.round(bytes / 1e9).toLocaleString('en')} GB`
}

export function plural(count: number, one: string, many = `${one}s`): string {
  return `${count.toLocaleString('en')} ${count === 1 ? one : many}`
}

/** "Friday 4 December", with the year where it is not this one. */
export function dayLabel(isoDate: string, today: Date): string {
  const date = new Date(`${isoDate}T00:00:00Z`)
  const label = date.toLocaleDateString('en-GB', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    timeZone: 'UTC',
  })
  return date.getUTCFullYear() === today.getUTCFullYear()
    ? label
    : `${label} ${date.getUTCFullYear()}`
}

/** "28 November". */
export function dayOnly(isoDateTime: string): string {
  return new Date(isoDateTime).toLocaleDateString('en-GB', { day: 'numeric', month: 'long' })
}

/** "24 questions wait: 14 unidentified folders, 4 duplicates and 1 damaged file." */
export function needsYouSentence(counts: Readonly<Record<string, number>>): string {
  const parts = [
    counts.Unidentified && plural(counts.Unidentified, 'unidentified folder'),
    counts.Duplicates && plural(counts.Duplicates, 'duplicate'),
    counts.Incomplete && plural(counts.Incomplete, 'incomplete album'),
    counts.Upgrades && plural(counts.Upgrades, 'upgrade'),
    counts.Damaged && plural(counts.Damaged, 'damaged file'),
  ].filter((part): part is string => Boolean(part))
  const total = Object.values(counts).reduce((sum, count) => sum + count, 0)
  if (total === 0) return 'Nothing waits for you.'
  const list = parts.length > 1 ? `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}` : parts[0]
  return `${plural(total, 'question')} ${total === 1 ? 'waits' : 'wait'}: ${list}.`
}

export type CalendarGroup<T> = { readonly day: string; readonly items: readonly T[] }

/** Consecutive runs of one date, so the order the server gave stays. */
export function byDay<T extends { readonly date: string }>(
  items: readonly T[],
): CalendarGroup<T>[] {
  const groups: { day: string; items: T[] }[] = []
  for (const item of items) {
    const last = groups.at(-1)
    if (last?.day === item.date) last.items.push(item)
    else groups.push({ day: item.date, items: [item] })
  }
  return groups
}
