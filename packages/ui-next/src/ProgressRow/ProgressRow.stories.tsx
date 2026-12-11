import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { ProgressRow } from './ProgressRow.tsx'

const meta = {
  title: 'Rows/Workflow/Progress row',
  component: ProgressRow,
  parameters: { layout: 'padded' },
  args: {
    label: 'Probe',
    icon: 'waveform',
    value: 0.62,
    caption: '61,402 of 99,038 files, 4 unreadable',
  },
} satisfies Meta<typeof ProgressRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const Complete: Story = {
  args: { label: 'Scan', icon: 'search', value: 1, caption: 'Finished in 41 s' },
}

export const WithoutIconOrCaption: Story = {
  args: { label: 'Identify', icon: undefined, caption: undefined, value: 0.05 },
}

export const Passes: Story = {
  render: () => (
    <Stack direction="column" gap={16}>
      <ProgressRow label="Scan" icon="search" value={1} caption="99,038 files" />
      <ProgressRow label="Identify" icon="fingerprint" value={0.84} caption="83,100 of 99,038" />
      <ProgressRow label="Analyse" icon="waveform" value={0.12} caption="Waiting for the probe" />
    </Stack>
  ),
}
