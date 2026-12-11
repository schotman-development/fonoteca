import { Button, ConfirmDialog, createQuestions, Dialog, Menu, toast } from '@fonoteca/ui-next'
import { useState } from 'react'

import { downloads } from '../../api/find.ts'
import {
  type AppliedKind,
  type ImprovementItem,
  type Improvements,
  type PlaylistView,
  playlists,
} from '../../api/playlists.ts'
import { useAccount } from '../../session/SessionGate.tsx'
import { FailedNotice, Loading } from '../artists/Notice.tsx'
import { type Remote, useRemote } from '../artists/useRemote.ts'
import styles from './ImproveMenu.module.css'
import { problemOf } from './problem.ts'

const ask = createQuestions()

const OPTIONS = {
  'missing-files': { label: 'Missing files', group: (found: Improvements) => found.missingFiles },
  'better-quality': {
    label: 'Better quality',
    group: (found: Improvements) => found.betterQuality,
  },
  duplicates: { label: 'Duplicates', group: (found: Improvements) => found.duplicates },
} as const

type OptionKind = keyof typeof OPTIONS

export type ImproveMenuProps = {
  readonly playlistId: string
  /** Changes when the playlist's lines do, so what Improve found is asked again. */
  readonly linesKey: string
  readonly onApplied: (view: PlaylistView) => void
}

/** The Improve button: what could be better about this playlist, and applying it. */
export function ImproveMenu({ playlistId, linesKey, onApplied }: ImproveMenuProps) {
  const { remote, reload } = useRemote(
    () => playlists.improvements(playlistId),
    `${playlistId}|${linesKey}`,
  )
  const [showingBetter, setShowingBetter] = useState(false)

  const apply = async (kind: AppliedKind) => {
    try {
      const applied = await playlists.improve(playlistId, kind)
      onApplied(applied.playlist)
      toast.success(
        kind === 'missing-files'
          ? `Pointed ${applied.count} lines at the files now held`
          : `Took ${applied.count} repeated lines out`,
      )
    } catch (error) {
      toast.error('Nothing was changed', { description: problemOf(error) })
    }
    reload()
  }

  const choose = (value: string) => {
    if (value === 'better-quality') setShowingBetter(true)
    else void apply(value as AppliedKind)
  }

  const found = remote.status === 'ready' ? remote.data : undefined
  return (
    <>
      <Menu
        trigger={
          <Button size="sm" trailingIcon="chevron-down" disabled={found === undefined}>
            {found ? `Improve · ${found.total}` : 'Improve'}
          </Button>
        }
        entries={(Object.keys(OPTIONS) as OptionKind[]).map((kind) => {
          const group = found ? OPTIONS[kind].group(found) : undefined
          return {
            value: kind,
            label: OPTIONS[kind].label,
            count: group?.count ?? 0,
            ...(group ? { detail: group.sentence } : {}),
            disabled: !group || group.count === 0,
          }
        })}
        onAction={choose}
      />
      <BetterQuality
        open={showingBetter}
        remote={remote}
        retry={reload}
        onClose={() => setShowingBetter(false)}
      />
      <ConfirmDialog ask={ask} />
    </>
  )
}

/** One entry per offered album, however many of the playlist's songs are on it. */
function albumsOffered(items: readonly ImprovementItem[]): ImprovementItem[] {
  const seen = new Set<string>()
  return items.filter((item) => {
    const key = `${item.providerId}|${item.offeredAlbumId}`
    if (item.providerId === null || item.offeredAlbumId === null || seen.has(key)) return false
    seen.add(key)
    return true
  })
}

function BetterQuality({
  open,
  remote,
  retry,
  onClose,
}: {
  readonly open: boolean
  readonly remote: Remote<Improvements>
  readonly retry: () => void
  readonly onClose: () => void
}) {
  const mayDownload = useAccount().roles.includes('admin')

  const fetchAlbum = async (item: ImprovementItem) => {
    if (item.providerId === null || item.offeredAlbumId === null) return
    const agreed = await ask({
      title: 'Download and replace this album?',
      description: `${item.sentence} Fetching it is a download and replaces the copy held; the old files go to the archive.`,
      confirmLabel: 'Download and replace',
      tone: 'danger',
    })
    if (!agreed) return
    try {
      await downloads.start(item.providerId, item.offeredAlbumId, item.heldAlbumId)
      toast.success('Download started', { description: 'Follow it on the Downloads screen.' })
    } catch (error) {
      toast.error('The download did not start', { description: problemOf(error) })
    }
  }

  return (
    <Dialog
      title="Better quality"
      description="Albums these songs are on that a shop sells in better quality than the copy held."
      size="md"
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose()
      }}
    >
      {remote.status === 'loading' ? <Loading what="what is on offer" /> : null}
      {remote.status === 'failed' ? <FailedNotice remote={remote} retry={retry} /> : null}
      {remote.status === 'ready' ? (
        <ul className={styles.list}>
          {albumsOffered(remote.data.betterQuality.items).map((item) => (
            <li key={`${item.providerId}|${item.offeredAlbumId}`} className={styles.row}>
              <span className={styles.sentence}>{item.sentence}</span>
              {mayDownload ? (
                <Button size="sm" onClick={() => void fetchAlbum(item)}>
                  Download
                </Button>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </Dialog>
  )
}
