import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'
import { expect, userEvent, waitFor, within } from 'storybook/test'

import { Button } from '../Button/index.ts'
import { Entry } from '../Entry/index.ts'
import { Dialog, DialogClose } from './index.ts'

const meta = {
  title: 'Overlays/Dialog',
  component: Dialog,
  args: {
    title: 'New playlist',
    description: 'Saved as an m3u file in Playlists/.',
    trigger: <Button icon="plus">New playlist</Button>,
    children: <Entry label="Name" defaultValue="Late Night Soul" />,
    actions: (
      <>
        <DialogClose render={<Button />}>Cancel</DialogClose>
        <Button variant="primary">Create</Button>
      </>
    ),
  },
} satisfies Meta<typeof Dialog>

export default meta
type Story = StoryObj<typeof meta>

const openByTrigger: Story['play'] = async ({ canvasElement }) => {
  const canvas = within(canvasElement)
  await userEvent.click(canvas.getByRole('button', { name: 'New playlist' }))
  await waitFor(() => expect(canvas.getByRole('dialog', { name: 'New playlist' })).toBeVisible())
}

export const Open: Story = {
  play: async (context) => {
    await openByTrigger(context)
    const panel = within(context.canvasElement).getByRole('dialog')
    await waitFor(() => {
      const { left, right, top, bottom } = panel.getBoundingClientRect()
      expect(Math.abs(left - (window.innerWidth - right))).toBeLessThan(2)
      expect(Math.abs(top - (window.innerHeight - bottom))).toBeLessThan(2)
    })
  },
}

export const Small: Story = { args: { size: 'sm' }, play: openByTrigger }

export const Large: Story = { args: { size: 'lg' }, play: openByTrigger }

export const StartsInTheFirstField: Story = {
  play: async (context) => {
    await openByTrigger(context)
    const canvas = within(context.canvasElement)
    await waitFor(() => expect(canvas.getByRole('textbox', { name: 'Name' })).toHaveFocus())
  },
}

export const SkipsUnusableFields: Story = {
  args: {
    children: (
      <>
        <input type="hidden" name="id" />
        <Entry label="Library" defaultValue="Main" disabled />
        <Entry label="Name" defaultValue="Late Night Soul" />
      </>
    ),
  },
  play: async (context) => {
    await openByTrigger(context)
    const canvas = within(context.canvasElement)
    await waitFor(() => expect(canvas.getByRole('textbox', { name: 'Name' })).toHaveFocus())
  },
}

export const WithoutAFieldStillTakesFocus: Story = {
  args: { children: undefined },
  play: async (context) => {
    await openByTrigger(context)
    const panel = within(context.canvasElement).getByRole('dialog')
    await waitFor(() => expect(panel.contains(document.activeElement)).toBe(true))
  },
}

export const ClosesAndReturnsFocus: Story = {
  play: async (context) => {
    await openByTrigger(context)
    const canvas = within(context.canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(canvas.queryByRole('dialog')).toBeNull())
    await expect(canvas.getByRole('button', { name: 'New playlist' })).toHaveFocus()
  },
}

const longPath =
  'Classical/Beethoven_Symphonies_Karajan_BerlinerPhilharmoniker_1962/01_Allegro.flac'

export const LongUnbrokenText: Story = {
  args: { size: 'sm', title: longPath, description: longPath },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'New playlist' }))
    const panel = await canvas.findByRole('dialog')
    await waitFor(() => expect(panel).toBeVisible())
    await expect(panel.scrollWidth).toBeLessThanOrEqual(panel.clientWidth)
  },
}

export const KeepsUnsavedChanges: Story = {
  args: { dismissible: false },
  play: async (context) => {
    await openByTrigger(context)
    await userEvent.keyboard('{Escape}')
    // Long enough for a closing dialog to have gone.
    await new Promise((resolve) => setTimeout(resolve, 500))
    await expect(within(context.canvasElement).getByRole('dialog')).toBeVisible()
  },
}

export const Controlled: Story = {
  render: function Render({ trigger: _trigger, ...args }) {
    const [open, setOpen] = useState(false)
    return (
      <>
        <Button onClick={() => setOpen(true)}>Open from elsewhere</Button>
        <p>{open ? 'Dialog is open' : 'Dialog is closed'}</p>
        <Dialog {...args} open={open} onOpenChange={setOpen} />
      </>
    )
  },
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Open from elsewhere' }))
    await waitFor(() => expect(canvas.getByRole('dialog')).toBeVisible())
    await userEvent.keyboard('{Escape}')
    await waitFor(() => expect(canvas.getByText('Dialog is closed')).toBeVisible())
    await waitFor(() => expect(canvas.queryByRole('dialog')).toBeNull())
  },
}

const manyPaths = Array.from({ length: 120 }, (_, i) => `Classical/Box/Disc ${i + 1}/01.flac`).join(
  '\n',
)

export const LongContent: Story = {
  args: { description: manyPaths },
  play: async (context) => {
    await openByTrigger(context)
    const canvas = within(context.canvasElement)
    const name = canvas.getByRole('textbox', { name: 'Name' })
    await waitFor(() => {
      expect(canvas.getByRole('dialog').getBoundingClientRect().top).toBeGreaterThanOrEqual(0)
      expect(
        canvas.getByRole('button', { name: 'Create' }).getBoundingClientRect().bottom,
      ).toBeLessThanOrEqual(window.innerHeight)
    })
    // The field below the long text is still reachable, by scrolling the middle.
    name.scrollIntoView()
    await expect(name.getBoundingClientRect().bottom).toBeLessThanOrEqual(window.innerHeight)
    await expect(name.parentElement?.parentElement?.clientHeight).toBeGreaterThan(100)
  },
}
