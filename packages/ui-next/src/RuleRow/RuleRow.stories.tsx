import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { RuleRow } from './RuleRow.tsx'

const meta = {
  title: 'Rows/Workflow/Rule row',
  component: RuleRow,
  parameters: { layout: 'padded' },
  args: {
    ruleName: 'Genre is Jazz',
    field: (
      <select aria-label="Field" defaultValue="genre">
        <option value="genre">Genre</option>
        <option value="year">Year</option>
        <option value="format">Format</option>
      </select>
    ),
    operator: (
      <select aria-label="Operator" defaultValue="is">
        <option value="is">is</option>
        <option value="is-not">is not</option>
        <option value="contains">contains</option>
      </select>
    ),
    value: <input aria-label="Value" defaultValue="Jazz" />,
  },
} satisfies Meta<typeof RuleRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const Rules: Story = {
  render: (args) => (
    <Stack direction="column" gap={4}>
      <RuleRow {...args} />
      <RuleRow
        {...args}
        ruleName="Format is FLAC 24/96"
        field={
          <select aria-label="Field" defaultValue="format">
            <option value="format">Format</option>
          </select>
        }
        value={<input aria-label="Value" defaultValue="FLAC 24/96" />}
      />
    </Stack>
  ),
}
