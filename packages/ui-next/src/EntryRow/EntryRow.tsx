import type { ButtonHTMLAttributes } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import styles from './EntryRow.module.css'

export type EntryRowProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> & {
  readonly name: string
  /** What the catalogue says this entry is, for example "Kind of Blue (album)". */
  readonly catalogue?: string | undefined
  readonly modified: string
  readonly size: string
  readonly icon?: IconName
  /** Audio can be previewed: hovering shows play, and a selected entry shows pause. */
  readonly playable?: boolean
  readonly selected?: boolean
}

export function EntryRow({
  name,
  catalogue,
  modified,
  size,
  icon = 'file',
  playable = false,
  selected = false,
  className,
  type = 'button',
  ...rest
}: EntryRowProps) {
  return (
    <button
      type={type}
      aria-pressed={selected}
      className={className ? `${styles.root} ${className}` : styles.root}
      data-selected={selected || undefined}
      data-playable={playable || undefined}
      {...rest}
    >
      <span className={styles.icon}>
        <Icon className={styles.base} name={icon} size={20} />
        {playable ? <Icon className={styles.play} name="play" size={20} /> : null}
        {playable ? <Icon className={styles.pause} name="pause" size={20} /> : null}
      </span>
      <span className={styles.name}>{name}</span>
      <span className={styles.meta}>{catalogue}</span>
      <span className={styles.meta}>{modified}</span>
      <span className={styles.meta}>{size}</span>
    </button>
  )
}
