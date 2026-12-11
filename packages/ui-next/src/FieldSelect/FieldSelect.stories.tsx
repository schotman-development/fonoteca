import type { Meta, StoryObj } from '@storybook/react-vite'

import { FieldSelect } from './FieldSelect.tsx'

const meta = {
  title: 'Forms/Field select',
  component: FieldSelect,
  args: { 'aria-label': 'Field' },
  render: (args) => (
    <FieldSelect {...args}>
      <option>Artist</option>
      <option>Album</option>
      <option>Bit depth</option>
      <option>Sample rate</option>
    </FieldSelect>
  ),
} satisfies Meta<typeof FieldSelect>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Disabled: Story = { args: { disabled: true } }
