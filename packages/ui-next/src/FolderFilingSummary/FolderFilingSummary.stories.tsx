import type { Meta, StoryObj } from '@storybook/react-vite'

import { Link } from '../Link/index.ts'
import { FolderFilingSummary } from './FolderFilingSummary.tsx'

const meta = {
  title: 'Rows/FolderFilingSummary',
  component: FolderFilingSummary,
  args: {
    from: {
      name: 'Downloads/Blues Summit disc 2',
      details: [
        '16 files · MP3 320 · 1 h 11 min',
        'Tagged Blues Summit · Joe Bonamassa · disc 2',
        'Year and MusicBrainz id missing',
      ],
    },
    to: {
      name: 'Disc 2 of B.B. King’s Blues Summit 100',
      details: ['Joe Bonamassa · 2026 · 32 tracks'],
    },
    action: <Link href="#change">Change</Link>,
  },
} satisfies Meta<typeof FolderFilingSummary>

export default meta
type Story = StoryObj<typeof meta>

export const ThreeLines: Story = {}

export const OneLine: Story = {
  args: {
    from: {
      name: 'Downloads/Blues Summit disc 2',
      details: ['16 files · MP3 320 · in Downloads since 28 November'],
    },
  },
}
