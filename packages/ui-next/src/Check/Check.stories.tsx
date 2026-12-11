import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Check } from './Check.tsx'

const meta = {
  title: 'Atoms/Check',
  component: Check,
  args: { children: 'Upload' },
} satisfies Meta<typeof Check>

export default meta
type Story = StoryObj<typeof meta>

export const Unchecked: Story = {}
export const Checked: Story = { args: { defaultChecked: true } }
export const Disabled: Story = { args: { disabled: true } }

export const Group: Story = {
  render: () => (
    <Stack direction="column" gap={8} role="group" aria-label="Roles">
      <Check defaultChecked>Play</Check>
      <Check>Download</Check>
      <Check>Upload</Check>
    </Stack>
  ),
}
