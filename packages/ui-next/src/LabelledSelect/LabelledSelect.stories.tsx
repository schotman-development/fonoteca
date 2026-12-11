import type { Meta, StoryObj } from '@storybook/react-vite'

import { LabelledSelect } from './LabelledSelect.tsx'

const meta = {
  title: 'Forms/Labelled select',
  component: LabelledSelect,
  args: { label: 'Order' },
  render: (args) => (
    <LabelledSelect {...args}>
      <option>Title</option>
      <option>Year</option>
      <option>Recently added</option>
    </LabelledSelect>
  ),
} satisfies Meta<typeof LabelledSelect>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
