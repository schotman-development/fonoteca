import type { Meta, StoryObj } from '@storybook/react-vite'
import { ReleaseRow } from './ReleaseRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Release row',
  component: ReleaseRow,
  args: { href: '#', title: 'Blue Train', year: '1958' },
} satisfies Meta<typeof ReleaseRow>

export default meta
type Story = StoryObj<typeof meta>

export const Held: Story = {}
export const NotHeld: Story = { args: { held: false, onWant: () => {} } }
export const Wanted: Story = { args: { held: false, wanted: true } }
