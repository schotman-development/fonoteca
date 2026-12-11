/** The roles a person can grant, in the design's order, with the server's name and the label shown. */
export const ROLE_CHOICES = [
  { role: 'admin', label: 'Admin' },
  { role: 'settings', label: 'Settings' },
  { role: 'upload', label: 'Upload' },
  { role: 'download', label: 'Download' },
  { role: 'coverArt', label: 'Covers' },
  { role: 'stream', label: 'Play' },
] as const

/** What a new account may do: play, and rate (the server's `comment` role, which has no label). */
export const NEW_ACCOUNT_ROLES: readonly string[] = ['stream', 'comment']

/** The roles with one switched; a role the form has no box for (comment) is kept as it was. */
export function withRole(roles: readonly string[], role: string, granted: boolean): string[] {
  const others = roles.filter((each) => each !== role)
  return granted ? [...others, role] : others
}

/** Administrators among the accounts: the last one can be neither demoted nor deleted. */
export const adminCount = (accounts: readonly { readonly roles: readonly string[] }[]): number =>
  accounts.filter((each) => each.roles.includes('admin')).length
