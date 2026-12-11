import type { Meta, StoryObj } from '@storybook/react-vite'

import { Link } from './Link.tsx'

const meta = {
  title: 'Atoms/Link',
  component: Link,
  args: { href: '#', children: 'View all albums' },
} satisfies Meta<typeof Link>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Small: Story = { args: { size: 'sm' } }
