import type { Meta, StoryObj } from '@storybook/react-vite'
import { ReleaseEventRow } from './ReleaseEventRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Release event row',
  component: ReleaseEventRow,
  args: { href: '#', title: 'Quiet Nights', detail: 'Miles Davis · Album' },
} satisfies Meta<typeof ReleaseEventRow>

export default meta
type Story = StoryObj<typeof meta>

export const Open: Story = { args: { onWant: () => {} } }
export const Held: Story = { args: { held: true } }
export const Following: Story = { args: { following: true, onWant: () => {} } }
