import type { Meta, StoryObj } from '@storybook/react-vite'

import { Kbd } from './Kbd.tsx'

const meta = { title: 'Atoms/Kbd', component: Kbd, args: { children: '⌘K' } } satisfies Meta<
  typeof Kbd
>

export default meta
export const Default: StoryObj<typeof meta> = {}
