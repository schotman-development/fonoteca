import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { CompareRow } from './CompareRow.tsx'

const meta = {
  title: 'Rows/Workflow/Compare row',
  component: CompareRow,
  parameters: { layout: 'padded' },
  args: {
    file: '01 So What.flac',
    fileDuration: '9:22',
    position: 1,
    track: 'So What',
    trackDuration: '9:22',
  },
} satisfies Meta<typeof CompareRow>

export default meta
type Story = StoryObj<typeof meta>

export const Fits: Story = {}

export const DoesNotFit: Story = {
  args: {
    file: '03 Blue in Green.flac',
    fileDuration: '3:12',
    position: 3,
    track: 'Blue in Green',
    trackDuration: '5:37',
    doesNotFit: true,
  },
}

export const Folder: Story = {
  render: (args) => (
    <Stack direction="column" gap={0}>
      <CompareRow {...args} />
      <CompareRow
        {...args}
        file="02 Freddie Freeloader.flac"
        fileDuration="9:49"
        position={2}
        track="Freddie Freeloader"
        trackDuration="9:49"
      />
      <CompareRow
        {...args}
        file="03 Blue in Green.flac"
        fileDuration="3:12"
        position={3}
        track="Blue in Green"
        trackDuration="5:37"
        doesNotFit
      />
    </Stack>
  ),
}
