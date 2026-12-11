import { Cover, FilterField, PageHead, Pill, ResultRow } from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { useEffect, useState } from 'react'

import { find, type SearchKind } from '../../api/find.ts'
import styles from './find.module.css'
import { searchDetail, searchTarget } from './findText.ts'
import { useRead } from './useRead.ts'

export const SEARCH_KINDS: readonly { readonly kind: SearchKind | null; readonly label: string }[] =
  [
    { kind: null, label: 'All' },
    { kind: 'Artist', label: 'Artists' },
    { kind: 'Album', label: 'Albums' },
    { kind: 'Song', label: 'Tracks' },
    { kind: 'Work', label: 'Works' },
  ]

const TYPING_PAUSE_MS = 250

export type SearchParams = { readonly q: string; readonly kind: SearchKind | undefined }

export function SearchScreen({ q, kind }: SearchParams) {
  const navigate = useNavigate()
  const [typed, setTyped] = useState(q)
  const hits = useRead(() => find.search(q, kind ?? null), `${q}|${kind ?? ''}`)

  useEffect(() => setTyped(q), [q])
  useEffect(() => {
    if (typed === q) return
    const timer = setTimeout(
      () => void navigate({ to: '/search', search: { q: typed, kind }, replace: true }),
      TYPING_PAUSE_MS,
    )
    return () => clearTimeout(timer)
  }, [typed, q, kind, navigate])

  return (
    <div className={styles.page}>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Search' }]}
        title="Search"
        controls={
          <FilterField
            value={typed}
            onChange={(event) => setTyped(event.target.value)}
            placeholder="Search the library"
            aria-label="Search the library"
          />
        }
      />
      <div className={styles.filters}>
        {SEARCH_KINDS.map((option) => (
          <Pill
            key={option.label}
            active={(kind ?? null) === option.kind}
            onClick={() =>
              void navigate({ to: '/search', search: { q, kind: option.kind ?? undefined } })
            }
          >
            {option.label}
          </Pill>
        ))}
      </div>
      <div>
        {!q.trim() ? (
          <p className={styles.note}>
            Type a name, an album, a track or a work to search the library.
          </p>
        ) : hits.status === 'loading' ? (
          <p className={styles.note} role="status">
            Searching
          </p>
        ) : hits.status === 'failed' ? (
          <p className={`${styles.note} ${styles.error}`} role="alert">
            The search failed: {hits.message}
          </p>
        ) : hits.data.length === 0 ? (
          <p className={styles.note}>Nothing in the library matches “{q}”.</p>
        ) : (
          hits.data.map((hit) => {
            const shape = hit.kind === 'Artist' || hit.kind === 'Work' ? 'round' : 'square'
            const target = searchTarget(hit)
            return (
              <ResultRow
                key={`${hit.kind}:${hit.id ?? hit.musicBrainzId ?? hit.title}:${hit.artist ?? ''}`}
                title={hit.title}
                detail={searchDetail(hit)}
                shape={shape}
                {...(target ? { href: target } : {})}
                {...(hit.hasCover && hit.id
                  ? {
                      cover: (
                        <Cover
                          name={hit.title}
                          shape={shape}
                          size={40}
                          src={`/api/media/covers/${hit.id}?size=96`}
                        />
                      ),
                    }
                  : {})}
              />
            )
          })
        )}
      </div>
    </div>
  )
}
