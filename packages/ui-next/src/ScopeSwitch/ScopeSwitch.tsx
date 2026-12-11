import { useId } from 'react'

import { ScopeOption } from '../ScopeOption/index.ts'
import styles from './ScopeSwitch.module.css'

export type ScopeChoice = { readonly value: string; readonly label: string }

export type ScopeSwitchProps = {
  readonly label: string
  readonly choices: readonly ScopeChoice[]
  readonly value: string
  readonly onChange: (value: string) => void
  readonly className?: string
}

export function ScopeSwitch({ label, choices, value, onChange, className }: ScopeSwitchProps) {
  const groupName = useId()
  return (
    <div
      role="radiogroup"
      aria-label={label}
      className={className ? `${styles.root} ${className}` : styles.root}
    >
      {choices.map((choice) => (
        <ScopeOption
          key={choice.value}
          name={groupName}
          label={choice.label}
          value={choice.value}
          checked={choice.value === value}
          onChange={() => onChange(choice.value)}
        />
      ))}
    </div>
  )
}
