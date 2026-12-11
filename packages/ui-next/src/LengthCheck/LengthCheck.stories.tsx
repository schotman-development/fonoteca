import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { type LengthAnswer, LengthCheck } from './LengthCheck.tsx'

const meta = {
  title: 'Rows/LengthCheck',
  component: LengthCheck,
  args: {
    name: 'length-3',
    message: 'runs 6:59, album 5:07',
    keepLabel: 'Track 3',
    answer: 'keep',
    onAnswer: () => {},
    onPlay: () => {},
  },
} satisfies Meta<typeof LengthCheck>

export default meta
type Story = StoryObj<typeof meta>

export const Interactive: Story = {
  render: (args) => {
    const [answer, setAnswer] = useState<LengthAnswer>('keep')
    return <LengthCheck {...args} answer={answer} onAnswer={setAnswer} />
  },
}

export const WithoutPlayback: Story = {
  render: ({ onPlay: _unused, ...args }) => <LengthCheck {...args} />,
}
