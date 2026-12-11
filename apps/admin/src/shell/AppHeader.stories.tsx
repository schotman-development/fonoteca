import type { Meta, StoryObj } from '@storybook/react-vite'

import { AppHeader } from './AppHeader.tsx'

const meta = {
  title: 'Admin shell/AppHeader',
  component: AppHeader,
  parameters: { layout: 'fullscreen' },
  args: { accountName: 'Chris', onNavigate: () => undefined, onTheme: () => undefined },
} satisfies Meta<typeof AppHeader>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
