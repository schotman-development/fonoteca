import type { HTMLAttributes } from 'react'

import { Button } from '../Button/index.ts'
import { Progress } from '../Progress/index.ts'
import styles from './PreviewPlayer.module.css'

export type PreviewPlayerProps = Omit<HTMLAttributes<HTMLDivElement>, 'children'> & {
  readonly playing: boolean
  /** 0 to 1. */
  readonly value: number
  /** Already formatted, for example "1:44 / 5:37". */
  readonly time: string
  /** Names what plays, for the button and the bar. */
  readonly label: string
  readonly onToggle: () => void
}

/** The listen row of the file inspector: a play or pause button, how far, and the clock. */
export function PreviewPlayer({
  playing,
  value,
  time,
  label,
  onToggle,
  className,
  ...rest
}: PreviewPlayerProps) {
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root} {...rest}>
      <Button
        icon={playing ? 'pause' : 'play'}
        aria-label={`${playing ? 'Pause' : 'Play'} ${label}`}
        onClick={onToggle}
      />
      <Progress className={styles.bar} value={value} label={`Played of ${label}`} />
      <span className={styles.time}>{time}</span>
    </div>
  )
}
