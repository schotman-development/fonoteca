import type { Meta, StoryObj } from '@storybook/react-vite'

import { AppSidebar } from './AppSidebar.tsx'

const meta = {
  title: 'Admin shell/AppSidebar',
  component: AppSidebar,
  parameters: { layout: 'fullscreen' },
  args: {
    pathname: '/albums/42',
    needsYouCount: 24,
    passes: { label: 'Analysing audio', value: 0.62 },
    onNavigate: () => undefined,
  },
  render: (args) => (
    <div style={{ height: 720 }}>
      <AppSidebar {...args} />
    </div>
  ),
} satisfies Meta<typeof AppSidebar>

export default meta
type Story = StoryObj<typeof meta>

export const PassRunning: Story = {}
export const Idle: Story = { args: { passes: undefined, pathname: '/' } }
export const CountNotAnsweredYet: Story = { args: { needsYouCount: undefined } }
