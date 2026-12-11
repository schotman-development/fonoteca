import type { Meta, StoryObj } from '@storybook/react-vite'

import { Stack } from '../Stack/Stack.tsx'
import { Avatar } from './Avatar.tsx'

const meta = { title: 'Atoms/Avatar', component: Avatar, args: { name: 'Chris' } } satisfies Meta<
  typeof Avatar
>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const Sizes: Story = {
  render: (args) => (
    <Stack gap={12} align="center">
      <Avatar {...args} size={28} />
      <Avatar {...args} size={32} />
      <Avatar {...args} size={48} />
    </Stack>
  ),
}

export const TwoWords: Story = { args: { name: 'Noor Bakker' } }
