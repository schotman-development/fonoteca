import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { EntryRow } from './EntryRow.tsx'

const meta = {
  title: 'Rows/Workflow/Entry row',
  component: EntryRow,
  parameters: { layout: 'padded' },
  args: {
    name: '01 So What.flac',
    catalogue: 'So What, Kind of Blue',
    modified: '12 Mar 2026',
    size: '52 MB',
    playable: true,
  },
} satisfies Meta<typeof EntryRow>

export default meta
type Story = StoryObj<typeof meta>

export const Plain: Story = {}

export const Selected: Story = { args: { selected: true } }

export const Folder: Story = {
  args: {
    name: 'Kind of Blue (1959)',
    icon: 'folder',
    playable: false,
    catalogue: 'Kind of Blue',
    size: '312 MB',
  },
}

export const Listing: Story = {
  render: (args) => (
    <Stack direction="column" gap={0}>
      <EntryRow {...args} icon="folder" playable={false} name="Kind of Blue (1959)" size="312 MB" />
      <EntryRow {...args} selected name="01 So What.flac" />
      <EntryRow
        {...args}
        name="02 Freddie Freeloader.flac"
        catalogue="Freddie Freeloader"
        size="41 MB"
      />
      <EntryRow
        {...args}
        name="cover.jpg"
        icon="file"
        playable={false}
        catalogue={undefined}
        size="480 KB"
      />
    </Stack>
  ),
}
