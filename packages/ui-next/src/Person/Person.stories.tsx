import type { Meta, StoryObj } from '@storybook/react-vite'

import { Person } from './Person.tsx'

const meta = {
  title: 'Forms/Person',
  component: Person,
  args: { name: 'Herbert von Karajan', href: '#karajan' },
} satisfies Meta<typeof Person>

export default meta
type Story = StoryObj<typeof meta>

export const Plain: Story = {}
export const WithNote: Story = { args: { note: 'conductor' } }
