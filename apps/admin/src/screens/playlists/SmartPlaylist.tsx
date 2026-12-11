import {
  Button,
  ColumnHeader,
  ConfirmDialog,
  Cover,
  createQuestions,
  EditBar,
  Menu,
  PageHead,
  RecordHeader,
  SmartPlaylistTrackRow,
  Toaster,
  toast,
} from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { useCallback, useEffect, useRef, useState } from 'react'

import { coverUrl } from '../../api/albums.ts'
import { artists } from '../../api/artists.ts'
import {
  type PlaylistView,
  playlists,
  type SmartPreview,
  type SmartRules,
} from '../../api/playlists.ts'
import { system } from '../../api/system.ts'
import { FailedNotice, Loading, Notice } from '../artists/Notice.tsx'
import { useRemote } from '../artists/useRemote.ts'
import { playlistPath } from './links.ts'
import { NameDialog } from './NameDialog.tsx'
import { playlistCover } from './PlaylistsScreen.tsx'
import { totalLength, trackLength, tracksOf } from './playlistText.ts'
import { problemOf } from './problem.ts'
import { type ArtistNames, RuleList } from './RuleList.tsx'
import styles from './SmartPlaylist.module.css'
import {
  emptyRules,
  hasStructureBeyondTopLevel,
  isComplete,
  normalised,
  sameRules,
  withoutIncomplete,
} from './smartEdit.ts'

const ask = createQuestions()
const PREVIEW_PAUSE_MS = 300
const MOST_SONGS_SHOWN = 500
const ROW_COVER_SIZE = 64
const MENU = { rename: 'rename', delete: 'delete' } as const

type Preview =
  | { readonly state: 'loading' }
  | { readonly state: 'failed'; readonly message: string }
  | { readonly state: 'ready'; readonly found: SmartPreview }

export type SmartPlaylistProps = {
  /** The saved playlist; absent while a new one is being written, which has no file yet. */
  readonly saved?: PlaylistView
  /** The name a new playlist was given. */
  readonly newName?: string
}

