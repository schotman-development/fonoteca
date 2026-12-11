import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { FilterField } from '../FilterField/index.ts'
import { ListToolbar } from './ListToolbar.tsx'

const meta = {
  title: 'Forms/List toolbar',
  component: ListToolbar,
  args: { count: '1,234' },
} satisfies Meta<typeof ListToolbar>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {
  render: (args) => (
    <ListToolbar {...args}>
      <FilterField aria-label="Filter albums" />
      <Button variant="ghost" size="sm" icon="settings">
        Filters
      </Button>
      <Button variant="ghost" size="sm" trailingIcon="chevron-down">
        Sort
      </Button>
    </ListToolbar>
  ),
}

export const CountOnly: Story = {}
