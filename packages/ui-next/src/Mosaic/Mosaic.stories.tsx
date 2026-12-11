import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Mosaic } from './Mosaic.tsx'

const covers = [
  { name: 'Kind of Blue' },
  { name: 'Blue Train' },
  { name: 'A Love Supreme' },
  { name: 'Time Out' },
]

const meta = {
  title: 'Forms/Mosaic',
  component: Mosaic,
  args: { covers },
} satisfies Meta<typeof Mosaic>

export default meta
type Story = StoryObj<typeof meta>

export const Size48: Story = {}
export const Size64: Story = { args: { size: 64 } }

export const Backings: Story = {
  render: (args) => (
    <Stack gap={16}>
      <Mosaic {...args} backing="chip" covers={covers.slice(0, 3)} />
      <Mosaic {...args} backing="none" covers={covers.slice(0, 3)} />
    </Stack>
  ),
}
