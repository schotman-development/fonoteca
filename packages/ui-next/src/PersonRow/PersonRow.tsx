import type { AnchorHTMLAttributes, ReactNode } from 'react'
import { RowCover } from '../RowParts/RowCover.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './PersonRow.module.css'

export type PersonRowProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'title'> & {
  readonly name: string
  readonly detail: string
  /** The portrait; without one the name's initials are shown. */
  readonly portrait?: ReactNode
  /** Usually a Status such as "Following". */
  readonly status?: ReactNode
  /** e.g. "12 albums". */
  readonly count?: string
  /** A second figure before the count, such as a composer's "41 works". */
  readonly extraCount?: string
}

const INITIAL_COUNT = 2

function initialsOf(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, INITIAL_COUNT)
    .map((word) => word.charAt(0).toUpperCase())
    .join('')
}

/** An artist or composer in a list: portrait, name, and what the library holds of them. */
export function PersonRow({
  name,
  detail,
  portrait,
  status,
  count,
  extraCount,
  className,
  ...rest
}: PersonRowProps) {
  return (
    <div className={`${parts.row} ${parts.interactive} ${styles.root}`}>
      <RowCover shape="round">
        {portrait ?? <span className={styles.initials}>{initialsOf(name)}</span>}
      </RowCover>
      <span className={parts.text}>
        <a className={className ? `${parts.link} ${className}` : parts.link} {...rest}>
          <span className={parts.title}>{name}</span>
        </a>
        <span className={parts.detail}>{detail}</span>
      </span>
      {status ? <span className={styles.status}>{status}</span> : null}
      {extraCount ? <span className={`${parts.meta} ${styles.count}`}>{extraCount}</span> : null}
      {count ? <span className={`${parts.meta} ${styles.count}`}>{count}</span> : null}
    </div>
  )
}
