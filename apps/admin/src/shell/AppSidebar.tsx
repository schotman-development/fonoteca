import { type NavItemProps, Sidebar } from '@fonoteca/ui-next'
import type { MouseEvent } from 'react'

import {
  DESTINATIONS,
  type Destination,
  isCurrent,
  SIDEBAR_FOOTER,
  SIDEBAR_GROUPS,
} from './navigation.ts'

export type AppSidebarProps = {
  readonly pathname: string
  /** Undefined until the first answer, so no count is drawn rather than a wrong one. */
  readonly needsYouCount: number | undefined
  /** The pass running now; undefined when none is. */
  readonly passes: { readonly label: string; readonly value: number } | undefined
  readonly onNavigate: (path: string) => void
}

/** The kit's Sidebar with the app's destinations; links stay real anchors and the router takes the plain click. */
export function AppSidebar({ pathname, needsYouCount, passes, onNavigate }: AppSidebarProps) {
  const item = (destination: Destination): NavItemProps => ({
    icon: destination.icon,
    label: destination.label,
    href: destination.path,
    current: isCurrent(destination.path, pathname),
    ...(destination === DESTINATIONS.needsYou && needsYouCount !== undefined
      ? { count: needsYouCount }
      : {}),
    onClick: followWithRouter(destination.path, onNavigate),
  })

  return (
    <Sidebar
      groups={SIDEBAR_GROUPS.map((group) => group.map(item))}
      footerItems={SIDEBAR_FOOTER.map(item)}
      {...(passes
        ? {
            passes: {
              ...passes,
              href: DESTINATIONS.activity.path,
              current: isCurrent(DESTINATIONS.activity.path, pathname),
              onClick: followWithRouter(DESTINATIONS.activity.path, onNavigate),
            },
          }
        : {})}
    />
  )
}

function followWithRouter(path: string, onNavigate: (path: string) => void) {
  return (event: MouseEvent) => {
    // Leave new-tab and new-window clicks to the browser.
    if (
      event.defaultPrevented ||
      event.button !== 0 ||
      event.metaKey ||
      event.ctrlKey ||
      event.shiftKey
    )
      return
    event.preventDefault()
    onNavigate(path)
  }
}
