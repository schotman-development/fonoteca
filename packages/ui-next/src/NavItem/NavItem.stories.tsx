import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { NavItem } from './NavItem.tsx'

const meta = {
  title: 'Shell/NavItem',
  component: NavItem,
  parameters: { layout: 'centered' },
  args: { icon: 'home', label: 'Home', href: '#home' },
  render: (args) => (
    <div style={{ width: 216 }}>
      <NavItem {...args} />
    </div>
  ),
} satisfies Meta<typeof NavItem>

export default meta
type Story = StoryObj<typeof meta>

export const Inactive: Story = {}
export const Current: Story = { args: { current: true } }
export const WithCount: Story = { args: { icon: 'inbox', label: 'Needs you', count: 24 } }

export const AllStates: Story = {
  render: () => (
    <Stack direction="column" gap={2} style={{ width: 216 }}>
      <NavItem icon="home" label="Home" href="#home" current />
      <NavItem icon="artist" label="Artists" href="#artists" />
      <NavItem icon="album" label="Albums" href="#albums" />
      <NavItem icon="inbox" label="Needs you" href="#needs-you" count={24} />
    </Stack>
  ),
}
