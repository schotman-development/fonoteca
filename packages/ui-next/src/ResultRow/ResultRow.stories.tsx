import type { Meta, StoryObj } from '@storybook/react-vite'
import { ResultRow } from './ResultRow.tsx'

const SLEEVE = (
  <img
    alt=""
    src="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 4 4'%3E%3Crect width='4' height='4' fill='%23365f9c'/%3E%3Ccircle cx='2' cy='2' r='1.2' fill='%23e8c872'/%3E%3C/svg%3E"
  />
)

const meta = {
  title: 'Rows/Catalogue/Result row',
  component: ResultRow,
  args: { href: '#', title: 'Kind of Blue', detail: 'Album · Miles Davis · 1959' },
} satisfies Meta<typeof ResultRow>

export default meta
type Story = StoryObj<typeof meta>

export const MissingCover: Story = {}
export const WithCover: Story = { args: { cover: SLEEVE } }
export const RoundArtist: Story = {
  args: { shape: 'round', title: 'John Coltrane', detail: 'Artist · 42 albums' },
}
