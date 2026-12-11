import type { StorybookConfig } from '@storybook/react-vite'

const config: StorybookConfig = {
  stories: ['../src/**/*.stories.@(ts|tsx)'],
  addons: ['@storybook/addon-a11y', '@storybook/addon-docs', '@storybook/addon-vitest'],
  framework: { name: '@storybook/react-vite', options: {} },
  core: {
    disableTelemetry: true,
    // Opened over NetBird by name, or through the proxy at fonoteca-ui.schotman.app.
    allowedHosts: ['.dev.internal', 'fonoteca-ui.schotman.app'],
  },
  typescript: { reactDocgen: 'react-docgen' },
}

export default config
