import type { AnchorHTMLAttributes } from 'react'

import { Link } from '../Link/index.ts'
import styles from './Site.module.css'

export type SiteProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'children'> & {
  readonly name: string
  /** The site no longer answers, so it is named but not linked. */
  readonly ended?: boolean
  /** The last of a row of sites carries no separating dot after it. */
  readonly last?: boolean
}

/** One entry of a row of places an artist or label can be found, such as "Bandcamp · Wikipedia". */
export function Site({ name, ended = false, last = false, ...rest }: SiteProps) {
  return (
    <span className={styles.root}>
      {ended ? (
        <span className={styles.ended}>{`${name} (ended)`}</span>
      ) : (
        <Link size="sm" {...rest}>
          {name}
        </Link>
      )}
      {last ? null : (
        <span className={styles.dot} aria-hidden="true">
          ·
        </span>
      )}
    </span>
  )
}
