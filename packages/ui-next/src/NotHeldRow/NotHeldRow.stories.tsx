import type { Meta, StoryObj } from '@storybook/react-vite'
import { NotHeldRow } from './NotHeldRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Not held row',
  component: NotHeldRow,
  args: { performer: 'Herbert von Karajan', album: 'Beethoven: Symphonies', year: '1963' },
} satisfies Meta<typeof NotHeldRow>

export default meta
type Story = StoryObj<typeof meta>

export const Want: Story = { args: { onWant: () => {} } }
export const Wanted: Story = { args: { wanted: true } }
