import type { Meta, StoryObj } from '@storybook/react-vite'

import { ScopeOption } from './ScopeOption.tsx'

const meta = {
  title: 'Forms/Scope option',
  component: ScopeOption,
  args: { label: 'All', name: 'scope-option-story', readOnly: true },
  render: (args) => (
    <div role="radiogroup" aria-label="Scope">
      <ScopeOption {...args} />
    </div>
  ),
} satisfies Meta<typeof ScopeOption>

export default meta
type Story = StoryObj<typeof meta>

export const Active: Story = { args: { checked: true } }
export const Inactive: Story = { args: { checked: false } }
