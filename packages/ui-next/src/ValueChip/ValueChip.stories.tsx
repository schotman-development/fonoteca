import type { Meta, StoryObj } from '@storybook/react-vite'

import { ValueChip } from './ValueChip.tsx'

const meta = {
  title: 'Forms/Value chip',
  component: ValueChip,
  args: { label: 'FLAC 24/96', onRemove: () => {} },
} satisfies Meta<typeof ValueChip>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
