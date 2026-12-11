import type { Meta, StoryObj } from '@storybook/react-vite'

import { Passes } from './Passes.tsx'

const meta = {
  title: 'Shell/Passes',
  component: Passes,
  parameters: { layout: 'centered' },
  args: { label: 'Analysing audio', value: 0.62, href: '#passes' },
  render: (args) => (
    <div style={{ width: 216 }}>
      <Passes {...args} />
    </div>
  ),
} satisfies Meta<typeof Passes>

export default meta
type Story = StoryObj<typeof meta>

export const Inactive: Story = {}
export const Current: Story = { args: { current: true } }
export const JustStarted: Story = { args: { label: 'Scanning library', value: 0.04 } }
export const Finishing: Story = { args: { label: 'Writing tags', value: 0.97 } }
