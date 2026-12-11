import type { Meta, StoryObj } from '@storybook/react-vite'

import { ColumnHeader } from './ColumnHeader.tsx'

const meta = {
  title: 'Rows/Catalogue/Column header',
  component: ColumnHeader,
  args: { columns: 'albums' },
} satisfies Meta<typeof ColumnHeader>

export default meta
type Story = StoryObj<typeof meta>

export const Albums: Story = {}
export const AlbumFiles: Story = { args: { columns: 'albumFiles' } }
export const Playlist: Story = { args: { columns: 'playlist' } }
export const SmartPlaylist: Story = { args: { columns: 'smartPlaylist' } }
