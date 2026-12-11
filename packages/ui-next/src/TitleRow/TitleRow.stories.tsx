import type { Meta, StoryObj } from '@storybook/react-vite'

import { Link } from '../Link/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { TitleRow } from './TitleRow.tsx'

const meta = {
  title: 'Rows/Workflow/Title row',
  component: TitleRow,
  parameters: { layout: 'padded' },
  args: { number: '01', before: 'so what', after: 'So What' },
} satisfies Meta<typeof TitleRow>

export default meta
type Story = StoryObj<typeof meta>

export const Corrected: Story = {}

export const Kept: Story = {
  args: { corrected: false, before: 'Blue in Green', after: 'Blue in Green' },
}

export const WithLengthCheck: Story = {
  args: { controls: <Link href="#length">Length 9:22 fits</Link> },
}

export const Titles: Story = {
  render: () => (
    <Stack direction="column" gap={0}>
      <TitleRow number="01" before="so what" after="So What" />
      <TitleRow
        number="02"
        before="Freddie Freeloader"
        after="Freddie Freeloader"
        corrected={false}
      />
      <TitleRow
        number="03"
        before="blue in green (take 2)"
        after="Blue in Green"
        controls={<Link href="#length">Length 5:37 fits</Link>}
      />
    </Stack>
  ),
}
