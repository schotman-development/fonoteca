import type { Meta, StoryObj } from '@storybook/react-vite'

import { Link } from '../Link/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { HealthRow } from './HealthRow.tsx'

const meta = {
  title: 'Rows/Workflow/Health row',
  component: HealthRow,
  parameters: { layout: 'padded' },
  args: {
    label: 'Albums with a cover',
    count: '3,706 of 4,118',
    value: 3706 / 4118,
    meaning: 'A sleeve is written beside the tracks',
    action: <Link href="#without-cover">412 without</Link>,
  },
} satisfies Meta<typeof HealthRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithoutMeaning: Story = {
  args: { meaning: undefined, action: undefined },
}

export const AllGood: Story = {
  args: {
    label: 'Files that decode cleanly',
    count: '99,038 of 99,038',
    value: 1,
    action: undefined,
  },
}

export const Checks: Story = {
  render: () => (
    <Stack direction="column" gap={16}>
      <HealthRow
        label="Files identified"
        count="97,210 of 99,038"
        value={0.98}
        meaning="Fingerprint matched a recording"
        action={<Link href="#unidentified">1,828 without</Link>}
      />
      <HealthRow
        label="Albums with a proven pressing"
        count="2,011 of 4,118"
        value={0.49}
        meaning="Track count and lengths agree"
        action={<Link href="#unproven">2,107 without</Link>}
      />
    </Stack>
  ),
}