/** A smart playlist: its rules, and the songs they choose as they are edited, before saving. */
export function SmartPlaylist({ saved, newName }: SmartPlaylistProps) {
  const navigate = useNavigate()
  const fields = useRemote(playlists.smartFields, 'smart-fields')
  const facts = useRemote(system.facts, 'system')
  const [initial] = useState<SmartRules>(() =>
    saved?.rules ? normalised(saved.rules) : emptyRules(Math.floor(Math.random() * 2 ** 31)),
  )
  const [rules, setRules] = useState(initial)
  const [stored, setStored] = useState(initial)
  const [preview, setPreview] = useState<Preview>({ state: 'loading' })
  const [saving, setSaving] = useState(false)
  const [renaming, setRenaming] = useState(false)
  const artistNames = useArtistNames(rules)

  useEffect(() => {
    let stale = false
    const pause = setTimeout(() => {
      playlists.preview(withoutIncomplete(rules)).then(
        (found) => {
          if (!stale) setPreview({ state: 'ready', found })
        },
        (error: unknown) => {
          if (!stale) setPreview({ state: 'failed', message: problemOf(error) })
        },
      )
    }, PREVIEW_PAUSE_MS)
    return () => {
      stale = true
      clearTimeout(pause)
    }
  }, [rules])

  const name = saved?.playlist.name ?? newName ?? ''
  const isNew = saved === undefined
  const unsaved = isNew || !sameRules(rules, stored)
  const complete = rules.where.conditions.every(isComplete)
  const writesOff = facts.remote.status === 'ready' && !facts.remote.data.fileWritesAllowed
  const count =
    preview.state === 'ready' ? preview.found.songCount : (saved?.playlist.songCount ?? 0)

  const save = async () => {
    setSaving(true)
    try {
      const answer = saved
        ? await playlists.saveRules(saved.playlist.id, rules)
        : await playlists.createSmart(name, rules)
      if (!answer.written) {
        toast.warning('Writes are off, so nothing was saved', {
          description: 'The songs shown are what the rules choose now.',
        })
        return
      }
      setStored(rules)
      toast.success(`Saved ${name}`)
      if (isNew && answer.playlist) {
        void navigate({ to: playlistPath(answer.playlist.playlist.id), replace: true })
      }
    } catch (error) {
      toast.error('The rules were not saved', { description: problemOf(error) })
    } finally {
      setSaving(false)
    }
  }

  const rename = async (next: string) => {
    if (!saved) return
    const renamed = await playlists.rename(saved.playlist.id, next)
    setRenaming(false)
    void navigate({ to: playlistPath(renamed.playlist.id), replace: true })
  }

  const destroy = async () => {
    if (!saved) return
    const agreed = await ask({
      title: `Delete ${name}?`,
      description: `The file ${saved.playlist.path} goes to the trash. The songs stay in the library.`,
      confirmLabel: 'Delete playlist',
      tone: 'danger',
    })
    if (!agreed) return
    try {
      await playlists.remove(saved.playlist.id)
      void navigate({ to: '/playlists' })
    } catch (error) {
      toast.error('The playlist was not deleted', { description: problemOf(error) })
    }
  }

  return (
    <div className={styles.frame}>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Playlists', href: '/playlists' },
          { label: name },
        ]}
      />
      <RecordHeader
        kind="playlist"
        {...(saved ? { cover: playlistCover(saved.playlist, ROW_COVER_SIZE) } : {})}
        title={name}
        facts={`A smart playlist. Fonoteca keeps it up to date: every track that matches ${rules.where.match === 'Any' ? 'any of' : 'all'} the rules is in it.`}
        actions={
          saved ? (
            <Menu
              trigger={<Button variant="ghost" icon="more" aria-label="More actions" />}
              entries={[
                { value: MENU.rename, label: 'Rename', icon: 'edit' },
                { value: MENU.delete, label: 'Delete playlist', tone: 'danger' },
              ]}
              onAction={(value) => (value === MENU.rename ? setRenaming(true) : void destroy())}
            />
          ) : undefined
        }
      />
      {fields.remote.status === 'loading' ? <Loading what="the rule fields" /> : null}
      {fields.remote.status === 'failed' ? (
        <FailedNotice remote={fields.remote} retry={fields.reload} />
      ) : null}
      {fields.remote.status === 'ready' ? (
        <>
          <RuleList
            rules={rules}
            fields={fields.remote.data}
            artistNames={artistNames}
            onChange={setRules}
          />
          {hasStructureBeyondTopLevel(rules.where) ? (
            <p className={styles.structure} style={{ paddingInline: 'var(--space-32)' }}>
              These rules use groups or "any", written elsewhere. They are kept as they are and run
              as written; only the rules above can be changed here.
            </p>
          ) : null}
        </>
      ) : null}
      <Songs preview={preview} />
      {unsaved ? (
        <div className={styles.bar}>
          <EditBar
            summary={`Writes ${tracksOf(count)} to`}
            note={
              writesOff
                ? 'Dry run: writes are off'
                : (saved?.playlist.path ?? `Playlists/${name}.m3u8`)
            }
          >
            {isNew ? (
              <Button variant="ghost" onClick={() => void navigate({ to: '/playlists' })}>
                Discard
              </Button>
            ) : (
              <Button variant="ghost" onClick={() => setRules(stored)}>
                Discard
              </Button>
            )}
            <Button variant="primary" disabled={saving || !complete} onClick={() => void save()}>
              Save
            </Button>
          </EditBar>
        </div>
      ) : null}
      {renaming ? (
        <NameDialog
          title="Rename playlist"
          confirmLabel="Rename"
          initialName={name}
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

function Songs({ preview }: { readonly preview: Preview }) {
  if (preview.state === 'loading') return <Loading what="the songs the rules choose" />
  if (preview.state === 'failed') {
    return <Notice title="The rules could not be run">{preview.message}</Notice>
  }
  const { found } = preview
  const shown = found.songs.slice(0, MOST_SONGS_SHOWN)
  return (
    <>
      <p className={styles.summary}>
        {tracksOf(found.songCount)}, {totalLength(found.durationSeconds)}
      </p>
      <div className={styles.songs}>
        <ColumnHeader columns="smartPlaylist" />
        {found.songs.length === 0 ? (
          <Notice title="No songs match these rules">Loosen a rule to let songs in.</Notice>
        ) : null}
        {shown.map((song) => (
          <SmartPlaylistTrackRow
            key={song.key}
            title={song.title ?? ''}
            artist={song.artist ?? ''}
            album={song.album ?? ''}
            duration={trackLength(song.seconds)}
            format={song.format ?? ''}
            cover={
              song.coverId ? (
                <Cover name={song.album ?? ''} src={coverUrl(song.coverId, 64)} size={32} />
              ) : undefined
            }
          />
        ))}
        {found.songs.length > shown.length ? (
          <p className={styles.more}>
            Showing the first {MOST_SONGS_SHOWN} of {tracksOf(found.songCount)}.
          </p>
        ) : null}
      </div>
    </>
  )
}

/** The names of the artists a rule lists by id, asked once each as the rules appear. */
function useArtistNames(rules: SmartRules): ArtistNames {
  const [names, setNames] = useState<ReadonlyMap<string, string>>(new Map())
  const asked = useRef(new Set<string>())

  const remember = useCallback(
    (id: string, name: string) => setNames((known) => new Map(known).set(id, name)),
    [],
  )

  const wanted = rules.where.conditions
    .filter((condition) => condition.field === 'artist')
    .flatMap((condition) => condition.values)
    .join('|')

  useEffect(() => {
    for (const id of wanted.split('|').filter(Boolean)) {
      if (asked.current.has(id)) continue
      asked.current.add(id)
      artists.find(id).then(
        (view) => remember(id, view.entry.artist.name),
        // The chip shows the id until the name is known.
        () => undefined,
      )
    }
  }, [wanted, remember])

  return { names, remember }
}
