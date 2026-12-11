import type { ReactNode } from 'react'

import { Breadcrumb, type BreadcrumbItem } from '../Breadcrumb/index.ts'
import styles from './PageHead.module.css'

export type PageHeadProps = {
  /** A titled page names itself; a record page is named by its record header below. */
  readonly kind?: 'titled' | 'record'
  readonly trail: readonly BreadcrumbItem[]
  /** The page's name; drawn only by a titled page. */
  readonly title?: string
  /** How many rows the page lists, already formatted; drawn beside the title. */
  readonly count?: ReactNode
  /** Page-level actions: beside the title, or at the right of the trail on a record page. */
  readonly controls?: ReactNode
}

export function PageHead({ kind = 'titled', trail, title, count, controls }: PageHeadProps) {
  const titled = kind === 'titled'
  return (
    <div className={styles.root} data-kind={kind}>
      <div className={styles.trail}>
        <Breadcrumb items={trail} />
        {titled ? null : <div className={styles.controls}>{controls}</div>}
      </div>
      {titled ? (
        <div className={styles.title}>
          <h1 className={styles.heading}>{title}</h1>
          {count == null ? null : <span className={styles.count}>{count}</span>}
          <div className={styles.controls}>{controls}</div>
        </div>
      ) : null}
    </div>
  )
}
