import type { Meta, StoryObj } from '@storybook/react-vite'
import { EditionRow } from './EditionRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Edition row',
  component: EditionRow,
  args: {
    year: '1959',
    label: 'Columbia',
    catalogueNumber: 'CL 1355',
    medium: 'Vinyl',
    tracks: '5 tracks',
  },
} satisfies Meta<typeof EditionRow>

export default meta
type Story = StoryObj<typeof meta>

export const Held: Story = { args: { held: true } }
export const NotHeld: Story = {
  args: {
    year: '1997',
    label: 'Legacy',
    catalogueNumber: 'CK 64935',
    medium: 'CD',
    tracks: '6 tracks',
  },
}
export const WithNote: Story = { args: { held: true, note: '1997 remaster, one bonus track' } }
