import type { Meta, StoryObj } from '@storybook/react-vite'
import { expect, fn, userEvent, waitFor, within } from 'storybook/test'

import { Button } from '../Button/index.ts'
import { Menu } from './index.ts'

const meta = {
  title: 'Overlays/Menu',
  component: Menu,
  args: {
    trigger: <Button icon="more" aria-label="More actions" />,
    onAction: fn(),
    entries: [
      { value: 'edit', label: 'Edit tags', icon: 'edit' },
      { value: 'download', label: 'Download', icon: 'download' },
      { value: 'upload', label: 'Upload booklet', disabled: true },
      { separator: 'before-trash' },
      { value: 'trash', label: 'Move to trash', tone: 'danger' },
    ],
  },
  render: (args) => (
    <div style={{ minHeight: 320 }}>
      <Menu {...args} />
    </div>
  ),
} satisfies Meta<typeof Menu>

export default meta
type Story = StoryObj<typeof meta>

const openMenu = async (canvasElement: HTMLElement, name: string) => {
  const canvas = within(canvasElement)
  await userEvent.click(canvas.getByRole('button', { name }))
  await waitFor(() => expect(canvas.getByRole('menu')).toBeVisible())
  return canvas
}

export const Actions: Story = {
  play: async ({ canvasElement }) => {
    await openMenu(canvasElement, 'More actions')
  },
}

/** The design's "Improve · 10" panel on a playlist. */
export const Improve: Story = {
  args: {
    trigger: <Button trailingIcon="chevron-down">Improve · 10</Button>,
    entries: [
      {
        value: 'missing',
        label: 'Missing files',
        detail: 'Listed as MP3; now FLAC 24/44.1 in the vault.',
        count: 6,
      },
      {
        value: 'quality',
        label: 'Better quality',
        detail: 'Emma Kok, Live In Concertgebouw: FLAC 16/44.1 here, FLAC 24/48 on Qobuz.',
        count: 4,
      },
      {
        value: 'duplicates',
        label: 'Duplicates',
        detail: 'No recording appears twice; songs that share a title are by different singers.',
        count: 0,
      },
    ],
  },
  play: async ({ canvasElement }) => {
    const canvas = await openMenu(canvasElement, 'Improve · 10')
    await expect(canvas.getByRole('menuitem', { name: /Missing files.*6$/ })).toBeVisible()
    await expect(canvas.getByRole('menuitem', { name: /Duplicates.*0$/ })).toHaveAttribute(
      'data-empty',
    )
  },
}

export const RunsFromTheKeyboard: Story = {
  play: async ({ args, canvasElement }) => {
    const canvas = within(canvasElement)
    canvas.getByRole('button', { name: 'More actions' }).focus()
    await userEvent.keyboard('{ArrowDown}')
    await waitFor(() => expect(canvas.getByRole('menuitem', { name: 'Edit tags' })).toHaveFocus())
    await userEvent.keyboard('{ArrowDown}{Enter}')
    await expect(args.onAction).toHaveBeenCalledWith('download')
    await waitFor(() => expect(canvas.queryByRole('menu')).toBeNull())
  },
}

export const DisabledDoesNothing: Story = {
  play: async ({ args, canvasElement }) => {
    const canvas = await openMenu(canvasElement, 'More actions')
    const upload = canvas.getByRole('menuitem', { name: 'Upload booklet' })
    await expect(upload).toHaveAttribute('aria-disabled', 'true')
    await userEvent.click(upload, { pointerEventsCheck: 0 })
    await expect(args.onAction).not.toHaveBeenCalled()
  },
}
