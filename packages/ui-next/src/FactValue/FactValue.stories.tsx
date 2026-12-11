import type { Meta, StoryObj } from '@storybook/react-vite'

import { FactValue } from './FactValue.tsx'

const meta = {
  title: 'Forms/Fact value',
  component: FactValue,
  args: { children: 'FLAC 24-bit / 96 kHz' },
} satisfies Meta<typeof FactValue>

export default meta
type Story = StoryObj<typeof meta>

export const Plain: Story = {}
export const WithNote: Story = { args: { children: '1959', note: 'original release' } }
