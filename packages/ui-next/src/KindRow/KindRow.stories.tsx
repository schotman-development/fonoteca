import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { KindRow } from './KindRow.tsx'

const meta = {
  title: 'Rows/Workflow/Kind row',
  component: KindRow,
  parameters: { layout: 'padded' },
  args: {
    href: '#unreadable',
    kind: 'Unreadable',
    meaning: 'The decoder found no audio frames in the file.',
    count: 14,
  },
} satisfies Meta<typeof KindRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const Kinds: Story = {
  render: () => (
    <Stack direction="column" gap={4}>
      <KindRow
        href="#corrupt"
        kind="Corrupt"
        meaning="The decoder objected while reading the file."
        count={37}
      />
      <KindRow
        href="#unreadable"
        kind="Unreadable"
        meaning="The decoder found no audio frames in the file."
        count={14}
      />
      <KindRow
        href="#short"
        kind="Too short"
        meaning="Shorter than the pressing prints; the file may be cut off."
        count={1204}
      />
    </Stack>
  ),
}
