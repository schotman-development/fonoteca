import type { SmartCondition, SmartField, SmartGroup, SmartRules } from '../../api/playlists.ts'

export const ORDERS: readonly { readonly value: string; readonly label: string }[] = [
  { value: 'random', label: 'Random' },
  { value: 'title', label: 'Title' },
  { value: 'artist', label: 'Artist' },
  { value: 'album', label: 'Album' },
  { value: 'year', label: 'Year' },
  { value: 'newest', label: 'Newest added' },
  { value: 'oldest', label: 'Oldest added' },
]

export const LIMITS: readonly number[] = [25, 50, 100, 250, 500, 1000]

const OPERATOR_LABELS: Record<string, string> = {
  is: 'is',
  isNot: 'is not',
  contains: 'contains',
  doesNotContain: 'does not contain',
  isAnyOf: 'is any of',
  isNoneOf: 'is none of',
  atLeast: 'is at least',
  atMost: 'is at most',
  inTheLast: 'in the last (days)',
}

export const operatorLabel = (operator: string) => OPERATOR_LABELS[operator] ?? operator

/** The operators that take several values, shown as chips. */
export const takesSeveral = (operator: string) => operator === 'isAnyOf' || operator === 'isNoneOf'

export function emptyRules(seed: number): SmartRules {
  return { where: { match: 'All', conditions: [], groups: [] }, order: 'title', limit: null, seed }
}

export function conditionFor(field: SmartField): SmartCondition {
  return { field: field.id, operator: field.operators[0] ?? 'is', values: [] }
}

/** A condition with nothing to test cannot be run, so it waits in the editor. */
export const isComplete = (condition: SmartCondition) =>
  condition.values.length > 0 && condition.values.every((value) => value.trim() !== '')

export const withoutIncomplete = (rules: SmartRules): SmartRules => ({
  ...rules,
  where: { ...rules.where, conditions: rules.where.conditions.filter(isComplete) },
})

/** Groups and "any" are in files written elsewhere; the editor keeps them but edits the top level only. */
export const hasStructureBeyondTopLevel = (group: SmartGroup) =>
  group.match === 'Any' || group.groups.length > 0

export const sameRules = (a: SmartRules, b: SmartRules) => JSON.stringify(a) === JSON.stringify(b)

/** The server may spell the enum either way; the editor only ever reads "Any". */
export function normalised(rules: SmartRules): SmartRules {
  const group = (source: SmartGroup): SmartGroup => ({
    match: String(source.match).toLowerCase() === 'any' ? 'Any' : 'All',
    conditions: source.conditions,
    groups: source.groups.map(group),
  })
  return { ...rules, where: group(rules.where) }
}

export function replaceAt<T>(items: readonly T[], index: number, next: T): T[] {
  return items.map((item, at) => (at === index ? next : item))
}

export const removeAt = <T>(items: readonly T[], index: number): T[] =>
  items.filter((_, at) => at !== index)
