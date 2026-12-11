import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { Tab, TabList } from '../Tab/index.ts'
import { RecordHeader } from './RecordHeader.tsx'

const meta = {
  title: 'Shell/RecordHeader',
  component: RecordHeader,
  parameters: { layout: 'fullscreen' },
} satisfies Meta<typeof RecordHeader>

export default meta
type Story = StoryObj<typeof meta>

export const Album: Story = {
  args: {
    kind: 'album',
    cover: (
      <span
        role="img"
        aria-label="Cover of Kind of Blue"
        style={{ display: 'block', height: '100%' }}
      />
    ),
    title: 'Kind of Blue',
    facts: 'Miles Davis · 1959 · 5 tracks · FLAC 24/96',
    actions: <Button variant="ghost" icon="more" aria-label="More actions for Kind of Blue" />,
    tabs: (
      <TabList label="Album sections">
        <Tab selected count={5}>
          Tracks
        </Tab>
        <Tab count={2}>Editions</Tab>
        <Tab>Files</Tab>
      </TabList>
    ),
  },
}

export const Playlist: Story = {
  args: {
    kind: 'playlist',
    title: 'Soprano',
    titleAction: <Button variant="ghost" size="sm" icon="edit" aria-label="Rename Soprano" />,
    facts: '33 tracks · 2 h 9 min · Playlists/Soprano.m3u8',
  },
}

export const Artist: Story = {
  args: {
    kind: 'artist',
    cover: (
      <span
        role="img"
        aria-label="Portrait of John Coltrane"
        style={{ display: 'block', height: '100%' }}
      />
    ),
    title: 'John Coltrane',
    facts: '14 albums · 126 tracks · Jazz',
    actions: (
      <>
        <Button variant="secondary" size="sm" icon="check">
          Following
        </Button>
        <Button variant="ghost" size="sm" icon="more" aria-label="More actions for John Coltrane" />
      </>
    ),
    tabs: (
      <TabList label="Artist sections">
        <Tab selected>Albums</Tab>
        <Tab>Works</Tab>
        <Tab>About</Tab>
      </TabList>
    ),
  },
}

export const Work: Story = {
  args: {
    kind: 'album',
    title: 'Autumn Leaves',
    facts: 'Song · 1945 · originally “Les Feuilles mortes”',
    actions: <Button variant="ghost" icon="more" aria-label="More actions for Autumn Leaves" />,
  },
}
