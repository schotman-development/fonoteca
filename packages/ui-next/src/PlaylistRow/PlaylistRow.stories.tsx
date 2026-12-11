import type { Meta, StoryObj } from '@storybook/react-vite'

import { SampleCover } from '../RowCover/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { Status } from '../Status/index.ts'
import { PlaylistRow } from './PlaylistRow.tsx'

const meta = {
  title: 'Rows/Workflow/Playlist row',
  component: PlaylistRow,
  parameters: { layout: 'padded' },
  args: {
    name: 'Late night jazz',
    href: '#late-night-jazz',
    summary: '48 songs, 3 h 12 min',
    cover: <SampleCover hue={210} />,
    note: 'Edited today',
  },
} satisfies Meta<typeof PlaylistRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithMissingSongs: Story = {
  args: { missing: <Status tone="warning">3 missing</Status> },
}

export const WithoutCover: Story = {
  args: { cover: undefined, name: 'Classical favourites', summary: 'Smart playlist, 212 songs' },
}

export const List: Story = {
  render: () => (
    <Stack direction="column" gap={4}>
      <PlaylistRow
        name="Late night jazz"
        href="#a"
        summary="48 songs, 3 h 12 min"
        cover={<SampleCover hue={210} />}
        note="Edited today"
      />
      <PlaylistRow
        name="Road trip"
        href="#b"
        summary="130 songs, 9 h 40 min"
        cover={<SampleCover hue={20} />}
        missing={<Status tone="warning">3 missing</Status>}
        note="Edited 2 weeks ago"
      />
      <PlaylistRow name="Classical favourites" href="#c" summary="Smart playlist, 212 songs" />
    </Stack>
  ),
}
