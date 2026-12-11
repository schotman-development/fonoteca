import type { Meta, StoryObj } from '@storybook/react-vite'

import { CompareRow } from '../CompareRow/index.ts'
import { CompareHeader } from './CompareHeader.tsx'

const meta = {
  title: 'Rows/CompareHeader',
  component: CompareHeader,
  args: { folder: 'In the folder', album: 'Disc 2 of the album' },
} satisfies Meta<typeof CompareHeader>

export default meta
type Story = StoryObj<typeof meta>

export const OverRows: Story = {
  render: (args) => (
    <div>
      <CompareHeader {...args} />
      <CompareRow
        file="How Blue Can You Get"
        fileDuration="4:28"
        position={1}
        track="How Blue Can You Get"
        trackDuration="4:27"
      />
      <CompareRow
        file="Ghetto Woman"
        fileDuration="6:59"
        position={3}
        track="Ghetto Woman"
        trackDuration="5:07"
        doesNotFit
      />
    </div>
  ),
}
