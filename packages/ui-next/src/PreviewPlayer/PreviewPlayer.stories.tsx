import type { Meta, StoryObj } from '@storybook/react-vite'

import { PreviewPlayer } from './PreviewPlayer.tsx'

const meta = {
  title: 'Molecules/Preview player',
  component: PreviewPlayer,
  decorators: [
    (Story) => (
      <div style={{ width: 340 }}>
        <Story />
      </div>
    ),
  ],
  args: {
    playing: true,
    value: 0.31,
    time: '1:44 / 5:37',
    label: '03 - Blue in Green.flac',
    onToggle: () => {},
  },
} satisfies Meta<typeof PreviewPlayer>

export default meta
type Story = StoryObj<typeof meta>

export const Playing: Story = {}

export const Paused: Story = { args: { playing: false } }
