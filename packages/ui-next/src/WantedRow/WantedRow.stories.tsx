import type { Meta, StoryObj } from '@storybook/react-vite'

import { SampleCover } from '../RowCover/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { WantedRow } from './WantedRow.tsx'

const meta = {
  title: 'Rows/Workflow/Wanted row',
  component: WantedRow,
  parameters: { layout: 'padded' },
  args: {
    title: 'Kind of Blue',
    byline: 'Miles Davis · 1959',
    why: 'Held only as 128 kbps MP3',
    format: 'FLAC 24/96',
    cover: <SampleCover hue={215} />,
  },
} satisfies Meta<typeof WantedRow>

export default meta
type Story = StoryObj<typeof meta>

export const Listed: Story = {}

export const Selected: Story = { args: { selected: true } }

export const NotOnQobuz: Story = { args: { availableOnQobuz: false } }

export const MissingCover: Story = { args: { cover: undefined } }

export const Shelf: Story = {
  render: (args) => (
    <Stack direction="column" gap={0}>
      <WantedRow {...args} selected />
      <WantedRow
        {...args}
        title="Mingus Ah Um"
        byline="Charles Mingus · 1959"
        why="Missing 3 of 9 tracks"
        cover={<SampleCover hue={30} />}
      />
      <WantedRow
        {...args}
        title="Out to Lunch!"
        byline="Eric Dolphy · 1964"
        why="Followed artist, not in the library"
        availableOnQobuz={false}
        cover={undefined}
      />
    </Stack>
  ),
}
