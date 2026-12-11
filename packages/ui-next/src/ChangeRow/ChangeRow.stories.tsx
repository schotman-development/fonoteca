import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { ChangeRow } from './ChangeRow.tsx'

const meta = {
  title: 'Rows/Workflow/Change row',
  component: ChangeRow,
  parameters: { layout: 'padded' },
  args: { what: 'Album artist', before: 'Miles Davis Quintet', after: 'Miles Davis' },
} satisfies Meta<typeof ChangeRow>

export default meta
type Story = StoryObj<typeof meta>

export const Text: Story = {}

export const Path: Story = {
  args: {
    kind: 'path',
    what: 'Folder',
    before: 'Miles Davis Quintet/Kind of Blue',
    after: 'Miles Davis/Kind of Blue (1959)',
  },
}

export const Preview: Story = {
  render: () => (
    <Stack direction="column" gap={0}>
      <ChangeRow what="Album artist" before="Miles Davis Quintet" after="Miles Davis" />
      <ChangeRow what="Year" before="1960" after="1959" />
      <ChangeRow
        kind="path"
        what="File"
        before="Kind of Blue/01 so what.flac"
        after="Miles Davis/Kind of Blue (1959)/01 - So What.flac"
      />
    </Stack>
  ),
}
