import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { CommandCenter } from './CommandCenter.tsx'

const meta = {
  title: 'Shell/CommandCenter',
  component: CommandCenter,
  parameters: { layout: 'centered' },
  render: (args) => (
    <div style={{ width: 480 }}>
      <CommandCenter {...args} />
    </div>
  ),
} satisfies Meta<typeof CommandCenter>

export default meta
type Story = StoryObj<typeof meta>

export const Empty: Story = {}
export const Searching: Story = { args: { query: 'kind of blue' } }

export const ClearsItsQuery: Story = {
  render: () => {
    const [query, setQuery] = useState('Coltrane')
    return (
      <div style={{ width: 480 }}>
        <CommandCenter query={query} onClear={() => setQuery('')} />
      </div>
    )
  },
}
