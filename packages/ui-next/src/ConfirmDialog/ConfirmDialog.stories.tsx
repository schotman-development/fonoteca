import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'
import { expect, fireEvent, userEvent, waitFor, within } from 'storybook/test'

import { Button } from '../Button/index.ts'
import { ConfirmDialog, type ConfirmQuestion, createQuestions } from './index.ts'

function Asker({ question }: { readonly question: ConfirmQuestion }) {
  const [ask] = useState(createQuestions)
  const [answer, setAnswer] = useState('Not asked')
  return (
    <>
      <Button onClick={async () => setAnswer((await ask(question)) ? 'Agreed' : 'Refused')}>
        Ask
      </Button>
      <p>{answer}</p>
      <ConfirmDialog ask={ask} />
    </>
  )
}

const replaceQuestion: ConfirmQuestion = {
  title: 'Replace your copy of Rumours?',
  description: 'The 12 files you have move to the replaced folder.',
  confirmLabel: 'Download and replace',
  tone: 'danger',
}

const meta = {
  title: 'Overlays/ConfirmDialog',
  component: Asker,
  args: { question: replaceQuestion },
} satisfies Meta<typeof Asker>

export default meta
type Story = StoryObj<typeof meta>

const askIt: Story['play'] = async ({ canvasElement }) => {
  const canvas = within(canvasElement)
  await userEvent.click(canvas.getByRole('button', { name: 'Ask' }))
  await waitFor(() => expect(canvas.getByRole('alertdialog')).toBeVisible())
}

export const Danger: Story = { play: askIt }

export const Default: Story = {
  args: { question: { title: 'Undo the last tag edit?', confirmLabel: 'Undo edit' } },
  play: askIt,
}

export const AnswersBoth: Story = {
  play: async (context) => {
    const canvas = within(context.canvasElement)
    await askIt(context)
    // Enter on a fresh question must refuse.
    await waitFor(() => expect(canvas.getByRole('button', { name: 'Cancel' })).toHaveFocus())
    await userEvent.keyboard('{Enter}')
    await waitFor(() => expect(canvas.getByText('Refused')).toBeVisible())
    await askIt(context)
    await userEvent.click(canvas.getByRole('button', { name: 'Download and replace' }))
    await waitFor(() => expect(canvas.getByText('Agreed')).toBeVisible())
  },
}

export const LongPath: Story = {
  args: {
    question: {
      title: 'Move to trash?',
      description:
        'Classical/Beethoven_Symphonies_Karajan_BerlinerPhilharmoniker_1962/01_Allegro.flac',
      confirmLabel: 'Move to trash',
      tone: 'danger',
    },
  },
  play: async (context) => {
    await askIt(context)
    const panel = within(context.canvasElement).getByRole('alertdialog')
    await expect(panel.scrollWidth).toBeLessThanOrEqual(panel.clientWidth)
  },
}

const manyPaths = Array.from({ length: 120 }, (_, i) => `Classical/Box/Disc ${i + 1}/01.flac`).join(
  '\n',
)

export const LongList: Story = {
  args: {
    question: {
      title: 'Move 120 files to trash?',
      description: manyPaths,
      confirmLabel: 'Move to trash',
      tone: 'danger',
    },
  },
  play: async (context) => {
    await askIt(context)
    const canvas = within(context.canvasElement)
    const confirm = canvas.getByRole('button', { name: 'Move to trash' })
    await expect(confirm).toHaveAttribute('data-variant', 'danger')
    await waitFor(() => {
      expect(canvas.getByRole('alertdialog').getBoundingClientRect().top).toBeGreaterThanOrEqual(0)
      expect(confirm.getBoundingClientRect().bottom).toBeLessThanOrEqual(window.innerHeight)
    })
  },
}

function TwoQuestions() {
  const [ask] = useState(createQuestions)
  const [answers, setAnswers] = useState<readonly string[]>([])
  const askBoth = () => {
    for (const name of ['first', 'second']) {
      void ask({ title: `Delete the ${name} copy?`, confirmLabel: 'Delete' }).then((agreed) => {
        setAnswers((given) => [...given, `${name}: ${agreed}`])
      })
    }
  }
  return (
    <>
      <Button onClick={askBoth}>Ask twice</Button>
      <p>{answers.join(', ')}</p>
      <ConfirmDialog ask={ask} />
    </>
  )
}

export const DoubleClickAnswersOne: Story = {
  render: () => <TwoQuestions />,
  play: async ({ canvasElement }) => {
    const canvas = within(canvasElement)
    await userEvent.click(canvas.getByRole('button', { name: 'Ask twice' }))
    await userEvent.click(await canvas.findByRole('button', { name: 'Delete' }))
    // The second half of a double-click, as the browser reports it: it lands on the
    // next question with `detail` 2. Test events cannot make a real double-click.
    await waitFor(() =>
      expect(canvas.getByRole('alertdialog', { name: 'Delete the second copy?' })).toBeVisible(),
    )
    fireEvent.click(canvas.getByRole('button', { name: 'Delete' }), { detail: 2 })
    // Long enough for an agreed question to have closed.
    await new Promise((resolve) => setTimeout(resolve, 500))
    await waitFor(() =>
      expect(canvas.getByRole('alertdialog', { name: 'Delete the second copy?' })).toBeVisible(),
    )
    await expect(canvas.getByText('first: true')).toBeVisible()
  },
}
