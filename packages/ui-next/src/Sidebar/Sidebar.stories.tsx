import type { Meta, StoryObj } from '@storybook/react-vite'

import { Sidebar } from './Sidebar.tsx'

const meta = {
  title: 'Shell/Sidebar',
  component: Sidebar,
  parameters: { layout: 'fullscreen' },
  args: {
    groups: [
      [{ icon: 'home', label: 'Home', href: '#home', current: true }],
      [
        { icon: 'artist', label: 'Artists', href: '#artists' },
        { icon: 'composer', label: 'Composers', href: '#composers' },
        { icon: 'album', label: 'Albums', href: '#albums' },
        { icon: 'work', label: 'Works', href: '#works' },
        { icon: 'playlist', label: 'Playlists', href: '#playlists' },
      ],
      [
        { icon: 'folder', label: 'Files', href: '#files' },
        { icon: 'cart', label: 'Wanted', href: '#wanted' },
        { icon: 'download', label: 'Downloads', href: '#downloads' },
      ],
    ],
    footerItems: [
      { icon: 'inbox', label: 'Needs you', href: '#needs-you', count: 24 },
      { icon: 'settings', label: 'Settings', href: '#settings' },
    ],
    passes: { label: 'Analysing audio', value: 0.62, href: '#passes' },
  },
  render: (args) => (
    <div style={{ height: 960 }}>
      <Sidebar {...args} />
    </div>
  ),
} satisfies Meta<typeof Sidebar>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const NoPassRunning: Story = {
  render: ({ passes: _running, ...args }) => (
    <div style={{ height: 960 }}>
      <Sidebar {...args} />
    </div>
  ),
}
export const OnSettings: Story = {
  args: {
    groups: [[{ icon: 'home', label: 'Home', href: '#home' }]],
    footerItems: [
      { icon: 'inbox', label: 'Needs you', href: '#needs-you', count: 24 },
      { icon: 'settings', label: 'Settings', href: '#settings', current: true },
    ],
  },
}
