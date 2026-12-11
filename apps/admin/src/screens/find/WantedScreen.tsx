import {
  Button,
  Cover,
  Link,
  Menu,
  PageHead,
  QobuzTrackRow,
  RecordHeader,
  WantedRow,
} from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { useState } from 'react'

import { downloads, type WantedAlbum, type WantedOfferDetail, wanted } from '../../api/find.ts'
import { ApiError } from '../../api/http.ts'
import styles from './find.module.css'
import { bestOffer, formatDuration, wantedKey, wantedWhy } from './findText.ts'
import { useRead } from './useRead.ts'

export type WantedReasonFilter = 'Upgrade' | 'NotHeld'
export type WantedParams = {
  readonly reason: WantedReasonFilter | undefined
  readonly open: string | undefined
}

const REASON_ENTRIES = [
  { value: 'All', label: 'All reasons' },
  { value: 'Upgrade', label: 'Upgrade' },
  { value: 'NotHeld', label: 'Not in your library' },
]

function matches(album: WantedAlbum, reason: WantedReasonFilter | undefined): boolean {
  if (reason === undefined) return true
  return reason === 'Upgrade' ? album.reason === 'Upgrade' : album.reason !== 'Upgrade'
}

function sleeve(album: WantedAlbum): string | undefined {
  if (album.upgrade) return `/api/media/covers/${album.upgrade.heldAlbumId}?size=96`
  return bestOffer(album)?.coverUrl ?? undefined
}

export function WantedScreen({ reason, open }: WantedParams) {
  const navigate = useNavigate()
  const list = useRead(wanted.list, 'wanted')
  const show = (next: Partial<WantedParams>) =>
    void navigate({ to: '/wanted', search: { reason, open, ...next } })

  const albums = list.status === 'ready' ? list.data.albums.filter((a) => matches(a, reason)) : []
  const selected = albums.find((album) => wantedKey(album) === open)
  const label = REASON_ENTRIES.find((entry) => entry.value === (reason ?? 'All'))?.label

  return (
    <div className={styles.split} data-closed={selected ? undefined : ''}>
      <div className={styles.page}>
        <PageHead
          trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Wanted' }]}
          title="Wanted"
          controls={
            <>
              {list.status === 'ready' ? (
                <span className={styles.count}>{albums.length}</span>
              ) : null}
              <Menu
                trigger={
                  <Button variant="ghost" size="sm" trailingIcon="chevron-down">
                    {label}
                  </Button>
                }
                entries={REASON_ENTRIES}
                onAction={(value) =>
                  show({
                    reason: value === 'All' ? undefined : (value as WantedReasonFilter),
                    open: undefined,
                  })
                }
              />
            </>
          }
        />
        {list.status === 'loading' ? (
          <p className={styles.note} role="status">
            Loading what the library wants
          </p>
        ) : list.status === 'failed' ? (
          <p className={`${styles.note} ${styles.error}`} role="alert">
            Wanted could not be read: {list.message}{' '}
            <Button size="sm" onClick={list.reload}>
              Try again
            </Button>
          </p>
        ) : albums.length === 0 ? (
          <p className={styles.note}>
            {reason
              ? 'Nothing is wanted for that reason.'
              : 'Nothing is wanted. Follow artists, or ask for an album, and what is missing shows here.'}
          </p>
        ) : (
          <div>
            {albums.map((album) => {
              const offer = bestOffer(album)
              const art = sleeve(album)
              return (
                <WantedRow
                  key={wantedKey(album)}
                  title={album.title}
                  byline={[album.artist, album.year].filter(Boolean).join(' · ')}
                  why={wantedWhy(album)}
                  availableOnQobuz={offer !== undefined}
                  selected={wantedKey(album) === open}
                  {...(offer?.format ? { format: offer.format } : {})}
                  {...(art ? { cover: <Cover name={album.title} size={40} src={art} /> } : {})}
                  onClick={() => show({ open: wantedKey(album) })}
                />
              )
            })}
          </div>
        )}
      </div>
      {selected ? (
        <Inspector
          key={wantedKey(selected)}
          album={selected}
          onClose={() => show({ open: undefined })}
          onStarted={() => void navigate({ to: '/downloads' })}
        />
      ) : null}
    </div>
  )
}

