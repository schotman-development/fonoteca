import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { Cover } from '../Cover/index.ts'
import { FactRow } from '../FactRow/index.ts'
import { Link } from '../Link/index.ts'
import { PreviewPlayer } from '../PreviewPlayer/index.ts'
import { FileInspector } from './FileInspector.tsx'

const meta = {
  title: 'Organisms/File inspector',
  component: FileInspector,
  parameters: { layout: 'fullscreen' },
  args: { title: '03 - Blue in Green.flac', onClose: () => {} },
} satisfies Meta<typeof FileInspector>

export default meta
type Story = StoryObj<typeof meta>

export const Audio: Story = {
  args: {
    cover: <Cover name="Kind of Blue" size={96} />,
    link: <Link href="/albums/1">Open album</Link>,
    actions: (
      <>
        <Button size="sm">Edit tags</Button>
        <Button variant="ghost" size="sm">
          Rename
        </Button>
        <Button variant="danger-ghost" size="sm">
          Move to trash
        </Button>
      </>
    ),
    children: (
      <>
        <PreviewPlayer
          playing
          value={0.31}
          time="1:44 / 5:37"
          label="03 - Blue in Green.flac"
          onToggle={() => {}}
        />
        <FactRow label="Title">Blue in Green</FactRow>
        <FactRow label="Artist">Miles Davis</FactRow>
      </>
    ),
  },
}

export const NotAudio: Story = {
  args: {
    title: 'booklet-01.jpg',
    actions: (
      <>
        <Button variant="ghost" size="sm">
          Rename
        </Button>
        <Button variant="danger-ghost" size="sm">
          Move to trash
        </Button>
      </>
    ),
    children: <FactRow label="Kind">Booklet</FactRow>,
  },
}
