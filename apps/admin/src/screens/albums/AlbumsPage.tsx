import {
  AlbumRow,
  Button,
  ColumnHeader,
  FilterField,
  Menu,
  type MenuEntry,
  PageHead,
  Status,
  type StatusTone,
} from '@fonoteca/ui-next'
import { getRouteApi, useNavigate } from '@tanstack/react-router'
import { type MouseEvent, useEffect, useState } from 'react'

import {
  type AlbumListEntry,
  type AlbumQuery,
  type AlbumStatus,
  albums,
  coverUrl,
} from '../../api/albums.ts'
import styles from './AlbumsPage.module.css'
import { type AlbumsSearch, HEALTHS, SORTS, STATUSES } from './albumsSearch.ts'
import { Notice } from './Notice.tsx'
import { playFrom } from './player.ts'

const route = getRouteApi('/albums')
const PAGE_SIZE = 50
const TYPING_PAUSE_MS = 250
const FILTER_PREFIX = { status: 'status:', health: 'health:' } as const

const STATUS_TONES: Record<AlbumStatus, StatusTone> = {
  Unidentified: 'danger',
  Duplicate: 'warning',
  Upgrade: 'accent',
}

type Listing =
  | { readonly state: 'loading' }
  | { readonly state: 'failed'; readonly message: string }
  | { readonly state: 'ready'; readonly items: readonly AlbumListEntry[]; readonly total: number }

/** Albums: every album the library holds, and the folders of songs no album tag names. */
export function AlbumsPage() {
  const search = route.useSearch()
  const navigate = useNavigate()
  const [typed, setTyped] = useState(search.q ?? '')
  const [listing, setListing] = useState<Listing>({ state: 'loading' })
  const [loadingMore, setLoadingMore] = useState(false)
  const [attempt, setAttempt] = useState(0)

  const change = (next: AlbumsSearch) =>
    void navigate({ to: '/albums', search: next, replace: true })

  // biome-ignore lint/correctness/useExhaustiveDependencies: only typing restarts the pause.
  useEffect(() => {
    if (typed === (search.q ?? '')) return
    const pause = setTimeout(() => change({ ...search, q: typed || undefined }), TYPING_PAUSE_MS)
    return () => clearTimeout(pause)
  }, [typed])

  // biome-ignore lint/correctness/useExhaustiveDependencies: `search` is read through its parts.
  useEffect(() => {
    let current = true
    setListing({ state: 'loading' })
    albums.list(toQuery(search, 0)).then(
      (page) => current && setListing({ state: 'ready', items: page.items, total: page.total }),
      (error: unknown) =>
        current &&
        setListing({
          state: 'failed',
          message: error instanceof Error ? error.message : String(error),
        }),
    )
    return () => {
      current = false
    }
  }, [search.q, search.sort, search.status, search.health, attempt])

  async function loadMore() {
    if (listing.state !== 'ready') return
    setLoadingMore(true)
    try {
      const page = await albums.list(toQuery(search, listing.items.length))
      setListing({ state: 'ready', items: [...listing.items, ...page.items], total: page.total })
    } catch (error) {
      setListing({
        state: 'failed',
        message: error instanceof Error ? error.message : String(error),
      })
    } finally {
      setLoadingMore(false)
    }
  }

  const filtering =
    search.q !== undefined || search.status !== undefined || search.health !== undefined
  const clearFilters = () => {
    setTyped('')
    change(search.sort === undefined ? {} : { sort: search.sort })
  }

  return (
    <div className={styles.frame}>
      <PageHead
        title="Albums"
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Albums' }]}
        count={listing.state === 'ready' ? listing.total.toLocaleString('en-GB') : undefined}
        controls={
          <>
            <FilterField
              className={styles.field}
              value={typed}
              onChange={(event) => setTyped(event.target.value)}
            />
            <FiltersMenu search={search} onChange={change} />
            <SortMenu search={search} onChange={change} />
          </>
        }
      />
      <ActiveFilters search={search} onChange={change} />
      <div className={styles.list}>
        <ColumnHeader columns="albums" />
        <Body
          listing={listing}
          filtering={filtering}
          loadingMore={loadingMore}
          onMore={() => void loadMore()}
          onRetry={() => setAttempt((count) => count + 1)}
          onClear={clearFilters}
        />
      </div>
    </div>
  )
}

function toQuery(search: AlbumsSearch, offset: number): AlbumQuery {
  return { ...search, offset, count: PAGE_SIZE }
}

