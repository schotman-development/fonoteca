import type { Meta, StoryObj } from '@storybook/react-vite'

import { MenuItem } from './MenuItem.tsx'

const meta = {
  title: 'Shell/MenuItem',
  component: MenuItem,
  parameters: { layout: 'centered' },
  args: { label: 'Albums', detail: 'Kind of Blue, Blue Train, Mingus Ah Um', count: 3 },
  render: (args) => (
    <div role="listbox" aria-label="Search results" style={{ width: 426 }}>
      <MenuItem {...args} />
    </div>
  ),
} satisfies Meta<typeof MenuItem>

export default meta
type Story = StoryObj<typeof meta>

export const WithSuggestions: Story = {}
export const NoSuggestions: Story = {
  args: { label: 'Works', detail: 'Nothing matches "kind of"', count: 0 },
}
export const Selected: Story = { args: { selected: true } }

export const Listbox: Story = {
  render: () => (
    <div role="listbox" aria-label="Search results" style={{ width: 426 }}>
      <MenuItem label="Albums" detail="Kind of Blue, Blue Train" count={2} selected />
      <MenuItem label="Artists" detail="Miles Davis, John Coltrane" count={2} />
      <MenuItem label="Works" detail="Nothing matches" count={0} />
    </div>
  ),
}
