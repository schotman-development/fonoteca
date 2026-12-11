/** Filter and sort of the works list live in the address, so Back lands on the list as it was left. */
export type WorkSearch = { readonly q?: string; readonly sort?: string }

export const WORK_SORTS = [
  { value: 'title', label: 'Title', server: 'Title' },
  { value: 'recordings', label: 'Most recordings', server: 'MostRecordings' },
] as const

export function parseWorkSearch(raw: Record<string, unknown>): WorkSearch {
  const q = typeof raw.q === 'string' && raw.q !== '' ? raw.q : undefined
  const sort = WORK_SORTS.find((choice) => choice.value === raw.sort && choice.value !== 'title')
  return { ...(q ? { q } : {}), ...(sort ? { sort: sort.value } : {}) }
}

export const serverSort = (search: WorkSearch): string =>
  WORK_SORTS.find((choice) => choice.value === search.sort)?.server ?? 'Title'

/** "1 recording", "2 recordings". */
export const recordingsText = (count: number): string =>
  `${count.toLocaleString('en')} recording${count === 1 ? '' : 's'}`
