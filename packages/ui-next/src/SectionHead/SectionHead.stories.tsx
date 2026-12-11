import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { SectionHead } from './SectionHead.tsx'

const meta = {
  title: 'Forms/Section head',
  component: SectionHead,
  args: { title: 'Albums', count: 24, expanded: true },
} satisfies Meta<typeof SectionHead>

export default meta
type Story = StoryObj<typeof meta>

export const Expanded: Story = {}
export const Collapsed: Story = { args: { expanded: false } }
export const WithNote: Story = { args: { note: '18 in library' } }

export const Toggling: Story = {
  render: (args) => {
    const [expanded, setExpanded] = useState(true)
    return <SectionHead {...args} expanded={expanded} onClick={() => setExpanded(!expanded)} />
  },
}
