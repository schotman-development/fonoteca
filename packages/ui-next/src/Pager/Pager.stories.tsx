import type { Meta, StoryObj } from '@storybook/react-vite'

import { Pager } from './Pager.tsx'

const meta = {
  title: 'Navigation/Pager',
  component: Pager,
  args: { position: 3, total: 14, onPrevious: () => {}, onNext: () => {} },
} satisfies Meta<typeof Pager>

export default meta
type Story = StoryObj<typeof meta>

export const Middle: Story = {}
export const First: Story = { render: () => <Pager position={1} total={14} onNext={() => {}} /> }
export const Last: Story = {
  render: () => <Pager position={14} total={14} onPrevious={() => {}} />,
}
