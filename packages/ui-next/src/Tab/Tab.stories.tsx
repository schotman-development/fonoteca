import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { Tab, TabList } from './Tab.tsx'

const meta = {
  title: 'Shell/Tab',
  component: Tab,
  parameters: { layout: 'centered' },
  args: { children: 'Tracks' },
} satisfies Meta<typeof Tab>

export default meta
type Story = StoryObj<typeof meta>

export const Inactive: Story = {
  render: (args) => (
    <TabList label="Album sections">
      <Tab {...args} />
    </TabList>
  ),
}

export const Active: Story = {
  args: { selected: true },
  render: (args) => (
    <TabList label="Album sections">
      <Tab {...args} />
    </TabList>
  ),
}

export const WithCount: Story = {
  args: { selected: true, count: 11 },
  render: (args) => (
    <TabList label="Album sections">
      <Tab {...args} />
    </TabList>
  ),
}

const SECTIONS: readonly { name: string; count?: number }[] = [
  { name: 'Tracks', count: 11 },
  { name: 'Editions', count: 3 },
  { name: 'Files', count: 11 },
  { name: 'History' },
]

export const ArrowKeyNavigation: Story = {
  render: () => {
    const [selected, setSelected] = useState('Tracks')
    return (
      <TabList label="Album sections">
        {SECTIONS.map((section) => (
          <Tab
            key={section.name}
            selected={selected === section.name}
            {...(section.count === undefined ? {} : { count: section.count })}
            onClick={() => setSelected(section.name)}
          >
            {section.name}
          </Tab>
        ))}
      </TabList>
    )
  },
}
