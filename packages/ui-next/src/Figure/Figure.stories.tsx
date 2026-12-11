import type { Meta, StoryObj } from '@storybook/react-vite'

import { Figure } from './Figure.tsx'

const meta = {
  title: 'Forms/Figure',
  component: Figure,
  args: { value: '1,234', unit: 'albums' },
} satisfies Meta<typeof Figure>

export default meta
type Story = StoryObj<typeof meta>

export const Plain: Story = {}
export const Linked: Story = { args: { href: '#albums' } }
