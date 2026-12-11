import type { Meta, StoryObj } from '@storybook/react-vite'

import type { Account } from '../api/session.ts'
import { SignInForm } from './SignInForm.tsx'

const account: Account = {
  username: 'chris',
  displayName: 'Chris',
  roles: ['admin'],
  roleText: 'Admin',
  email: null,
  maximumBitRateKbps: 0,
  musicRootIds: null,
}

const meta = {
  title: 'Admin shell/SignInForm',
  component: SignInForm,
  parameters: { layout: 'fullscreen' },
  args: { signIn: () => Promise.resolve(account), onSignedIn: () => undefined },
} satisfies Meta<typeof SignInForm>

export default meta
type Story = StoryObj<typeof meta>

export const Default: Story = {}
export const WrongPassword: Story = {
  args: { signIn: () => Promise.reject(new Error('Wrong username or password')) },
}
