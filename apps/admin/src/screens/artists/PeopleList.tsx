import { Button, FilterField, Menu, PageHead, Popover, ScopeSwitch } from '@fonoteca/ui-next'
import type { ReactNode } from 'react'
import { useEffect, useState } from 'react'

import { InternalLinks } from './InternalLinks.tsx'
import { type ListSearch, SORTS } from './listSearch.ts'
import { FailedNotice, Loading, Notice } from './Notice.tsx'
import styles from './PeopleList.module.css'
import type { PagedList } from './usePagedList.ts'

const FILTER_DEBOUNCE_MS = 250

export type PeopleListProps<T> = {
  readonly title: string
  readonly shows: readonly { readonly value: string; readonly label: string }[]
  readonly search: ListSearch
  readonly onSearch: (next: ListSearch) => void
  readonly list: PagedList<T>
  readonly row: (entry: T) => ReactNode
  /** What an empty list says when nothing was filtered out of it. */
  readonly nothingHeld: string
}

/** The page of artists and of composers: title, count, filter, sort, scope and the rows. */
export function PeopleList<T>({
  title,
  shows,
  search,
  onSearch,
  list,
  row,
  nothingHeld,
}: PeopleListProps<T>) {
  const total = list.remote.status === 'ready' ? list.remote.data.total.toLocaleString('en') : null
  const sort = SORTS.find((choice) => choice.value === (search.sort ?? 'name')) ?? SORTS[0]
  const narrowed = Boolean(search.q || search.show)

  return (
    <InternalLinks>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }]}
        title={title}
        count={total}
        controls={
          <>
            <FilterBox value={search.q ?? ''} onChange={(q) => onSearch({ ...search, q })} />
            <Popover
              title="Filters"
              align="end"
              trigger={
                <Button variant="ghost" icon="settings">
                  Filters
                </Button>
              }
            >
              <p className={styles.popoverText}>
                The scope above the list and the filter field are everything the library can narrow
                this list by.
              </p>
            </Popover>
            <Menu
              trigger={
                <Button variant="ghost" trailingIcon="chevron-down">
                  {sort.label}
                </Button>
              }
              entries={SORTS.map(({ value, label }) => ({ value, label }))}
              onAction={(value) => onSearch({ ...search, sort: value })}
            />
          </>
        }
      />
      <div className={styles.body}>
        <ScopeSwitch
          label={`Show ${title.toLowerCase()}`}
          choices={shows}
          value={search.show ?? 'all'}
          onChange={(show) => onSearch({ ...search, show })}
        />
        {list.remote.status === 'loading' ? <Loading what={title.toLowerCase()} /> : null}
        {list.remote.status === 'failed' ? (
          <FailedNotice remote={list.remote} retry={list.reload} />
        ) : null}
        {list.remote.status === 'ready' && list.remote.data.items.length === 0 ? (
          narrowed ? (
            <Notice title="No match">Nothing in {title.toLowerCase()} fits that filter.</Notice>
          ) : (
            <Notice title={`No ${title.toLowerCase()} yet`}>{nothingHeld}</Notice>
          )
        ) : null}
        {list.remote.status === 'ready' && list.remote.data.items.length > 0 ? (
          <>
            <div className={styles.rows}>{list.remote.data.items.map(row)}</div>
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
