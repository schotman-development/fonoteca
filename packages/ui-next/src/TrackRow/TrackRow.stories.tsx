import type { Meta, StoryObj } from '@storybook/react-vite'
import { TrackRow } from './TrackRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Track row',
  component: TrackRow,
  args: { number: 1, title: 'So What', duration: '9:22', format: 'FLAC 24/96', onPlay: () => {} },
} satisfies Meta<typeof TrackRow>

export default meta
type Story = StoryObj<typeof meta>

export const OneLine: Story = {}
export const TwoLines: Story = {
  args: {
    number: 3,
    title: 'Goldberg Variations, BWV 988: Aria',
    performer: 'Glenn Gould',
    duration: '3:05',
    format: 'FLAC 24/192',
  },
}
