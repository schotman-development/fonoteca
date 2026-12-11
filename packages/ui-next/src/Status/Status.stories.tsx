import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Status } from './Status.tsx'

const meta = {
  title: 'Atoms/Status',
  component: Status,
  args: { children: 'Identified' },
} satisfies Meta<typeof Status>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = { args: { tone: 'success' } }

export const Tones: Story = {
  render: () => (
    <Stack gap={16}>
      <Status tone="success">Identified</Status>
      <Status tone="warning">Needs a look</Status>
      <Status tone="danger">Failed</Status>
      <Status tone="accent">Running</Status>
      <Status tone="muted">Waiting</Status>
    </Stack>
  ),
}
