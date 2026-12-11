import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { FactRow } from './FactRow.tsx'

const meta = {
  title: 'Rows/Workflow/Fact row',
  component: FactRow,
  args: { label: 'Artist', children: 'Miles Davis' },
} satisfies Meta<typeof FactRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const SeveralValues: Story = {
  args: {
    label: 'Credits',
    children: (
      <>
        <span>Miles Davis, trumpet</span>
        <span>John Coltrane, tenor saxophone</span>
        <span>Bill Evans, piano</span>
      </>
    ),
  },
}

export const Facts: Story = {
  render: () => (
    <Stack direction="column" gap={8}>
      <FactRow label="Album">Kind of Blue</FactRow>
      <FactRow label="Format">FLAC 24/96</FactRow>
      <FactRow label="Recorded">1959-03-02, 1959-04-22</FactRow>
    </Stack>
  ),
}
