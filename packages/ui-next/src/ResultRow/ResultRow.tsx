import type { AnchorHTMLAttributes, ReactNode } from 'react'

import { Icon } from '../Icon/Icon.tsx'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'

export type ResultRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly title: string
  /** "Type · detail", e.g. "Album · Miles Davis · 1959". */
  readonly detail: string
  readonly shape?: 'square' | 'round'
  /** The picture; without one a placeholder icon stands in for a missing cover. */
  readonly cover?: ReactNode
}

/** A search hit: the whole row is one link. */
export function ResultRow({
  title,
  detail,
  shape = 'square',
  cover,
  className,
  ...rest
}: ResultRowProps) {
  return (
    <div className={`${parts.row} ${parts.interactive}`} style={{ paddingBlock: 'var(--space-6)' }}>
      <RowCover shape={shape}>{cover}</RowCover>
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={parts.title}>{title}</span>
        </a>
        <span className={parts.detail}>{detail}</span>
      </span>
      <span className={`${parts.chevron} ${parts.reveal}`}>
        <Icon name="chevron-right" size={16} />
      </span>
    </div>
  )
}
