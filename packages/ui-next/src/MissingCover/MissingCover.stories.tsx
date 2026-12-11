import type { Meta, StoryObj } from '@storybook/react-vite'

import { MissingCover } from './MissingCover.tsx'

const meta = {
  title: 'Forms/Missing cover',
  component: MissingCover,
} satisfies Meta<typeof MissingCover>

export default meta
type Story = StoryObj<typeof meta>

export const Square: Story = {}
export const Round: Story = { args: { shape: 'round' } }
