import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { EditBar } from './EditBar.tsx'

const actions = (
  <>
    <Button variant="ghost">Discard</Button>
    <Button variant="primary">Save changes</Button>
  </>
)

const meta = {
  title: 'Shell/EditBar',
  component: EditBar,
  parameters: { layout: 'fullscreen' },
  args: { children: actions },
} satisfies Meta<typeof EditBar>

export default meta
type Story = StoryObj<typeof meta>

export const SummaryAndNote: Story = {
  args: { summary: '1 change', note: 'Dry run: writes are off' },
}
export const NoteOnly: Story = { args: { note: 'Dry run: writes are off' } }
export const ManyChanges: Story = { args: { summary: '12 changes to Kind of Blue' } }
