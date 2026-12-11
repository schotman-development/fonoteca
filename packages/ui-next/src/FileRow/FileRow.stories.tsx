import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

import { FileRow } from './FileRow.tsx'

const meta = {
  title: 'Rows/Catalogue/File row',
  component: FileRow,
  args: {
    number: 1,
    title: 'So What',
    artist: 'Miles Davis',
    fileName: '01 So What.flac',
    onPlay: () => {},
  },
} satisfies Meta<typeof FileRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Listening: Story = { args: { listening: true } }
export const Editing: Story = {
  render: (args) => {
    const [title, setTitle] = useState(args.title)
    return <FileRow {...args} editing title={title} onTitleChange={setTitle} />
  },
}
export const EditableTitle: Story = { args: { onEdit: () => {} } }
