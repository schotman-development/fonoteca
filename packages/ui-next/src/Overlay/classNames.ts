/*
 * UI SDK parts take `className?: string`, which a CSS-module lookup
 * (`string | undefined`) does not satisfy under exactOptionalPropertyTypes.
 */
export const classNames = (...names: readonly (string | undefined)[]): string =>
  names.filter(Boolean).join(' ')
