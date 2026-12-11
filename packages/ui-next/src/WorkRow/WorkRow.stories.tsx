import type { Meta, StoryObj } from '@storybook/react-vite'
import { WorkRow } from './WorkRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Work row',
  component: WorkRow,
  args: {
    href: '#',
    title: 'Symphony No. 5 in C minor, Op. 67',
    writers: 'Ludwig van Beethoven',
    recordings: '3 recordings',
  },
} satisfies Meta<typeof WorkRow>

export default meta
type Story = StoryObj<typeof meta>

export const NoCovers: Story = {}
export const WithCovers: Story = {
  args: { covers: ['a', 'b', 'c', 'd', 'e'].map((albumId) => ({ albumId })) },
}
