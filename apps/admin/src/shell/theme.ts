export type ThemeSetting = 'light' | 'dark' | 'system'

const STORAGE_KEY = 'fonoteca:admin-theme'

export const THEME_SETTINGS: readonly ThemeSetting[] = ['light', 'dark', 'system']

export function isThemeSetting(value: unknown): value is ThemeSetting {
  return THEME_SETTINGS.includes(value as ThemeSetting)
}

/** "system" is no attribute at all, which is how the stylesheets follow the OS. */
export function applyTheme(setting: ThemeSetting, root: HTMLElement = document.documentElement) {
  if (setting === 'system') root.removeAttribute('data-theme')
  else root.setAttribute('data-theme', setting)
}

export function storedTheme(): ThemeSetting {
  const stored = localStorage.getItem(STORAGE_KEY)
  return isThemeSetting(stored) ? stored : 'system'
}

export function chooseTheme(setting: ThemeSetting) {
  localStorage.setItem(STORAGE_KEY, setting)
  applyTheme(setting)
}
