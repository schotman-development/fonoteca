import { useNavigate } from '@tanstack/react-router'
import type { MouseEvent } from 'react'

export const playlistPath = (id: string) => `/playlists/${encodeURIComponent(id)}`

/** A click handler that opens `to` in the router, leaving a modified click to the browser. */
export function useOpen(): (to: string) => (event: MouseEvent) => void {
  const navigate = useNavigate()
  return (to) => (event) => {
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.button !== 0) return
    event.preventDefault()
    void navigate({ to })
  }
}
