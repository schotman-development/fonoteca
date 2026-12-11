import type { Meta, StoryObj } from '@storybook/react-vite'
import { Status } from '../Status/Status.tsx'
import { PersonRow } from './PersonRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Person row',
  component: PersonRow,
  args: {
    href: '#',
    name: 'Bill Evans',
    detail: 'Jazz pianist · United States',
    count: '14 albums',
  },
} satisfies Meta<typeof PersonRow>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const Following: Story = { args: { status: <Status tone="accent">Following</Status> } }
export const Composer: Story = {
  args: { name: 'Johann Sebastian Bach', detail: 'Composer · Germany', count: '212 works' },
}
export const ComposerWithTwoCounts: Story = {
  args: {
    name: 'Johann Sebastian Bach',
    detail: '1685\u20131750',
    extraCount: '41 works',
    count: '5 albums',
  },
}
