import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { SettingsNavItem } from './SettingsNavItem.tsx'

const meta = {
  title: 'Shell/SettingsNavItem',
  component: SettingsNavItem,
  parameters: { layout: 'centered' },
  args: { children: 'Accounts', href: '#accounts' },
  render: (args) => (
    <div style={{ width: 176 }}>
      <SettingsNavItem {...args} />
    </div>
  ),
} satisfies Meta<typeof SettingsNavItem>

export default meta
type Story = StoryObj<typeof meta>

export const Inactive: Story = {}
export const Current: Story = { args: { current: true } }

export const SettingsMenu: Story = {
  render: () => (
    <Stack direction="column" gap={2} style={{ width: 176 }}>
      <SettingsNavItem href="#accounts" current>
        Accounts
      </SettingsNavItem>
      <SettingsNavItem href="#providers">Providers</SettingsNavItem>
      <SettingsNavItem href="#library">Library folders</SettingsNavItem>
    </Stack>
  ),
}
