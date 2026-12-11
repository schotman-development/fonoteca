import type { Meta, StoryObj } from '@storybook/react-vite'
import { Status } from '../Status/Status.tsx'
import { AlbumRow } from './AlbumRow.tsx'

const SLEEVE = (
  <img
    alt=""
    src="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 4 4'%3E%3Crect width='4' height='4' fill='%23365f9c'/%3E%3Ccircle cx='2' cy='2' r='1.2' fill='%23e8c872'/%3E%3C/svg%3E"
  />
)

const meta = {
  title: 'Rows/Catalogue/Album row',
  component: AlbumRow,
  args: {
    href: '#',
    title: 'Kind of Blue',
    artist: 'Miles Davis',
    year: '1959',
    tracks: '5 tracks',
    format: 'FLAC 24/96',
    status: <Status tone="success">Complete</Status>,
    onListen: () => {},
  },
} satisfies Meta<typeof AlbumRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const WithCover: Story = { args: { cover: SLEEVE } }
export const Folder: Story = {
  args: {
    folder: true,
    title: 'Miles Davis - Kind of Blue (1959)',
    status: <Status tone="warning">Unmatched</Status>,
  },
}
