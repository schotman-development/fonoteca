import type { Meta, StoryObj } from '@storybook/react-vite'

import { Icon } from './Icon.tsx'
import { ICONS, type IconName } from './icons.ts'

const meta = {
  title: 'Atoms/Icon',
  component: Icon,
  args: { name: 'home', size: 20 },
  argTypes: {
    name: { control: 'select', options: Object.keys(ICONS) },
    size: { control: 'inline-radio', options: [12, 14, 16, 18, 20, 28] },
  },
} satisfies Meta<typeof Icon>

export default meta
type Story = StoryObj<typeof meta>

export const Single: Story = {}

export const Labelled: Story = { args: { name: 'alert', label: 'Warning' } }

export const AllIcons: Story = {
  render: ({ size = 20 }) => (
    <ul
      style={{
        display: 'grid',
        gridTemplateColumns: 'repeat(auto-fill, 112px)',
        gap: 'var(--space-12)',
        margin: 0,
        padding: 0,
        listStyle: 'none',
        color: 'var(--color-text-primary)',
      }}
    >
      {(Object.keys(ICONS) as IconName[]).map((name) => (
        <li
          key={name}
          style={{
            display: 'grid',
            justifyItems: 'center',
            gap: 'var(--space-6)',
            fontSize: 'var(--font-size-xs)',
            color: 'var(--color-text-secondary)',
          }}
        >
          <Icon name={name} size={size} />
          {name}
        </li>
      ))}
    </ul>
  ),
}

export const Sizes: Story = {
  render: () => (
    <div
      style={{
        display: 'flex',
        gap: 'var(--space-16)',
        alignItems: 'center',
        color: 'var(--color-text-primary)',
      }}
    >
      {([12, 14, 16, 18, 20, 28] as const).map((size) => (
        <Icon key={size} name="album" size={size} />
      ))}
    </div>
  ),
}
