import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandGroupLabel,
  CommandInput,
  CommandItem,
  CommandList,
} from '@ui-sdk/react/command'
import {
  Dialog,
  DialogBackdrop,
  DialogContent,
  DialogTitle,
  DialogTrigger,
} from '@ui-sdk/react/dialog'
import { type ReactElement, useState } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import { classNames } from '../Overlay/classNames.ts'
import overlay from '../Overlay/Overlay.module.css'
import styles from './CommandPalette.module.css'

export type PaletteCommand = {
  readonly value: string
  readonly label: string
  readonly detail?: string
  readonly icon?: IconName
  /** Words that find the command without being shown. */
  readonly keywords?: readonly string[]
}

export type PaletteGroup = {
  readonly label: string
  readonly commands: readonly PaletteCommand[]
}

export type CommandPaletteProps = {
  readonly groups: readonly PaletteGroup[]
  readonly onAction: (value: string) => void
  /** Usually the header's CommandCenter; it also opens on ⌘K / Ctrl+K. */
  readonly trigger: ReactElement
  readonly placeholder?: string
}

export function CommandPalette({
  groups,
  onAction,
  trigger,
  placeholder = 'Search or run a command',
}: CommandPaletteProps) {
  const [open, setOpen] = useState(false)

  const run = (value: string) => {
    setOpen(false)
    onAction(value)
  }

  return (
    <Dialog open={open} onOpenChange={(next) => setOpen(next)}>
      <DialogTrigger shortcut="mod+k" render={trigger} />
      <DialogBackdrop className={classNames(overlay.backdrop)} />
      <DialogContent className={classNames(overlay.surface, styles.content)}>
        <DialogTitle className={classNames(styles.hidden)}>Search</DialogTitle>
        <Command className={classNames(styles.command)} onAction={run}>
          <div className={styles.field}>
            <Icon name="search" size={18} />
            <CommandInput
              className={classNames(styles.input)}
              aria-label={placeholder}
              placeholder={placeholder}
            />
          </div>
          <CommandEmpty className={classNames(styles.empty)}>Nothing matches.</CommandEmpty>
          <CommandList className={classNames(styles.list)} aria-label="Results">
            {groups.map((group) => (
              <CommandGroup key={group.label}>
                <CommandGroupLabel className={classNames(styles.groupLabel)}>
                  {group.label}
                </CommandGroupLabel>
                {group.commands.map((command) => (
                  <Row key={command.value} command={command} />
                ))}
              </CommandGroup>
            ))}
          </CommandList>
        </Command>
      </DialogContent>
    </Dialog>
  )
}

function Row({ command }: { readonly command: PaletteCommand }) {
  const { value, label, detail, icon, keywords } = command
  return (
    <CommandItem
      value={value}
      label={label}
      {...(keywords ? { keywords: [...keywords] } : {})}
      className={classNames(styles.item)}
    >
      {icon ? <Icon name={icon} size={18} /> : null}
      <span className={styles.label}>{label}</span>
      {detail ? <span className={styles.detail}>{detail}</span> : null}
    </CommandItem>
  )
}
