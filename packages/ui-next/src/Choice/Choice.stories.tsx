import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Choice } from './Choice.tsx'

const meta = {
  title: 'Atoms/Choice',
  component: Choice,
  args: { children: 'Option' },
} satisfies Meta<typeof Choice>

export default meta
type Story = StoryObj<typeof meta>

export const Unchosen: Story = {}
export const Chosen: Story = { args: { defaultChecked: true } }

export const Group: Story = {
  render: () => (
    <Stack direction="column" gap={8} role="radiogroup" aria-label="Edition">
      <Choice name="edition" defaultChecked>
        Original 1979
      </Choice>
      <Choice name="edition">2015 remaster</Choice>
      <Choice name="edition">Deluxe</Choice>
    </Stack>
  ),
}
