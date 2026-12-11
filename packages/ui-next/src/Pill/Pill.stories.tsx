import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { Stack } from '../Stack/Stack.tsx'
import { Pill } from './Pill.tsx'

const meta = {
  title: 'Atoms/Pill',
  component: Pill,
  args: { children: 'Following' },
} satisfies Meta<typeof Pill>

export default meta
type Story = StoryObj<typeof meta>

export const Inactive: Story = {}
export const Active: Story = { args: { active: true } }

export const FilterRow: Story = {
  render: () => {
    const options = ['All', 'Following', 'Album artists']
    const [chosen, setChosen] = useState('All')
    return (
      <Stack gap={8}>
        {options.map((option) => (
          <Pill key={option} active={option === chosen} onClick={() => setChosen(option)}>
            {option}
          </Pill>
        ))}
      </Stack>
    )
  },
}
