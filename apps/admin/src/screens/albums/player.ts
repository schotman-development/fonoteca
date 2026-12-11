import { useSyncExternalStore } from 'react'

import { streamUrl } from '../../api/albums.ts'

/** One audio element for the page: starting a song stops the one playing, and a queue plays on. */
const audio = new Audio()
let upNext: readonly string[] = []
let playingId: string | undefined
const listeners = new Set<() => void>()

const announce = () => {
  for (const listener of listeners) listener()
}

function start(songId: string | undefined, following: readonly string[]) {
  upNext = following
  playingId = songId
  if (songId !== undefined) {
    audio.src = streamUrl(songId)
    audio.play().catch(stop)
  }
  announce()
}

function stop() {
  audio.pause()
  start(undefined, [])
}

audio.addEventListener('ended', () => start(upNext[0], upNext.slice(1)))
audio.addEventListener('error', stop)

const subscribe = (listener: () => void) => {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

/** Plays `songIds` from the first; asked for the song already playing, it pauses instead. */
export function playFrom(songIds: readonly string[]): void {
  const [first, ...following] = songIds
  if (first === undefined) return
  if (first === playingId) stop()
  else start(first, following)
}

export const usePlayingSong = (): string | undefined =>
  useSyncExternalStore(subscribe, () => playingId)
