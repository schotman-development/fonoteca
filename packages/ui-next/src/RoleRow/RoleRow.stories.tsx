import type { Meta, StoryObj } from '@storybook/react-vite'
import { Link } from '../Link/Link.tsx'
import { RoleRow } from './RoleRow.tsx'

const meta = {
  title: 'Rows/Catalogue/Role row',
  component: RoleRow,
  args: { roleName: 'Producer' },
} satisfies Meta<typeof RoleRow>

export default meta
type Story = StoryObj<typeof meta>

export const OnePerson: Story = {
  render: (args) => (
    <RoleRow {...args}>
      <Link href="#">Teo Macero</Link>
    </RoleRow>
  ),
}
export const SeveralPeople: Story = {
  render: (args) => (
    <RoleRow {...args} roleName="Engineer">
      <Link href="#">Fred Plaut</Link>
      <Link href="#">Irving Townsend</Link>
    </RoleRow>
  ),
}
