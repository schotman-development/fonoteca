import type { Meta, StoryObj } from '@storybook/react-vite'

import { SampleCover } from '../RowCover/index.ts'
import { Stack } from '../Stack/Stack.tsx'
import { DownloadRow } from './DownloadRow.tsx'

const meta = {
  title: 'Rows/Workflow/Download row',
  component: DownloadRow,
  parameters: { layout: 'padded' },
  argTypes: {
    state: { control: 'inline-radio', options: ['downloading', 'queued', 'failed', 'finished'] },
  },
  args: {
    state: 'downloading',
    title: 'Kind of Blue',
    byline: 'Miles Davis · FLAC 24/96',
    landing: 'Replaces 128 kbps MP3',
    folder: 'Miles Davis/Kind of Blue (1959)',
    cover: <SampleCover hue={215} />,
    value: 0.62,
    caption: '5 of 9 tracks',
  },
} satisfies Meta<typeof DownloadRow>

export default meta
type Story = StoryObj<typeof meta>

export const Downloading: Story = {}

export const Queued: Story = {
  args: { state: 'queued', note: 'Waiting for the library' },
}

export const Failed: Story = {
  args: { state: 'failed', cover: undefined, reason: 'Qobuz refused the track 4 request' },
}

export const Finished: Story = {
  args: { state: 'finished', landing: 'New album', note: 'Tagged and filed', openHref: '#album' },
}

export const Queue: Story = {
  render: (args) => (
    <Stack direction="column" gap={4}>
      <DownloadRow {...args} />
      <DownloadRow
        {...args}
        state="queued"
        title="Mingus Ah Um"
        byline="Charles Mingus · FLAC 16/44.1"
        landing="New album"
        folder="Charles Mingus/Mingus Ah Um (1959)"
        cover={<SampleCover hue={30} />}
        note="Waiting for the library"
      />
      <DownloadRow
        {...args}
        state="failed"
        title="Out to Lunch!"
        byline="Eric Dolphy · FLAC 24/96"
        cover={undefined}
        reason="Qobuz refused the track 4 request"
      />
      <DownloadRow
        {...args}
        state="finished"
        title="Heavy Weather"
        byline="Weather Report · FLAC 24/96"
        landing="New album"
        cover={<SampleCover hue={160} />}
        note="Tagged and filed"
        openHref="#album"
      />
    </Stack>
  ),
}
