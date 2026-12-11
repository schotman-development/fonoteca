import type { Meta, StoryObj } from '@storybook/react-vite'

import { SampleCover } from '../RowCover/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { PlaylistTrackRow } from './PlaylistTrackRow.tsx'

const meta = {
  title: 'Rows/Workflow/Playlist track row',
  component: PlaylistTrackRow,
  parameters: { layout: 'padded' },
  args: {
    position: 1,
    title: 'So What',
    artist: 'Miles Davis',
    album: 'Kind of Blue',
    duration: '9:22',
    cover: <SampleCover hue={215} />,
  },
} satisfies Meta<typeof PlaylistTrackRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithoutCover: Story = { args: { cover: undefined } }

export const Playlist: Story = {
  render: (args) => (
    <Stack direction="column" gap={0}>
      <PlaylistTrackRow {...args} />
      <PlaylistTrackRow
        {...args}
        position={2}
        title="Blue in Green"
        duration="5:37"
        cover={<SampleCover hue={215} />}
      />
      <PlaylistTrackRow
        {...args}
        position={3}
        title="A Love Supreme, Pt. I: Acknowledgement"
        artist="John Coltrane"
        album="A Love Supreme"
        duration="7:42"
        cover={undefined}
      />
    </Stack>
  ),
}
