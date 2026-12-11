import type { Meta, StoryObj } from '@storybook/react-vite'

import { RecordingGroupHeading } from './RecordingGroupHeading.tsx'

const meta = {
  title: 'Forms/Recording group heading',
  component: RecordingGroupHeading,
  args: { title: 'Symphony No. 5 in C minor, Op. 67', count: 4 },
} satisfies Meta<typeof RecordingGroupHeading>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
