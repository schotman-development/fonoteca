import { CommandCenter, CommandPalette, HeaderBar, type PaletteGroup } from '@fonoteca/ui-next'

import { DESTINATIONS, SIDEBAR_FOOTER, SIDEBAR_GROUPS } from './navigation.ts'
import { THEME_SETTINGS, type ThemeSetting } from './theme.ts'

const GO = 'go:'
const THEME = 'theme:'

export const PALETTE_GROUPS: readonly PaletteGroup[] = [
  {
    label: 'Go to',
    commands: [...SIDEBAR_GROUPS.flat(), ...SIDEBAR_FOOTER, DESTINATIONS.activity].map(
      (destination) => ({
        value: GO + destination.path,
        label: destination.label,
        icon: destination.icon,
      }),
    ),
  },
  {
    label: 'Theme',
    commands: THEME_SETTINGS.map((setting) => ({
      value: THEME + setting,
      label: `Theme: ${setting}`,
      keywords: ['dark', 'light', 'appearance'],
    })),
  },
]

export type AppHeaderProps = {
  readonly accountName: string
  readonly onNavigate: (path: string) => void
  readonly onTheme: (setting: ThemeSetting) => void
}

/** The kit's header around the command palette; commands go somewhere or switch the theme. */
export function AppHeader({ accountName, onNavigate, onTheme }: AppHeaderProps) {
  const act = (value: string) => {
    if (value.startsWith(GO)) onNavigate(value.slice(GO.length))
    else if (value.startsWith(THEME)) onTheme(value.slice(THEME.length) as ThemeSetting)
  }
  return (
    <HeaderBar
      accountName={accountName}
      onBack={() => window.history.back()}
      onForward={() => window.history.forward()}
      search={<CommandPalette groups={PALETTE_GROUPS} onAction={act} trigger={<CommandCenter />} />}
    />
  )
}
