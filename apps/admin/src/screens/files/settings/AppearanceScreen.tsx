import { Button } from '@fonoteca/ui-next'
import { useState } from 'react'

import { chooseTheme, storedTheme, THEME_SETTINGS } from '../../../shell/theme.ts'
import styles from './SettingsPage.module.css'
import { SettingsPage } from './SettingsPage.tsx'

/** Settings, appearance: light, dark or whatever the system says, kept in this browser only. */
export function AppearanceScreen() {
  const [chosen, setChosen] = useState(storedTheme)
  return (
    <SettingsPage path="/settings/appearance" title="Appearance">
      <fieldset className={styles.row}>
        <legend>Theme</legend>
        {THEME_SETTINGS.map((setting) => (
          <Button
            key={setting}
            variant={setting === chosen ? 'tinted' : 'ghost'}
            aria-pressed={setting === chosen}
            onClick={() => {
              chooseTheme(setting)
              setChosen(setting)
            }}
          >
            {setting === 'system'
              ? 'Follow the system'
              : `${setting.charAt(0).toUpperCase()}${setting.slice(1)}`}
          </Button>
        ))}
      </fieldset>
    </SettingsPage>
  )
}
