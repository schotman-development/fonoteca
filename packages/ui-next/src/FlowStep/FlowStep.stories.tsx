import type { Meta, StoryObj } from '@storybook/react-vite'

import { FlowStep } from './FlowStep.tsx'

const meta = {
  title: 'Shell/FlowStep',
  component: FlowStep,
  parameters: { layout: 'centered' },
  args: { label: 'Identify' },
} satisfies Meta<typeof FlowStep>

export default meta
type Story = StoryObj<typeof meta>

export const CurrentFirst: Story = { args: { current: true } }
export const CurrentAfterAnother: Story = { args: { current: true, afterAnother: true } }
export const LaterFirst: Story = {}
export const LaterAfterAnother: Story = { args: { afterAnother: true } }

const STEPS = ['Scan', 'Identify', 'Enrich', 'Attribute', 'Probe', 'Analyse', 'Write tags']

export const WholeFlow: Story = {
  render: () => (
    <div style={{ display: 'flex', gap: 8 }}>
      {STEPS.map((step, index) => (
        <FlowStep key={step} label={step} current={index === 2} afterAnother={index > 0} />
      ))}
    </div>
  ),
}
