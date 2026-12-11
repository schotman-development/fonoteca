import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'
import { expect, fn, userEvent, waitFor, within } from 'storybook/test'

import { CommandCenter } from '../CommandCenter/index.ts'
import { Dialog } from '../Dialog/index.ts'
import { CommandPalette } from './index.ts'

const meta = {
  title: 'Overlays/CommandPalette',
  component: CommandPalette,
  args: {
    trigger: <CommandCenter />,
    onAction: fn(),
    groups: [
      {
        label: 'Go to',
        commands: [
          { value: 'albums', label: 'Albums', icon: 'album' },
          { value: 'artists', label: 'Artists', icon: 'artist' },
          { value: 'downloads', label: 'Downloads', icon: 'download' },
        ],
      },
      {
        label: 'Run',
        commands: [
          { value: 'scan', label: 'Scan the library', keywords: ['rescan', 'files'] },
          { value: 'identify', label: 'Identify new files', detail: '16 waiting' },
        ],
      },
    ],
  },
  render: (args) => (
    <div style={{ minHeight: 480 }}>
      <CommandPalette {...args} />
    </div>
  ),
} satisfies Meta<typeof CommandPalette>

export default meta
type Story = StoryObj<typeof meta>

const openPalette = async (canvasElement: HTMLElement) => {
  const canvas = within(canvasElement)
  await userEvent.click(canvas.getByRole('button', { name: /Search or run a command/ }))
  await waitFor(() => expect(canvas.getByRole('combobox')).toHaveFocus())
  return canvas
}

export const Open: Story = {
  play: async ({ canvasElement }) => {
    await openPalette(canvasElement)
  },
}

export const NothingMatches: Story = {
  play: async ({ canvasElement }) => {
    const canvas = await openPalette(canvasElement)
    await userEvent.keyboard('zzzz')
    await waitFor(() => expect(canvas.getByText('Nothing matches.')).toBeVisible())
  },
}

export const SearchesAndRuns: Story = {
  play: async ({ args, canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.keyboard('{Control>}k{/Control}')
    await waitFor(() => expect(canvas.getByRole('combobox')).toHaveFocus())
    await userEvent.keyboard('rescan{Enter}')
    await expect(args.onAction).toHaveBeenCalledWith('scan')
    await waitFor(() => expect(canvas.queryByRole('dialog')).toBeNull())
  },
}

export const OpensADialogAndReturnsFocus: Story = {
  render: function Render(args) {
    const [isDialogOpen, setDialogOpen] = useState(false)
    return (
      <div style={{ minHeight: 480 }}>
        <CommandPalette {...args} onAction={() => setDialogOpen(true)} />
        <Dialog title="Scan the library" open={isDialogOpen} onOpenChange={setDialogOpen} />
      </div>
    )
  },
  play: async ({ canvasElement }) => {
    const canvas = await openPalette(canvasElement)
    await userEvent.keyboard('rescan{Enter}')
    await waitFor(() =>
      expect(canvas.getByRole('dialog', { name: 'Scan the library' })).toBeVisible(),
    )
    await userEvent.keyboard('{Escape}')
    await waitFor(() =>
      expect(canvas.getByRole('button', { name: /Search or run a command/ })).toHaveFocus(),
    )
  },
}

export const LongDetail: Story = {
  args: {
    groups: [
      {
        label: 'Run',
        commands: [
          {
            value: 'identify',
            label: 'Identify new files',
            detail:
              '16 files waiting for a decision since the scan on Tuesday evening, 9 of them in Downloads and 7 in the classical box sets',
          },
        ],
      },
    ],
  },
  play: async ({ canvasElement }) => {
    const canvas = await openPalette(canvasElement)
    const name = canvas.getByText('Identify new files')
    await expect(name.scrollWidth).toBeLessThanOrEqual(name.clientWidth)
  },
}
