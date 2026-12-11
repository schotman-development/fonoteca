import { Button, Cover, Mosaic, PageHead, PlaylistRow, Status } from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { type ReactNode, useState } from 'react'

import { coverUrl } from '../../api/albums.ts'
import { type PlaylistItem, playlists } from '../../api/playlists.ts'
import { FailedNotice, Loading, Notice } from '../artists/Notice.tsx'
import { useRemote } from '../artists/useRemote.ts'
import { playlistPath, useOpen } from './links.ts'
import { NameDialog } from './NameDialog.tsx'
import styles from './PlaylistsScreen.module.css'
import { missingOf, noteOf, summaryOf } from './playlistText.ts'

/** The kind of playlist a name is being asked for, or none while the dialog is shut. */
type Naming = 'static' | 'smart' | null

export const NEW_SMART_PATH = '/playlists/new-smart'

export function PlaylistsScreen() {
  const { remote, reload } = useRemote(playlists.list, 'playlists')
  const navigate = useNavigate()
  const [naming, setNaming] = useState<Naming>(null)

  const create = async (name: string) => {
    if (naming === 'smart') {
      void navigate({ to: NEW_SMART_PATH, search: { name } })
      return
    }
    const made = await playlists.create(name)
    void navigate({ to: playlistPath(made.playlist.id) })
  }

  return (
    <div className={styles.frame}>
      <PageHead
        title="Playlists"
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Playlists' }]}
        count={remote.status === 'ready' ? remote.data.count.toLocaleString('en-GB') : undefined}
        controls={
          <>
            <Button variant="ghost" size="sm" onClick={() => setNaming('smart')}>
              New smart playlist
            </Button>
            <Button variant="secondary" size="sm" icon="plus" onClick={() => setNaming('static')}>
              New playlist
            </Button>
          </>
        }
      />
      <div className={styles.rows}>
        {remote.status === 'loading' ? <Loading what="playlists" /> : null}
        {remote.status === 'failed' ? <FailedNotice remote={remote} retry={reload} /> : null}
        {remote.status === 'ready' && remote.data.playlists.length === 0 ? (
          <Notice title="No playlists yet">
            A playlist is a file in the Playlists folder of the library. Make one with New playlist.
          </Notice>
        ) : null}
        {remote.status === 'ready'
          ? remote.data.playlists.map((item) => <Row key={item.id} item={item} />)
          : null}
      </div>
      {naming ? (
        <NameDialog
          title={naming === 'smart' ? 'New smart playlist' : 'New playlist'}
          confirmLabel={naming === 'smart' ? 'Continue' : 'Create'}
          open
          onClose={() => setNaming(null)}
          onSubmit={create}
        />
      ) : null}
    </div>
  )
}

function Row({ item }: { readonly item: PlaylistItem }) {
  const open = useOpen()
  const to = playlistPath(item.id)
  return (
    <PlaylistRow
      href={to}
      onClick={open(to)}
      name={item.name}
      summary={summaryOf(item)}
      cover={playlistCover(item, 48)}
      missing={
        item.missingCount > 0 ? (
          <Status tone="warning">{missingOf(item.missingCount)}</Status>
        ) : undefined
      }
      note={noteOf(item)}
    />
  )
}

/** Up to four different album covers; one alone fills the frame, none leaves the row's own icon. */
export function playlistCover(item: PlaylistItem, size: 48 | 64): ReactNode {
  const [only, ...others] = item.coverIds
  if (only === undefined) return undefined
  if (others.length === 0)
    return <Cover name={item.name} src={coverUrl(only, size * 2)} size={size} />
  return (
    <Mosaic
      size={size}
      covers={item.coverIds.map((id) => ({ name: id, src: coverUrl(id, size) }))}
    />
  )
}
