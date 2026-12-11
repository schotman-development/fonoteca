import { useNavigate } from '@tanstack/react-router'
import type { MouseEvent, ReactNode } from 'react'

/**
 * The kit's rows and breadcrumb draw real anchors. This lets the router take a plain click on any
 * of them, leaving new-tab clicks and outside addresses to the browser.
 */
export function InternalLinks({ children }: { readonly children: ReactNode }) {
  const navigate = useNavigate()
  const follow = (event: MouseEvent<HTMLDivElement>) => {
    if (event.defaultPrevented || event.button !== 0) return
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
    const anchor = (event.target as Element).closest('a')
    const href = anchor?.getAttribute('href')
    if (!anchor || !href?.startsWith('/') || anchor.target === '_blank') return
    event.preventDefault()
    void navigate({ to: href })
  }
  // biome-ignore lint/a11y/useKeyWithClickEvents: the anchors inside are the keyboard's way in; this only routes their clicks.
  // biome-ignore lint/a11y/noStaticElementInteractions: see above.
  return <div onClick={follow}>{children}</div>
}
