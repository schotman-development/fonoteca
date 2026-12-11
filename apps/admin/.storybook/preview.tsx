import type { Decorator, Preview } from '@storybook/react-vite'

import '@fonoteca/tokens/tokens.css'
import '@fonoteca/ui-next/design.css'
import '@fonoteca/ui-next/reset.css'

type ThemeSetting = 'light' | 'dark' | 'system'

const isThemeSetting = (value: unknown): value is ThemeSetting =>
  value === 'light' || value === 'dark' || value === 'system'

/** "system" removes the attribute, which is how the stylesheets follow the OS. */
const withTheme: Decorator = (Story, context) => {
  const raw: unknown = context.globals.theme
  const setting = isThemeSetting(raw) ? raw : 'light'
  const root = globalThis.document.documentElement
  if (setting === 'system') root.removeAttribute('data-theme')
  else root.setAttribute('data-theme', setting)
  return (
    <div style={{ padding: 'var(--space-16)' }}>
      <Story />
    </div>
  )
}

const preview: Preview = {
  decorators: [withTheme],
  initialGlobals: { theme: 'light' },
  globalTypes: {
    theme: {
      description: 'Colour theme',
      toolbar: {
        title: 'Theme',
        icon: 'circlehollow',
        items: [
          { value: 'light', title: 'Light' },
          { value: 'dark', title: 'Dark' },
          { value: 'system', title: 'System' },
        ],
        dynamicTitle: true,
      },
    },
  },
  parameters: {
    controls: { matchers: { color: /(background|color)$/i, date: /Date$/i } },
    a11y: { test: 'error' },
  },
}

export default preview
