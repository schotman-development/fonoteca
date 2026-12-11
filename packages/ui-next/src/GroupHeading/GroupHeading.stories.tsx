import type { Meta, StoryObj } from '@storybook/react-vite'

import { GroupHeading } from './GroupHeading.tsx'

const meta = {
  title: 'Forms/Group heading',
  component: GroupHeading,
  args: { children: 'Albums' },
} satisfies Meta<typeof GroupHeading>

export default meta
type Story = StoryObj<typeof meta>

export const Group: Story = {}
export const Day: Story = { args: { kind: 'day', children: 'Today' } }
export const CalendarDay: Story = { args: { kind: 'calendar-day', children: 'Tuesday 1 December' } }
