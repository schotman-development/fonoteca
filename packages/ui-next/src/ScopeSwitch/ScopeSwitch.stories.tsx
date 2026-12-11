import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { ScopeSwitch } from './ScopeSwitch.tsx'

const choices = [
  { value: 'all', label: 'All' },
  { value: 'followed', label: 'Followed' },
  { value: 'album-artists', label: 'Album artists' },
  { value: 'composers', label: 'Composers' },
]

const meta = {
  title: 'Forms/Scope switch',
  component: ScopeSwitch,
  args: { label: 'Artists shown', choices, value: 'all', onChange: () => {} },
} satisfies Meta<typeof ScopeSwitch>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {
  render: (args) => {
    const [value, setValue] = useState(args.value)
    return <ScopeSwitch {...args} value={value} onChange={setValue} />
  },
}
