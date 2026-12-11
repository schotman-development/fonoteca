import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { QobuzTrackRow } from './QobuzTrackRow.tsx'

const meta = {
  title: 'Rows/Workflow/Qobuz track row',
  component: QobuzTrackRow,
  args: { number: 1, title: 'So What', duration: '9:22' },
} satisfies Meta<typeof QobuzTrackRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const Held: Story = { args: { held: true } }

export const Album: Story = {
  render: () => (
    <Stack direction="column" gap={0}>
      <QobuzTrackRow number={1} title="So What" duration="9:22" held />
      <QobuzTrackRow number={2} title="Freddie Freeloader" duration="9:49" held />
      <QobuzTrackRow number={3} title="Blue in Green" duration="5:37" />
      <QobuzTrackRow number={4} title="All Blues" duration="11:33" />
    </Stack>
  ),
}
