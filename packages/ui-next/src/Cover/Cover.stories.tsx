import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Cover } from './Cover.tsx'

const meta = {
  title: 'Forms/Cover',
  component: Cover,
  args: { name: 'Kind of Blue' },
} satisfies Meta<typeof Cover>

export default meta
type Story = StoryObj<typeof meta>

export const Square: Story = {}
export const Round: Story = { args: { shape: 'round', name: 'Miles Davis' } }

export const Sizes: Story = {
  render: () => (
    <Stack gap={16} align="center">
      <Cover name="Blue Train" size={32} />
      <Cover name="Blue Train" size={48} />
      <Cover name="Blue Train" size={96} />
    </Stack>
  ),
}
