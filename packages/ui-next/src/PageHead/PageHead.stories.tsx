import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { PageHead } from './PageHead.tsx'

const meta = {
  title: 'Shell/PageHead',
  component: PageHead,
  parameters: { layout: 'fullscreen' },
  args: { trail: [{ label: 'Fonoteca', href: '#home' }, { label: 'Albums' }] },
} satisfies Meta<typeof PageHead>

export default meta
type Story = StoryObj<typeof meta>

export const Titled: Story = {
  args: {
    title: 'Albums',
    controls: (
      <>
        <Button variant="secondary" icon="download">
          Export
        </Button>
        <Button variant="primary" icon="plus">
          Add album
        </Button>
      </>
    ),
  },
}

export const TitledWithCount: Story = { args: { title: 'Albums', count: '653' } }

export const TitledWithoutControls: Story = { args: { title: 'Albums' } }

export const Record: Story = {
  args: {
    kind: 'record',
    trail: [
      { label: 'Fonoteca', href: '#home' },
      { label: 'Albums', href: '#albums' },
      { label: 'Kind of Blue' },
    ],
    controls: <Button variant="ghost" size="sm" icon="external" aria-label="Open on MusicBrainz" />,
  },
}
