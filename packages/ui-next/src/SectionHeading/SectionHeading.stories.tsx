import type { Meta, StoryObj } from '@storybook/react-vite'

import { SectionHeading } from './SectionHeading.tsx'

const meta = {
  title: 'Forms/Section heading',
  component: SectionHeading,
  args: { children: 'Recently added' },
} satisfies Meta<typeof SectionHeading>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const WithNote: Story = { args: { note: 'Last 30 days' } }
