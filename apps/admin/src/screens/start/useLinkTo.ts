import { useNavigate } from '@tanstack/react-router'
import type { MouseEvent } from 'react'

function isPlainClick(event: MouseEvent): boolean {
  return !(
    event.defaultPrevented ||
    event.button !== 0 ||
    event.metaKey ||
    event.ctrlKey ||
    event.shiftKey
  )
}

/**
 * A real anchor's props for `path`: the browser keeps new-tab clicks, the router takes a plain one.
 */
export function useLinkTo() {
  const navigate = useNavigate()
  return (path: string) => ({
    href: path,
    onClick: (event: MouseEvent) => {
      if (!isPlainClick(event)) return
      event.preventDefault()
      void navigate({ to: path })
    },
  })
}

/**
 * For anchors the kit draws with only an `href` (the breadcrumb): put on their container, it hands an
 * in-app link's plain click to the router instead of loading the page again.
 */
export function useRouterClicks() {
  const navigate = useNavigate()
  return (event: MouseEvent) => {
    if (!isPlainClick(event) || !(event.target instanceof Element)) return
    const href = event.target.closest('a')?.getAttribute('href')
    if (!href?.startsWith('/')) return
    event.preventDefault()
    void navigate({ to: href })
  }
}
