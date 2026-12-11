import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { AccountRow } from './AccountRow.tsx'

const meta = {
  title: 'Rows/Workflow/Account row',
  component: AccountRow,
  parameters: { layout: 'padded' },
  args: { name: 'Chris', roles: 'Admin, Cover art, Upload, Download' },
} satisfies Meta<typeof AccountRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const You: Story = { args: { isYou: true } }

export const Accounts: Story = {
  render: () => (
    <Stack direction="column" gap={0}>
      <AccountRow name="Chris" isYou roles="Admin, Cover art, Upload, Download" />
      <AccountRow name="Marta" roles="Stream, Playlist" />
      <AccountRow name="Living room" roles="Stream" />
    </Stack>
  ),
}

export const WithMenu: Story = {
  args: {
    actions: [
      { value: 'edit', label: 'Edit' },
      { value: 'password', label: 'Set password' },
      { separator: 'Danger' },
      { value: 'delete', label: 'Delete', tone: 'danger' },
    ],
  },
}
