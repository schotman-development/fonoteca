import type { Meta, StoryObj } from '@storybook/react-vite'

import { Progress } from './Progress.tsx'

const meta = {
  title: 'Atoms/Progress',
  component: Progress,
  args: { value: 0.5, label: 'Scanning' },
} satisfies Meta<typeof Progress>

export default meta
type Story = StoryObj<typeof meta>

const inColumn: Story['render'] = (args) => (
  <div style={{ width: 240 }}>
    <Progress {...args} />
  </div>
)

export const Half: Story = { render: inColumn }
export const Empty: Story = { args: { value: 0 }, render: inColumn }
export const Full: Story = { args: { value: 1 }, render: inColumn }
