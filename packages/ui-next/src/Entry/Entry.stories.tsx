import type { Meta, StoryObj } from '@storybook/react-vite'

import { Entry } from './Entry.tsx'

const meta = {
  title: 'Forms/Entry',
  component: Entry,
  args: { label: 'Title', defaultValue: 'So What' },
} satisfies Meta<typeof Entry>

export default meta
type Story = StoryObj<typeof meta>

export const Text: Story = {}
export const Mono: Story = {
  args: {
    label: 'Recording id',
    format: 'mono',
    defaultValue: '3c7a1b52-8d1e-4f0a-9b6e-0d5f2a1c7e44',
  },
}
export const List: Story = {
  args: { label: 'Genres', format: 'list', defaultValue: 'Jazz; Modal jazz; Cool jazz' },
}
export const Focused: Story = { args: { autoFocus: true } }
export const Edited: Story = { args: { edited: true } }