function FiltersMenu({
  search,
  onChange,
}: {
  readonly search: AlbumsSearch
  readonly onChange: (next: AlbumsSearch) => void
}) {
  const entries: MenuEntry[] = [
    { separator: 'Status' },
    ...STATUSES.map((status) => ({
      value: FILTER_PREFIX.status + status.value,
      label: status.label,
      ...(search.status === status.value ? { icon: 'check' as const } : {}),
    })),
    { separator: 'Missing' },
    ...HEALTHS.map((health) => ({
      value: FILTER_PREFIX.health + health.value,
      label: health.label,
      ...(search.health === health.value ? { icon: 'check' as const } : {}),
    })),
  ]
  const choose = (value: string) => {
    if (value.startsWith(FILTER_PREFIX.status)) {
      const status = STATUSES.find((each) => FILTER_PREFIX.status + each.value === value)?.value
      onChange({ ...search, status: search.status === status ? undefined : status })
    } else {
      const health = HEALTHS.find((each) => FILTER_PREFIX.health + each.value === value)?.value
      onChange({ ...search, health: search.health === health ? undefined : health })
    }
  }
  return (
    <Menu
      trigger={
        <Button variant="ghost" icon="settings" aria-label="Filters">
          Filters
        </Button>
      }
      entries={entries}
      onAction={choose}
    />
  )
}

function SortMenu({
  search,
  onChange,
}: {
  readonly search: AlbumsSearch
  readonly onChange: (next: AlbumsSearch) => void
}) {
  const current = SORTS.find((sort) => sort.value === (search.sort ?? 'RecentlyAdded'))
  return (
    <Menu
      trigger={
        <Button variant="ghost" trailingIcon="chevron-down" aria-label="Sort albums">
          {current?.label}
        </Button>
      }
      entries={SORTS.map((sort) => ({
        value: sort.value,
        label: sort.label,
        ...(sort.value === current?.value ? { icon: 'check' as const } : {}),
      }))}
      onAction={(value) => {
        const sort = SORTS.find((each) => each.value === value)?.value
        onChange({ ...search, sort: sort === 'RecentlyAdded' ? undefined : sort })
      }}
    />
  )
}

function ActiveFilters({
  search,
  onChange,
}: {
  readonly search: AlbumsSearch
  readonly onChange: (next: AlbumsSearch) => void
}) {
  const status = STATUSES.find((each) => each.value === search.status)
  const health = HEALTHS.find((each) => each.value === search.health)
  if (!status && !health) return null
  return (
    <div className={styles.chips}>
      {status ? (
        <Button
          size="sm"
          variant="tinted"
          trailingIcon="x"
          onClick={() => onChange({ ...search, status: undefined })}
        >
          {status.label}
        </Button>
      ) : null}
      {health ? (
        <Button
          size="sm"
          variant="tinted"
          trailingIcon="x"
          onClick={() => onChange({ ...search, health: undefined })}
        >
          {health.label}
        </Button>
      ) : null}
    </div>
  )
}

function Body({
  listing,
  filtering,
  loadingMore,
  onMore,
  onRetry,
  onClear,
}: {
  readonly listing: Listing
  readonly filtering: boolean
  readonly loadingMore: boolean
  readonly onMore: () => void
  readonly onRetry: () => void
  readonly onClear: () => void
}) {
  const navigate = useNavigate()
  if (listing.state === 'loading') {
    return <Notice title="Loading albums" text="Asking the server for the list." />
  }
  if (listing.state === 'failed') {
    return (
      <Notice title="The albums could not be loaded" text={listing.message}>
        <Button onClick={onRetry}>Try again</Button>
      </Notice>
    )
  }
  if (listing.items.length === 0) {
    return filtering ? (
      <Notice title="No albums match" text="Nothing in the library fits these filters.">
        <Button onClick={onClear}>Clear filters</Button>
      </Notice>
    ) : (
      <Notice
        title="No albums yet"
        text="The library holds no music. Scan it from Files and the albums appear here."
      />
    )
  }

  return (
    <>
      {listing.items.map((entry) => (
        <AlbumEntryRow key={entry.id} entry={entry} navigate={(to) => void navigate({ to })} />
      ))}
      {listing.items.length < listing.total ? (
        <div className={styles.more}>
          <Button onClick={onMore} disabled={loadingMore}>
            {loadingMore ? 'Loading' : `Show more (${listing.total - listing.items.length} left)`}
          </Button>
        </div>
      ) : null}
    </>
  )
}

/** A folder of untagged songs is answered where unidentified music is: the Needs you screens. */
const FOLDER_PATH = '/needs-you'

function AlbumEntryRow({
  entry,
  navigate,
}: {
  readonly entry: AlbumListEntry
  readonly navigate: (to: string) => void
}) {
  const to = entry.isFolder ? FOLDER_PATH : `/albums/${encodeURIComponent(entry.id)}`
  const open = (event: MouseEvent) => {
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.button !== 0) return
    event.preventDefault()
    navigate(to)
  }
  const status = entry.statuses[0]
  return (
    <AlbumRow
      href={to}
      onClick={open}
      folder={entry.isFolder}
      title={entry.name}
      artist={entry.artist ?? ''}
      year={entry.year === null ? '' : String(entry.year)}
      tracks={String(entry.songCount)}
      format={entry.format ?? ''}
      status={status ? <Status tone={STATUS_TONES[status]}>{status}</Status> : undefined}
      cover={
        entry.hasCover ? <img src={coverUrl(entry.id, 96)} alt="" loading="lazy" /> : undefined
      }
      onListen={() => void playFirstSong(entry.id)}
    />
  )
}

async function playFirstSong(albumId: string) {
  const album = await albums.find(albumId)
  playFrom(album.tracks.map((track) => track.id))
}
