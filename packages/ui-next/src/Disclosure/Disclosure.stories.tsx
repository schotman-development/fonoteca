import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { Disclosure } from './Disclosure.tsx'

const meta = {
  title: 'Shell/Disclosure',
  component: Disclosure,
  parameters: { layout: 'centered' },
  args: { label: 'Run one step by hand', children: <Button size="sm">Scan</Button> },
} satisfies Meta<typeof Disclosure>

export default meta
type Story = StoryObj<typeof meta>

export const Closed: Story = {}
export const Open: Story = { args: { open: true } }
