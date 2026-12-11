import { Button, Cover, FilterField, Menu, PageHead, WorkRow } from '@fonoteca/ui-next'
import { useEffect, useState } from 'react'

import { coverUrl } from '../../api/artists.ts'
import { works } from '../../api/works.ts'
import { InternalLinks } from '../artists/InternalLinks.tsx'
import { FailedNotice, Loading, Notice } from '../artists/Notice.tsx'
import { PAGE_SIZE, usePagedList } from '../artists/usePagedList.ts'
import styles from './WorksScreen.module.css'
import { recordingsText, serverSort, WORK_SORTS, type WorkSearch } from './workSearch.ts'

const FILTER_DEBOUNCE_MS = 250
const COVER_SIZE = 28

export const workPath = (id: string) => `/works/${encodeURIComponent(id)}`

export function WorksScreen({
  search,
  onSearch,
}: {
  readonly search: WorkSearch
  readonly onSearch: (next: WorkSearch) => void
}) {
  const sort = serverSort(search)
  const list = usePagedList(
    (offset) => works.list({ q: search.q ?? '', sort, offset, count: PAGE_SIZE }),
    `${search.q}|${sort}`,
  )
  const total = list.remote.status === 'ready' ? list.remote.data.total.toLocaleString('en') : null
  const current = WORK_SORTS.find((choice) => choice.value === (search.sort ?? 'title'))

  return (
    <InternalLinks>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }]}
        title="Works"
        count={total}
        controls={
          <>
            <FilterBox value={search.q ?? ''} onChange={(q) => onSearch({ ...search, q })} />
            <Menu
              trigger={
                <Button variant="ghost" trailingIcon="chevron-down">
                  {current?.label}
                </Button>
              }
              entries={WORK_SORTS.map(({ value, label }) => ({ value, label }))}
              onAction={(value) => onSearch({ ...search, sort: value })}
            />
          </>
        }
      />
      <div className={styles.body}>
        {list.remote.status === 'loading' ? <Loading what="works" /> : null}
        {list.remote.status === 'failed' ? (
          <FailedNotice remote={list.remote} retry={list.reload} />
        ) : null}
        {list.remote.status === 'ready' && list.remote.data.items.length === 0 ? (
          search.q ? (
            <Notice title="No match">No work or writer fits that filter.</Notice>
          ) : (
            <Notice title="No works yet">
              Works appear here once songs name the work they are.
            </Notice>
          )
        ) : null}
        {list.remote.status === 'ready' && list.remote.data.items.length > 0 ? (
          <>
            <div className={styles.rows}>
              {list.remote.data.items.map((work) => (
                <WorkRow
                  key={work.id}
                  href={workPath(work.id)}
                  title={work.title}
                  writers={work.writers.join(', ')}
                  recordings={recordingsText(work.recordingCount)}
                  covers={work.covers.map((albumId) => ({
                    albumId,
                    picture: (
                      <Cover
                        name={work.title}
                        src={coverUrl(albumId, COVER_SIZE * 2)}
                        size={COVER_SIZE}
                      />
                    ),
                  }))}
                />
              ))}
            </div>
            {list.remote.data.items.length < list.remote.data.total ? (
              <div className={styles.more}>
                <Button variant="secondary" disabled={list.loadingMore} onClick={list.loadMore}>
                  {list.loadingMore ? 'Loading' : 'Show more'}
                </Button>
              </div>
            ) : null}
          </>
        ) : null}
      </div>
    </InternalLinks>
  )
}

/** Filters as typed, but asks the server only once typing pauses. */
function FilterBox({
  value,
  onChange,
}: {
  readonly value: string
  readonly onChange: (text: string) => void
}) {
  const [text, setText] = useState(value)

  useEffect(() => setText(value), [value])
  // biome-ignore lint/correctness/useExhaustiveDependencies: only a change of the typed text is a reason to ask.
  useEffect(() => {
    if (text === value) return
    const timer = setTimeout(() => onChange(text), FILTER_DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [text])

  return <FilterField value={text} onChange={(event) => setText(event.target.value)} />
}
