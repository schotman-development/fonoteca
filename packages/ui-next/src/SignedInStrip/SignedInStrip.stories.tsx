import type { Meta, StoryObj } from '@storybook/react-vite'

import { Button } from '../Button/index.ts'
import { SignedInStrip } from './SignedInStrip.tsx'

const meta = {
  title: 'Molecules/Signed-in strip',
  component: SignedInStrip,
  args: { name: 'Chris', caption: 'Signed in as chris' },
} satisfies Meta<typeof SignedInStrip>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {
  args: {
    children: (
      <>
        <Button variant="ghost" size="sm">
          Change password
        </Button>
        <Button variant="ghost" size="sm">
          Sign out
        </Button>
      </>
    ),
  },
}
