import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { ValueInput } from './ValueInput.tsx'

const meta = {
  title: 'Forms/Value input',
  component: ValueInput,
  args: { 'aria-label': 'Value' },
} satisfies Meta<typeof ValueInput>

export default meta
type Story = StoryObj<typeof meta>

export const Single: Story = { args: { defaultValue: 'Miles Davis' } }

export const Several: Story = {
  render: (args) => {
    const [values, setValues] = useState(['Jazz', 'Modal jazz', 'Cool jazz'])
    return (
      <ValueInput
        {...args}
        values={values}
        onRemoveValue={(removed) => setValues(values.filter((value) => value !== removed))}
      />
    )
  },
}
