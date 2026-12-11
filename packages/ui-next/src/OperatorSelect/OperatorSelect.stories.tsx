import type { Meta, StoryObj } from '@storybook/react-vite'

import { OperatorSelect } from './OperatorSelect.tsx'

const meta = {
  title: 'Forms/Operator select',
  component: OperatorSelect,
  args: { 'aria-label': 'Operator' },
  render: (args) => (
    <OperatorSelect {...args}>
      <option>is</option>
      <option>is not</option>
      <option>is at least</option>
      <option>contains</option>
    </OperatorSelect>
  ),
} satisfies Meta<typeof OperatorSelect>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