type InspectorProps = {
  readonly album: WantedAlbum
  readonly onClose: () => void
  readonly onStarted: () => void
}

function Inspector({ album, onClose, onStarted }: InspectorProps) {
  const offer = bestOffer(album)
  const heldAlbumId = album.upgrade?.heldAlbumId ?? null
  const detail = useRead(
    () =>
      offer
        ? wanted.offer(offer.providerId, offer.albumId, heldAlbumId)
        : Promise.reject(new Error('none')),
    `${wantedKey(album)}|${offer?.albumId ?? ''}`,
  )
  const [refused, setRefused] = useState<string | null>(null)
  const [starting, setStarting] = useState(false)

  const start = async () => {
    if (!offer) return
    setStarting(true)
    setRefused(null)
    try {
      await downloads.start(offer.providerId, offer.albumId, heldAlbumId)
      onStarted()
    } catch (error) {
      setRefused(error instanceof ApiError ? error.message : 'The download did not start')
      setStarting(false)
    }
  }

  const art = sleeve(album)
  const facts =
    detail.status === 'ready'
      ? `${detail.data.format} on ${providerName(detail.data)}`
      : (offer?.format ?? '')
  return (
    <aside className={styles.inspector} aria-label={`${album.title}, from a provider`}>
      <RecordHeader
        kind="album"
        cover={<Cover name={album.title} size={64} {...(art ? { src: art } : {})} />}
        title={album.title}
        facts={[
          [album.artist, album.year].filter(Boolean).join(' · '),
          offer ? facts : 'Not on Qobuz',
        ].join(' · ')}
        actions={<Button variant="ghost" size="sm" icon="x" aria-label="Close" onClick={onClose} />}
      />
      {!offer ? (
        <p className={styles.note}>
          No provider offers this album, so there is nothing to download.
        </p>
      ) : detail.status === 'loading' ? (
        <p className={styles.note} role="status">
          Asking the provider for its tracks
        </p>
      ) : detail.status === 'failed' ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          The provider did not answer: {detail.message}
        </p>
      ) : (
        <>
          <div className={styles.tracks}>
            {detail.data.tracks.map((track) => (
              <QobuzTrackRow
                key={track.id}
                number={track.position}
                title={track.title}
                duration={formatDuration(track.durationMs)}
                held={track.held}
              />
            ))}
          </div>
          <DownloadBlock
            album={album}
            detail={detail.data}
            starting={starting}
            refused={refused}
            onStart={() => void start()}
          />
        </>
      )}
    </aside>
  )
}

function providerName(detail: WantedOfferDetail): string {
  return detail.providerId === 'qobuz' ? 'Qobuz' : detail.providerId
}

type DownloadBlockProps = {
  readonly album: WantedAlbum
  readonly detail: WantedOfferDetail
  readonly starting: boolean
  readonly refused: string | null
  readonly onStart: () => void
}

function DownloadBlock({ album, detail, starting, refused, onStart }: DownloadBlockProps) {
  if (!detail.canDownload) {
    return (
      <div className={styles.downloadBlock}>
        <p>
          Search only. {detail.problem ?? `Downloads are not set up for ${providerName(detail)}.`}
        </p>
        <Link href="/settings">Open settings</Link>
      </div>
    )
  }
  const replaces = album.upgrade
  return (
    <div className={styles.downloadBlock}>
      <p>
        {replaces
          ? `Replaces your ${replaces.heldFormat} copy in its folder.`
          : 'Added to your library as a new album.'}
      </p>
      {refused ? (
        <p className={styles.error} role="alert">
          {refused}
        </p>
      ) : null}
      <Button variant="primary" size="sm" disabled={starting} onClick={onStart}>
        {replaces ? 'Download and replace your copy' : 'Download'}
      </Button>
    </div>
  )
}
