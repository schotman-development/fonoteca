import type { Meta, StoryObj } from '@storybook/react-vite'

import { Site } from './Site.tsx'

const meta = {
  title: 'Shell/Site',
  component: Site,
  parameters: { layout: 'centered' },
  args: { name: 'Bandcamp', href: 'https://example.com' },
} satisfies Meta<typeof Site>

export default meta
type Story = StoryObj<typeof meta>

export const LinkSeparated: Story = {}
export const LinkLast: Story = { args: { last: true } }
export const EndedSeparated: Story = { args: { name: 'Myspace', ended: true } }
export const EndedLast: Story = { args: { name: 'Myspace', ended: true, last: true } }

export const Row: Story = {
  render: () => (
    <div style={{ display: 'flex', gap: 6 }}>
      <Site name="Wikipedia" href="https://example.com/wiki" />
      <Site name="Bandcamp" href="https://example.com/bandcamp" />
      <Site name="Myspace" ended last />
    </div>
  ),
}
