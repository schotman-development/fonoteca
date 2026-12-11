import type { Meta, StoryObj } from '@storybook/react-vite'

import { MissingTrackRow } from './MissingTrackRow.tsx'

const meta = {
  title: 'Rows/Workflow/Missing track row',
  component: MissingTrackRow,
  parameters: { layout: 'padded' },
  args: {
    position: 22,
    title: 'Think of Me (from The Phantom of the Opera)',
    file: 'Awakening (2014)/01 - Think of Me (from The Phantom of the Opera).mp3',
    artist: 'Jackie Evancho',
    duration: '4:08',
    findHref: '#',
    onRemove: () => {},
  },
} satisfies Meta<typeof MissingTrackRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}

export const WithoutLength: Story = { args: { duration: '' } }
