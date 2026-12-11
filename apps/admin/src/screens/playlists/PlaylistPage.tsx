import { playlists } from '../../api/playlists.ts'
import { FailedNotice, Loading } from '../artists/Notice.tsx'
import { useRemote } from '../artists/useRemote.ts'
import { SmartPlaylist } from './SmartPlaylist.tsx'
import { StaticPlaylist } from './StaticPlaylist.tsx'

/** One playlist: a static one is its lines, a smart one is its rules. */
export function PlaylistPage({ id }: { readonly id: string }) {
  const { remote, reload } = useRemote(() => playlists.find(id), id)
  if (remote.status === 'loading') return <Loading what="the playlist" />
  if (remote.status === 'failed') return <FailedNotice remote={remote} retry={reload} />
  const view = remote.data
  return view.rules ? (
    <SmartPlaylist key={id} saved={view} />
  ) : (
    <StaticPlaylist key={id} initial={view} />
  )
}
