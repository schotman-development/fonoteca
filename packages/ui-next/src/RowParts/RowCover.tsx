import type { ReactNode } from 'react'

import { Icon } from '../Icon/Icon.tsx'
import type { IconName } from '../Icon/icons.ts'
import parts from './RowParts.module.css'

export type RowCoverProps = {
  readonly size?: 28 | 40 | 48
  readonly shape?: 'square' | 'round'
  /** Shown when no picture is given. */
  readonly placeholderIcon?: IconName
  /** Adds a play button over the picture, revealed with the row's hover. */
  readonly onListen?: (() => void) | undefined
  readonly listenLabel?: string
  /** The picture itself, usually a Cover atom or an `<img>`. */
  readonly children?: ReactNode
}

/** The picture slot of a catalogue row. */
export function RowCover({
  size = 40,
  shape = 'square',
  placeholderIcon = 'album',
  onListen,
  listenLabel = 'Play',
  children,
}: RowCoverProps) {
  return (
    <span className={parts.cover} data-size={size} data-shape={shape}>
      {children ?? <Icon name={placeholderIcon} size={size === 28 ? 14 : 20} />}
      {onListen ? (
        <button type="button" className={parts.listen} aria-label={listenLabel} onClick={onListen}>
          <Icon name="play" size={16} />
        </button>
      ) : null}
    </span>
  )
}
