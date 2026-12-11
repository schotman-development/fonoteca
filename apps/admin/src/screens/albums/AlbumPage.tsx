import { Button, Cover, Menu, PageHead, RecordHeader, Tab, TabList } from '@fonoteca/ui-next'
import { getRouteApi, useNavigate } from '@tanstack/react-router'

import { type AlbumView, albums, coverUrl } from '../../api/albums.ts'
import styles from './AlbumPage.module.css'
import { CreditsTab } from './CreditsTab.tsx'
import { EditionsTab } from './EditionsTab.tsx'
import { FilesTab } from './FilesTab.tsx'
import { HistoryTab } from './HistoryTab.tsx'
import { LoadedView } from './LoadedView.tsx'
import { playFrom } from './player.ts'
import { TracksTab } from './TracksTab.tsx'
import { useLoaded } from './useLoaded.ts'

export const ALBUM_TABS = [
  { value: 'tracks', label: 'Tracks' },
  { value: 'editions', label: 'Editions' },
  { value: 'credits', label: 'Credits' },
  { value: 'files', label: 'Files & tags' },
  { value: 'history', label: 'History' },
] as const

export type AlbumTab = (typeof ALBUM_TABS)[number]['value']

const route = getRouteApi('/albums/$id')
const PLAY_ACTION = 'play'

/** One album: its header and the five tabs, the tab being in the address. */
export function AlbumPage() {
  const { id } = route.useParams()
  const { tab = 'tracks' } = route.useSearch()
  const navigate = useNavigate()
  const [album, reload] = useLoaded(() => albums.find(id), id)

  const selectTab = (next: AlbumTab) =>
    void navigate({ to: '/albums/$id', params: { id }, search: { tab: next }, replace: true })

  return (
    <div className={styles.frame}>
      <LoadedView loaded={album} what="the album" onRetry={reload}>
        {(view) => (
          <>
            <PageHead
              kind="record"
              trail={[
                { label: 'Fonoteca', href: '/' },
                { label: 'Albums', href: '/albums' },
                { label: view.entry.name },
              ]}
            />
            <RecordHeader
              kind="album"
              cover={
                <Cover
                  name={view.entry.name}
                  size={48}
                  src={view.entry.hasCover ? coverUrl(view.entry.id, 96) : undefined}
                />
              }
              title={view.entry.name}
              facts={factsOf(view)}
              actions={<MoreMenu view={view} />}
              tabs={
                <TabList label="Album sections">
                  {ALBUM_TABS.map((each) => (
                    <Tab
                      key={each.value}
                      selected={tab === each.value}
                      onClick={() => selectTab(each.value)}
                    >
                      {each.label}
                    </Tab>
                  ))}
                </TabList>
              }
            />
            <section
              role="tabpanel"
              aria-label={ALBUM_TABS.find((each) => each.value === tab)?.label}
            >
              <TabPanel tab={tab} view={view} />
            </section>
          </>
        )}
      </LoadedView>
    </div>
  )
}

const factsOf = ({ entry }: AlbumView) =>
  [entry.artist, entry.year].filter((part) => part !== null && part !== '').join(' · ')

function TabPanel({ tab, view }: { readonly tab: AlbumTab; readonly view: AlbumView }) {
  const id = view.entry.id
  switch (tab) {
    case 'tracks':
      return <TracksTab view={view} />
    case 'editions':
      return <EditionsTab albumId={id} cover={view.entry.hasCover ? coverUrl(id, 96) : undefined} />
    case 'credits':
      return <CreditsTab albumId={id} />
    case 'files':
      return <FilesTab albumId={id} />
    case 'history':
      return <HistoryTab albumId={id} />
  }
}

function MoreMenu({ view }: { readonly view: AlbumView }) {
  return (
    <Menu
      trigger={<Button variant="ghost" icon="more" aria-label="More" />}
      entries={[{ value: PLAY_ACTION, label: 'Play album', icon: 'play' }]}
      onAction={() => playFrom(view.tracks.map((track) => track.id))}
    />
  )
}
