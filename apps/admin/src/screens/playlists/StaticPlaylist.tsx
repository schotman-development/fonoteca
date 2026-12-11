import {
  Button,
  ColumnHeader,
  ConfirmDialog,
  Cover,
  createQuestions,
  Menu,
  MissingTrackRow,
  PageHead,
  PlaylistTrackRow,
  RecordHeader,
  Toaster,
  toast,
} from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { type DragEvent, useState } from 'react'
import { coverUrl } from '../../api/albums.ts'
import { type PlaylistLine, type PlaylistView, playlists } from '../../api/playlists.ts'
import { playFrom } from '../albums/player.ts'
import { Notice } from '../artists/Notice.tsx'
import { AddTracksDialog } from './AddTracksDialog.tsx'
import { ImproveMenu } from './ImproveMenu.tsx'
import { playlistPath } from './links.ts'
import { NameDialog } from './NameDialog.tsx'
import styles from './PlaylistScreen.module.css'
import { playlistCover } from './PlaylistsScreen.tsx'
import { totalLength, trackLength, tracksOf } from './playlistText.ts'
import { problemOf } from './problem.ts'
import { moved } from './reorder.ts'

const ask = createQuestions()
const ROW_COVER_SIZE = 64
const MENU = { rename: 'rename', delete: 'delete' } as const

/** A static playlist: its file's lines, in order, held or missing. */
export function StaticPlaylist({ initial }: { readonly initial: PlaylistView }) {
  const navigate = useNavigate()
  const [view, setView] = useState(initial)
  const [adding, setAdding] = useState(false)
  const [renaming, setRenaming] = useState(false)
  const [dragging, setDragging] = useState<number | null>(null)
  const [over, setOver] = useState<number | null>(null)
  const { playlist, lines, isWritable } = view

  const change = async (act: () => Promise<PlaylistView>, failure: string) => {
    try {
      setView(await act())
    } catch (error) {
      toast.error(failure, { description: problemOf(error) })
    }
  }

  const remove = (line: PlaylistLine) =>
    void change(() => playlists.removeLine(playlist.id, line.position), 'The line was not removed')

  const drop = (target: number) => {
    if (dragging !== null && dragging !== target) {
      const order = moved(lines.length, dragging, target)
      void change(() => playlists.reorder(playlist.id, order), 'The order was not changed')
    }
    setDragging(null)
    setOver(null)
  }

  const rename = async (name: string) => {
    const renamed = await playlists.rename(playlist.id, name)
    setRenaming(false)
    void navigate({ to: playlistPath(renamed.playlist.id), replace: true })
  }

  const destroy = async () => {
    const agreed = await ask({
      title: `Delete ${playlist.name}?`,
      description: `The file ${playlist.path} goes to the trash. The songs stay in the library.`,
      confirmLabel: 'Delete playlist',
      tone: 'danger',
    })
    if (!agreed) return
    try {
      await playlists.remove(playlist.id)
      void navigate({ to: '/playlists' })
    } catch (error) {
      toast.error('The playlist was not deleted', { description: problemOf(error) })
    }
  }

  const heldIds = lines.flatMap((line) => (line.songId === null ? [] : [line.songId]))
  const findHref = (line: PlaylistLine) =>
    `/search?${new URLSearchParams({ q: [line.artist, line.title].filter(Boolean).join(' '), kind: 'Song' })}`

  return (
    <div className={styles.frame}>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Playlists', href: '/playlists' },
          { label: playlist.name },
        ]}
      />
      <RecordHeader
        kind="playlist"
        cover={playlistCover(playlist, ROW_COVER_SIZE)}
        title={playlist.name}
        titleAction={
          <Button
            variant="ghost"
            size="sm"
            icon="edit"
            aria-label={`Rename ${playlist.name}`}
            disabled={!isWritable}
            onClick={() => setRenaming(true)}
          />
        }
        facts={`${tracksOf(playlist.songCount)} · ${totalLength(playlist.durationSeconds)} · ${playlist.path}`}
        actions={
          <>
            <Button size="sm" icon="plus" disabled={!isWritable} onClick={() => setAdding(true)}>
              Add tracks
            </Button>
            <Menu
              trigger={<Button variant="ghost" icon="more" aria-label="More actions" />}
              entries={[
                { value: MENU.rename, label: 'Rename', icon: 'edit', disabled: !isWritable },
                {
                  value: MENU.delete,
                  label: 'Delete playlist',
                  tone: 'danger',
                  disabled: !isWritable,
                },
              ]}
              onAction={(value) => (value === MENU.rename ? setRenaming(true) : void destroy())}
            />
          </>
        }
        tabs={
          <div className={styles.improve}>
            <ImproveMenu
              playlistId={playlist.id}
              linesKey={lines.map((line) => line.key).join('|')}
              onApplied={setView}
            />
          </div>
        }
      />
      {isWritable ? null : (
        <p className={styles.note}>
          This file is not UTF-8, so it is shown but never written; edit it in another program.
        </p>
      )}
      <div className={styles.rows}>
        <ColumnHeader columns="playlist" />
        {lines.length === 0 ? (
          <Notice
            title="This playlist is empty"
            action={{ label: 'Add tracks', onClick: () => setAdding(true) }}
          >
            Search the library for songs to put in it.
          </Notice>
        ) : null}
        {lines.map((line) => (
          // biome-ignore lint/a11y/noStaticElementInteractions: dragging is a pointer shortcut for reordering; the server's order endpoint is the real interface.
          <div
            key={`${line.position}|${line.key}`}
            className={styles.row}
            data-dragging={dragging === line.position || undefined}
            data-over={(over === line.position && dragging !== line.position) || undefined}
            draggable={isWritable}
            onDragStart={() => setDragging(line.position)}
            onDragEnd={() => {
              setDragging(null)
              setOver(null)
            }}
            onDragOver={(event: DragEvent) => {
              if (dragging === null) return
              event.preventDefault()
              setOver(line.position)
            }}
            onDrop={() => drop(line.position)}
          >
            {line.isHeld ? (
              <PlaylistTrackRow
                position={line.position + 1}
                title={line.title ?? ''}
                artist={line.artist ?? ''}
                album={line.album ?? ''}
                duration={trackLength(line.seconds)}
                cover={
                  line.coverId ? (
                    <Cover name={line.album ?? ''} src={coverUrl(line.coverId, 64)} size={32} />
                  ) : undefined
                }
                onListen={() => playFrom(heldIds.slice(heldIds.indexOf(line.songId ?? '')))}
                onRemove={() => remove(line)}
              />
            ) : (
              <MissingTrackRow
                position={line.position + 1}
                title={line.title ?? line.location}
                file={line.location}
                artist={line.artist ?? ''}
                duration={trackLength(line.seconds)}
                findHref={findHref(line)}
                onRemove={() => remove(line)}
              />
            )}
          </div>
        ))}
      </div>
      <AddTracksDialog
        open={adding}
        onClose={() => setAdding(false)}
        onAdd={async (songId) => setView(await playlists.addSongs(playlist.id, [songId]))}
      />
      {renaming ? (
        <NameDialog
          title="Rename playlist"
          confirmLabel="Rename"
          initialName={playlist.name}
          open
          onClose={() => setRenaming(false)}
          onSubmit={rename}
        />
      ) : null}
      <ConfirmDialog ask={ask} />
      <Toaster />
    </div>
  )
}
