import { NavItem, type NavItemProps } from '../NavItem/index.ts'
import { Passes, type PassesProps } from '../Passes/index.ts'
import styles from './Sidebar.module.css'

export type SidebarProps = {
  /** Groups of items, each set apart from the one before. */
  readonly groups: readonly (readonly NavItemProps[])[]
  /** Items pinned to the bottom, above the passes. */
  readonly footerItems?: readonly NavItemProps[]
  /** The pass running now; leave out when none is. */
  readonly passes?: PassesProps
}

export function Sidebar({ groups, footerItems = [], passes }: SidebarProps) {
  return (
    <nav className={styles.root} aria-label="Main">
      <div className={styles.brand}>
        <span className={styles.mark} aria-hidden="true" />
        <span className={styles.name}>Fonoteca</span>
      </div>
      {groups.map((group) => (
        <div key={group.map((item) => item.label).join()} className={styles.group}>
          {group.map((item) => (
            <NavItem key={item.label} {...item} />
          ))}
        </div>
      ))}
      <div className={styles.footer}>
        {footerItems.map((item) => (
          <NavItem key={item.label} {...item} />
        ))}
        {passes ? <Passes {...passes} /> : null}
      </div>
    </nav>
  )
}
