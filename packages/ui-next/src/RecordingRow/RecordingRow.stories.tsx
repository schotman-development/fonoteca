import type { Meta, StoryObj } from '@storybook/react-vite'
import { RecordingRow } from './RecordingRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Recording row',
  component: RecordingRow,
  args: {
    href: '#',
    performer: 'Carlos Kleiber, Wiener Philharmoniker',
    album: 'Beethoven: Symphonies 5 & 7',
    year: '1975',
    duration: '7:26',
    format: 'FLAC 24/96',
    onListen: () => {},
  },
} satisfies Meta<typeof RecordingRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
