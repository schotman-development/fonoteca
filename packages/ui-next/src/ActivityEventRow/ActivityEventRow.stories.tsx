import type { Meta, StoryObj } from '@storybook/react-vite'

import { Link } from '../Link/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { ActivityEventRow } from './ActivityEventRow.tsx'

const meta = {
  title: 'Rows/Workflow/Activity event row',
  component: ActivityEventRow,
  parameters: { layout: 'padded' },
  args: { time: '14:05', what: 'Scan finished: 99,038 files, 12 new' },
} satisfies Meta<typeof ActivityEventRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithFollowUp: Story = {
  args: { followUp: <Link href="#new">Show</Link> },
}

export const Feed: Story = {
  render: () => (
    <Stack direction="column" gap={0}>
      <ActivityEventRow
        time="14:05"
        what="Scan finished: 99,038 files, 12 new"
        followUp={<Link href="#new">Show</Link>}
      />
      <ActivityEventRow time="14:07" what="Identified Kind of Blue by Miles Davis" />
      <ActivityEventRow
        time="14:19"
        what="Download of Mingus Ah Um finished"
        followUp={<Link href="#album">Show</Link>}
      />
    </Stack>
  ),
}
