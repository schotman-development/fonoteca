import type { Meta, StoryObj } from '@storybook/react-vite'

import { Breadcrumb } from './Breadcrumb.tsx'

const meta = {
  title: 'Shell/Breadcrumb',
  component: Breadcrumb,
  parameters: { layout: 'centered' },
  args: {
    items: [
      { label: 'Fonoteca', href: '#home' },
      { label: 'Artists', href: '#artists' },
      { label: 'Miles Davis' },
    ],
  },
} satisfies Meta<typeof Breadcrumb>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Ancestor: Story = {
  args: { items: [{ label: 'Fonoteca', href: '#home' }, { label: 'Albums' }] },
}
export const DeepTrail: Story = {
  args: {
    items: [
      { label: 'Fonoteca', href: '#home' },
      { label: 'Artists', href: '#artists' },
      { label: 'Miles Davis', href: '#miles-davis' },
      { label: 'Kind of Blue (FLAC 24/96)' },
    ],
  },
}
