import type { WorkCredit } from '../../api/works.ts'

/** One line per role, in the order the roles first appear: "Composer: A, B". */
export function creditLines(credits: readonly WorkCredit[]): { role: string; names: string }[] {
  const byRole = new Map<string, string[]>()
  for (const credit of credits) {
    byRole.set(credit.role, [...(byRole.get(credit.role) ?? []), credit.name])
  }
  return [...byRole].map(([role, names]) => ({ role, names: names.join(', ') }))
}
