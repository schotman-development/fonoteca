import type { Meta, StoryObj } from '@storybook/react-vite'

import { CommandCenter } from '../CommandCenter/index.ts'
import { HeaderBar } from './HeaderBar.tsx'

const meta = {
  title: 'Shell/HeaderBar',
  component: HeaderBar,
  parameters: { layout: 'fullscreen' },
  args: { accountName: 'Chris', search: <CommandCenter /> },
} satisfies Meta<typeof HeaderBar>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Searching: Story = {
  args: { search: <CommandCenter query="Miles Davis" /> },
}
