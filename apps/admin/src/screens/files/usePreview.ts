import { useCallback, useEffect, useState } from 'react'

import { streamUrl } from '../../api/albums.ts'

export type Preview = {
  /** The song loaded, playing or paused; none once it ends or is let go. */
  readonly songId: string | undefined
  readonly isPlaying: boolean
  readonly seconds: number
  readonly totalSeconds: number
  /** Loads the song and plays it from the start. */
  readonly start: (songId: string) => void
  readonly toggle: () => void
  readonly stop: () => void
}

/** One audio element for the file list: a preview is one file at a time, and leaving the page ends it. */
export function usePreview(): Preview {
  const [audio] = useState(() => new Audio())
  const [songId, setSongId] = useState<string>()
  const [isPlaying, setIsPlaying] = useState(false)
  const [seconds, setSeconds] = useState(0)
  const [totalSeconds, setTotalSeconds] = useState(0)

  const stop = useCallback(() => {
    audio.pause()
    audio.removeAttribute('src')
    setSongId(undefined)
    setIsPlaying(false)
    setSeconds(0)
    setTotalSeconds(0)
  }, [audio])

  useEffect(() => {
    const read = () => {
      setSeconds(audio.currentTime)
      setTotalSeconds(Number.isFinite(audio.duration) ? audio.duration : 0)
    }
    const listeners: [string, () => void][] = [
      ['timeupdate', read],
      ['durationchange', read],
      ['play', () => setIsPlaying(true)],
      ['pause', () => setIsPlaying(false)],
      ['ended', stop],
      ['error', stop],
    ]
    for (const [name, listener] of listeners) audio.addEventListener(name, listener)
    return () => {
      for (const [name, listener] of listeners) audio.removeEventListener(name, listener)
      audio.pause()
    }
  }, [audio, stop])

  const start = useCallback(
    (id: string) => {
      audio.src = streamUrl(id)
      setSongId(id)
      setSeconds(0)
      audio.play().catch(stop)
    },
    [audio, stop],
  )

  const toggle = useCallback(() => {
    if (audio.paused) audio.play().catch(stop)
    else audio.pause()
  }, [audio, stop])

  return { songId, isPlaying, seconds, totalSeconds, start, toggle, stop }
}
