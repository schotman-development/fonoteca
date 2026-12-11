import type { Meta, StoryObj } from '@storybook/react-vite'
import { expect, userEvent, waitFor, within } from 'storybook/test'

import { Button } from '../Button/index.ts'
import { Popover } from './index.ts'

const meta = {
  title: 'Overlays/Popover',
  component: Popover,
  args: {
    trigger: <Button>File details</Button>,
    title: '01 Dreams.flac',
    children: 'FLAC 24/96, 142 MB, added 3 November. Loudness −14.2 LUFS, DR 9.',
  },
  render: (args) => (
    <div style={{ minHeight: 220 }}>
      <Popover {...args} />
    </div>
  ),
} satisfies Meta<typeof Popover>

export default meta
type Story = StoryObj<typeof meta>

export const Open: Story = {
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'File details' }))
    await waitFor(() =>
      expect(canvas.getByRole('dialog', { name: '01 Dreams.flac' })).toBeVisible(),
    )
  },
}
