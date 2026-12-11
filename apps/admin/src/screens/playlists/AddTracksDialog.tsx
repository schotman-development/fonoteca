import { Button, Dialog, FilterField } from '@fonoteca/ui-next'
import { useEffect, useState } from 'react'

import { find, type SearchHit } from '../../api/find.ts'
import { Notice } from '../artists/Notice.tsx'
import styles from './AddTracksDialog.module.css'
import { problemOf } from './problem.ts'

const TYPING_PAUSE_MS = 250
const LEAST_LETTERS = 2

type Found =
  | { readonly state: 'idle' }
  | { readonly state: 'searching' }
  | { readonly state: 'failed'; readonly message: string }
  | { readonly state: 'ready'; readonly songs: readonly SearchHit[] }

export type AddTracksDialogProps = {
  readonly open: boolean
  readonly onClose: () => void
  /** Rejects with the sentence to show where the playlist refused. */
  readonly onAdd: (songId: string) => Promise<void>
}

/** Search the library's songs and append them one by one; the dialog stays open for the next. */
export function AddTracksDialog({ open, onClose, onAdd }: AddTracksDialogProps) {
  const [text, setText] = useState('')
  const [found, setFound] = useState<Found>({ state: 'idle' })
  const [added, setAdded] = useState<ReadonlySet<string>>(new Set())
  const [problem, setProblem] = useState<string | null>(null)

  useEffect(() => {
    const query = text.trim()
    if (query.length < LEAST_LETTERS) {
      setFound({ state: 'idle' })
      return
    }
    let stale = false
    setFound({ state: 'searching' })
    const pause = setTimeout(() => {
      find.search(query, 'Song').then(
        (hits) => {
          if (!stale) setFound({ state: 'ready', songs: hits.filter((hit) => hit.id !== null) })
        },
        (error: unknown) => {
          if (!stale) setFound({ state: 'failed', message: problemOf(error) })
        },
      )
    }, TYPING_PAUSE_MS)
    return () => {
      stale = true
      clearTimeout(pause)
    }
  }, [text])

  const add = async (songId: string) => {
    setProblem(null)
    try {
      await onAdd(songId)
      setAdded((already) => new Set(already).add(songId))
    } catch (error) {
      setProblem(problemOf(error))
    }
  }

  return (
    <Dialog
      title="Add tracks"
      description="Search the library for songs to put at the end of the playlist."
      size="md"
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose()
      }}
    >
      <FilterField
        aria-label="Search songs"
        placeholder="Search songs"
        value={text}
        onChange={(event) => setText(event.target.value)}
      />
      {problem ? (
        <p className={styles.problem} role="alert">
          {problem}
        </p>
      ) : null}
      <Results found={found} added={added} onAdd={(id) => void add(id)} />
    </Dialog>
  )
}

function Results({
  found,
  added,
  onAdd,
}: {
  readonly found: Found
  readonly added: ReadonlySet<string>
  readonly onAdd: (songId: string) => void
}) {
  if (found.state === 'idle') return null
  if (found.state === 'searching') return <Notice title="Searching" />
  if (found.state === 'failed') return <Notice title="The search failed">{found.message}</Notice>
  if (found.songs.length === 0) return <Notice title="No songs match" />
  return (
    <ul className={styles.list}>
      {found.songs.map((song) => {
        const id = song.id ?? ''
        return (
          <li key={id} className={styles.row}>
            <span className={styles.text}>
              <span className={styles.title}>{song.title}</span>
              <span className={styles.meta}>
                {[song.artist, song.album].filter(Boolean).join(' · ')}
              </span>
            </span>
            <Button
              size="sm"
              variant={added.has(id) ? 'ghost' : 'secondary'}
              disabled={added.has(id)}
              onClick={() => onAdd(id)}
              aria-label={`Add ${song.title}`}
            >
              {added.has(id) ? 'Added' : 'Add'}
            </Button>
          </li>
        )
      })}
    </ul>
  )
}
