import type { Meta, StoryObj } from '@storybook/react-vite'
import { AlbumEventRow } from './AlbumEventRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Album event row',
  component: AlbumEventRow,
  args: {
    day: 'Today',
    time: '14:32',
    event: 'Tags written',
    detail: '5 files · year, album artist',
  },
} satisfies Meta<typeof AlbumEventRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Undoable: Story = { args: { onUndo: () => {} } }
export const DryRun: Story = { args: { dryRun: true, event: 'Folder renamed' } }
