import type { Meta, StoryObj } from '@storybook/react-vite'

import { SampleCover } from '../RowCover/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { SmartPlaylistTrackRow } from './SmartPlaylistTrackRow.tsx'

const meta = {
  title: 'Rows/Workflow/Smart playlist track row',
  component: SmartPlaylistTrackRow,
  parameters: { layout: 'padded' },
  args: {
    title: 'Teen Town',
    artist: 'Weather Report',
    album: 'Heavy Weather',
    duration: '2:53',
    format: 'FLAC 24/96',
    cover: <SampleCover hue={160} />,
  },
} satisfies Meta<typeof SmartPlaylistTrackRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithoutCover: Story = { args: { cover: undefined } }

export const Results: Story = {
  render: (args) => (
    <Stack direction="column" gap={0}>
      <SmartPlaylistTrackRow {...args} />
      <SmartPlaylistTrackRow {...args} title="Birdland" duration="5:57" format="FLAC 16/44.1" />
      <SmartPlaylistTrackRow
        {...args}
        title="Cannon Ball"
        artist="Cannonball Adderley"
        album="Somethin' Else"
        duration="6:01"
        format="FLAC 24/192"
        cover={undefined}
      />
    </Stack>
  ),
}
