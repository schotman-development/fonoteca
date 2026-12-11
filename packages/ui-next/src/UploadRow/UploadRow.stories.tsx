import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { UploadRow } from './UploadRow.tsx'

const meta = {
  title: 'Rows/Workflow/Upload row',
  component: UploadRow,
  parameters: { layout: 'padded' },
  argTypes: { state: { control: 'inline-radio', options: ['sending', 'waiting'] } },
  args: {
    state: 'sending',
    name: 'Kind of Blue (1959) [FLAC 24-96]',
    destination: 'Into Uploads',
    value: 0.4,
    caption: '286 of 712 MB',
  },
} satisfies Meta<typeof UploadRow>

export default meta
type Story = StoryObj<typeof meta>

export const Sending: Story = {}

export const Waiting: Story = {
  args: { state: 'waiting', note: 'Waiting for 1 upload ahead' },
}

export const Queue: Story = {
  render: (args) => (
    <Stack direction="column" gap={4}>
      <UploadRow {...args} />
      <UploadRow
        {...args}
        state="waiting"
        name="Mingus Ah Um (1959)"
        note="Waiting for 1 upload ahead"
      />
    </Stack>
  ),
}
