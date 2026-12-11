import type { Meta, StoryObj } from '@storybook/react-vite'

import { FilterField } from './FilterField.tsx'

const meta = {
  title: 'Forms/Filter field',
  component: FilterField,
} satisfies Meta<typeof FilterField>

export default meta
type Story = StoryObj<typeof meta>

export const Empty: Story = {}
export const Filled: Story = { args: { defaultValue: 'Coltrane' } }
