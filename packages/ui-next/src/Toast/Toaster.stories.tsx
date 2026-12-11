import type { Meta, StoryObj } from '@storybook/react-vite'
import { expect, fn, userEvent, waitFor, within } from 'storybook/test'

import { Button } from '../Button/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { createToaster, Toaster } from './index.ts'

const meta = {
  title: 'Overlays/Toast',
  component: Toaster,
  parameters: { layout: 'fullscreen' },
} satisfies Meta<typeof Toaster>

export default meta
type Story = StoryObj<typeof meta>

// A queue per story, so one story's messages never show up in the next.
const buttonsQueue = createToaster()

export const Messages: Story = {
  render: () => (
    <div style={{ minHeight: 320 }}>
      <Stack gap={8}>
        <Button onClick={() => buttonsQueue('Added to Late Night Soul')}>Plain</Button>
        <Button onClick={() => buttonsQueue.success('Tags saved to 12 files')}>Success</Button>
        <Button onClick={() => buttonsQueue.warning('Writes are off, so nothing moved')}>
          Warning
        </Button>
        <Button
          onClick={() =>
            buttonsQueue.error('Download failed', {
              description: 'Checksum failed on track 7',
            })
          }
        >
          Error
        </Button>
      </Stack>
      <Toaster toaster={buttonsQueue} />
    </div>
  ),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Success' }))
    await userEvent.click(canvas.getByRole('button', { name: 'Error' }))
    await waitFor(() => expect(canvas.getByText('Checksum failed on track 7')).toBeVisible())
    await expect(canvas.getByText('Tags saved to 12 files')).toBeVisible()
    const failed = canvas.getByText('Download failed', { selector: '[data-slot="toast"] *' })
    await expect(failed.closest('[data-slot="toast"]')?.querySelector('path')).toHaveAttribute(
      'd',
      expect.stringMatching(/^M12 3.5L21.5 20/),
    )
    const saved = canvas.getByText('Tags saved to 12 files', { selector: '[data-slot="toast"] *' })
    await expect(saved.closest('[data-slot="toast"]')?.querySelector('path')).toHaveAttribute(
      'd',
      'M5 12.5L10 17.5L19 7',
    )
  },
}

const undoQueue = createToaster({ duration: Number.POSITIVE_INFINITY })
let undone = false

export const WithUndo: Story = {
  render: () => (
    <div style={{ minHeight: 240 }}>
      <Button
        onClick={() =>
          undoQueue.success('Removed 2 tracks from Soprano', {
            action: {
              label: 'Undo',
              onAction: () => {
                undone = true
              },
            },
          })
        }
      >
        Remove tracks
      </Button>
      <Toaster toaster={undoQueue} />
    </div>
  ),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    undone = false
    await userEvent.click(canvas.getByRole('button', { name: 'Remove tracks' }))
    await userEvent.click(await canvas.findByRole('button', { name: 'Undo' }))
    await expect(undone).toBe(true)
    await waitFor(() => expect(canvas.queryByText('Removed 2 tracks from Soprano')).toBeNull())
    // Leave one up for the eye and for axe.
    await userEvent.click(canvas.getByRole('button', { name: 'Remove tracks' }))
    await canvas.findByRole('button', { name: 'Undo' })
  },
}

const longQueue = createToaster({ duration: Number.POSITIVE_INFINITY })
const longName = 'Beethoven_Symphonies_Karajan_BerlinerPhilharmoniker_1962_01_Allegro.flac'

export const LongTextAndDismiss: Story = {
  render: () => (
    <div style={{ minHeight: 240 }}>
      <Button onClick={() => longQueue.error(longName)}>Fail</Button>
      <Toaster toaster={longQueue} />
    </div>
  ),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Fail' }))
    const title = await canvas.findByText(longName, { selector: '[data-slot="toast"] *' })
    const message = title.closest<HTMLElement>('[data-slot="toast"]')
    await expect(message?.scrollWidth).toBeLessThanOrEqual(message?.clientWidth ?? 0)
    await userEvent.click(canvas.getByRole('button', { name: 'Dismiss' }))
    await waitFor(() => expect(canvas.queryByRole('button', { name: 'Dismiss' })).toBeNull())
  },
}

const stubbornQueue = createToaster()

function Stubborn() {
  return (
    <div style={{ minHeight: 200 }}>
      <Button onClick={() => stubbornQueue.loading('Writing tags', { dismissible: false })}>
        Show
      </Button>
      <Toaster toaster={stubbornQueue} />
    </div>
  )
}

const waitingQueue = createToaster()
const cancelled = fn()

export const StaysUntilAnswered: Story = {
  render: () => (
    <div style={{ minHeight: 320 }}>
      <Button
        onClick={() => {
          waitingQueue('Saved')
          waitingQueue.error('Download failed')
          waitingQueue('Album removed', {
            action: { label: 'Retry the download of every missing track now' },
          })
          waitingQueue('Writes are paused', {
            cancel: { label: 'Got it', onCancel: cancelled },
            dismissible: false,
            duration: Number.POSITIVE_INFINITY,
          })
        }}
      >
        Show
      </Button>
      <Toaster toaster={waitingQueue} />
    </div>
  ),
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    cancelled.mockClear()
    await userEvent.click(canvas.getByRole('button', { name: 'Show' }))
    const messageOf = (text: string) =>
      canvas
        .queryByText(text, { selector: '[data-slot="toast"] *' })
        ?.closest<HTMLElement>('[data-slot="toast"]')

    // Only three show at once, so answer the fourth first to let the oldest in.
    await userEvent.click(await canvas.findByRole('button', { name: 'Got it' }))
    await expect(cancelled).toHaveBeenCalled()

    const removed = await waitFor(() => {
      const found = messageOf('Album removed')
      expect(found).toBeTruthy()
      return found as HTMLElement
    })
    const text = within(removed).getByText('Album removed')
    await expect(text.getBoundingClientRect().width).toBeGreaterThan(200)

    // Past the five seconds a plain message lives. Focus and pointer pause the
    // timers, so both leave the region first.
    await userEvent.unhover(removed)
    ;(document.activeElement as HTMLElement | null)?.blur()
    await new Promise((resolve) => setTimeout(resolve, 6000))
    await expect(messageOf('Saved')).toBeFalsy()
    await expect(messageOf('Download failed')).toBeTruthy()
    await expect(messageOf('Album removed')).toBeTruthy()
  },
}

export const NotDismissible: Story = {
  render: () => <Stubborn />,
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Show' }))
    await canvas.findByText('Writing tags', { selector: '[data-slot="toast"] *' })
    await expect(canvas.queryByRole('button', { name: 'Dismiss' })).toBeNull()
  },
}
