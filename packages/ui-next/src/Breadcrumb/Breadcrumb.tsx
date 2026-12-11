import { Icon } from '../Icon/index.ts'
import styles from './Breadcrumb.module.css'

export type BreadcrumbItem = {
  readonly label: string
  /** Every item but the last is somewhere to go back to. */
  readonly href?: string
}

export type BreadcrumbProps = {
  readonly items: readonly BreadcrumbItem[]
}

export function Breadcrumb({ items }: BreadcrumbProps) {
  const lastIndex = items.length - 1
  return (
    <nav aria-label="Breadcrumb">
      <ol className={styles.list}>
        {items.map((item, index) => (
          <li key={item.label} className={styles.item}>
            {index > 0 ? <Icon name="chevron-right" size={12} /> : null}
            {index === lastIndex || item.href === undefined ? (
              <span
                className={styles.current}
                aria-current={index === lastIndex ? 'page' : undefined}
              >
                {item.label}
              </span>
            ) : (
              <a className={styles.ancestor} href={item.href}>
                {item.label}
              </a>
            )}
          </li>
        ))}
      </ol>
    </nav>
  )
}
