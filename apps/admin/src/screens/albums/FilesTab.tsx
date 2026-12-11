import { Button, ColumnHeader, EditBar, Entry, FileRow } from '@fonoteca/ui-next'
import { useEffect, useState } from 'react'

import { type AlbumTagsEdit, albums, type TagPlan, type TagWriteResult } from '../../api/albums.ts'
import { dateText, joinValues, outcomeOf, planSummary, plural } from './albumText.ts'
import styles from './FilesTab.module.css'
import { LoadedView } from './LoadedView.tsx'
import { playFrom, usePlayingSong } from './player.ts'
import {
  type AlbumDraft,
  type AlbumFieldKey,
  buildEdit,
  changedAlbumFields,
  changedTitles,
  shownValues,
} from './tagEdit.ts'
import { useLoaded } from './useLoaded.ts'

const PLAN_PAUSE_MS = 300

/** The album's tags and each file's title, edited in place and written to the files from the bar below. */
export function FilesTab({ albumId }: { readonly albumId: string }) {
  const [view, reload] = useLoaded(() => albums.tags(albumId), albumId)
  const [system] = useLoaded(() => albums.system(), 'system')
  const writesAllowed = system.state === 'ready' ? system.data.fileWritesAllowed : undefined

  return (
    <LoadedView loaded={view} what="the tags" onRetry={reload}>
      {({ tags, files }) => (
        <Editor
          key={albumId}
          albumId={albumId}
          tags={tags}
          files={files}
          writesAllowed={writesAllowed}
          onWritten={reload}
        />
      )}
    </LoadedView>
  )
}

type EditorProps = {
  readonly albumId: string
  readonly tags: Parameters<typeof shownValues>[0]
  readonly files: readonly {
    readonly id: string
    readonly title: string
    readonly artist: string | null
    readonly fileName: string
  }[]
  readonly writesAllowed: boolean | undefined
  readonly onWritten: () => void
}

type Plan =
  | { readonly state: 'none' }
  | { readonly state: 'asking' }
  | { readonly state: 'planned'; readonly plan: TagPlan }

function Editor({ albumId, tags, files, writesAllowed, onWritten }: EditorProps) {
  const [draft, setDraft] = useState<AlbumDraft>({})
  const [titles, setTitles] = useState<Record<string, string>>({})
  const [editingId, setEditingId] = useState<string>()
  const [plan, setPlan] = useState<Plan>({ state: 'none' })
  const [outcome, setOutcome] = useState<string>()
  const [problem, setProblem] = useState<string>()
  const [writing, setWriting] = useState(false)
  const playing = usePlayingSong()

  const shown = shownValues(tags)
  const edit = buildEdit(tags, draft, files, titles)
  const changed = new Set(changedAlbumFields(tags, draft))
  const changes = changed.size + changedTitles(files, titles).length

  const editKey = JSON.stringify(edit ?? null)
  // biome-ignore lint/correctness/useExhaustiveDependencies: `editKey` is `edit`, compared by value.
  useEffect(() => {
    if (edit === undefined) {
      setPlan({ state: 'none' })
      return
    }
    let current = true
    setPlan({ state: 'asking' })
    const pause = setTimeout(() => {
      albums.planTags(albumId, edit).then(
        (planned) => current && setPlan({ state: 'planned', plan: planned }),
        (error: unknown) => {
          if (!current) return
          setPlan({ state: 'none' })
          setProblem(messageOf(error))
        },
      )
    }, PLAN_PAUSE_MS)
    return () => {
      current = false
      clearTimeout(pause)
    }
  }, [albumId, editKey])

  const field = (key: AlbumFieldKey) => ({
    value: draft[key] ?? shown[key],
    edited: changed.has(key),
    onChange: (event: { target: { value: string } }) => {
      setOutcome(undefined)
      setProblem(undefined)
      setDraft((current) => ({ ...current, [key]: event.target.value }))
    },
  })

  const discard = () => {
    setDraft({})
    setTitles({})
    setEditingId(undefined)
    setProblem(undefined)
  }

  async function write(body: AlbumTagsEdit) {
    setWriting(true)
    setProblem(undefined)
    try {
      const result = await albums.writeTags(albumId, body)
      setOutcome(describeResult(result))
      discard()
      onWritten()
    } catch (error) {
      setProblem(messageOf(error))
    } finally {
      setWriting(false)
    }
  }

  const planned = plan.state === 'planned' ? plan.plan : undefined
  const fileCount = planned?.files.length ?? 0
  const ids = files.map((file) => file.id)

  return (
    <>
      <div className={styles.grid}>
        <div className={styles.column}>
          <Entry label="Title" {...field('title')} />
          <Entry label="Album artist" {...field('albumArtist')} />
          <Entry label="Sort as" {...field('sortName')} />
          <Entry label="Type" readOnly value={joinValues(tags.types)} />
        </div>
        <div className={styles.column}>
          <Entry label="Released" {...field('released')} />
          <Entry label="Original date" readOnly value={dateText(tags.originalDate)} />
          <Entry label="Label" format="list" {...field('label')} />
        </div>
        <div className={styles.column}>
          <Entry label="Genres" format="list" {...field('genres')} />
          <Entry
            label="MusicBrainz"
            format="mono"
            readOnly
            value={tags.musicBrainzReleaseId ?? ''}
          />
          <Entry label="Folder" format="mono" readOnly value={tags.folder ?? ''} />
        </div>
      </div>
      <div className={styles.files}>
        <ColumnHeader columns="albumFiles" />
        {files.map((file, index) => (
          <FileRow
            key={file.id}
            number={index + 1}
            title={titles[file.id] ?? file.title}
            artist={file.artist ?? ''}
            fileName={file.fileName}
            listening={playing === file.id}
            editing={editingId === file.id}
            onEdit={() => setEditingId(file.id)}
            onTitleChange={(title) => setTitles((current) => ({ ...current, [file.id]: title }))}
            onPlay={() => playFrom(ids.slice(index))}
          />
        ))}
      </div>
      {problem ? (
        <p className={styles.problem} role="alert">
          {problem}
        </p>
      ) : null}
      {changes > 0 || outcome ? (
        <div className={styles.bar}>
          <EditBar
            {...(changes > 0
              ? {
                  summary: `${plural(changes, 'change')}${planned ? ` · ${planSummary(planned)}` : ''}`,
                }
              : {})}
            {...noteProps(changes > 0 ? dryRunNote(writesAllowed) : outcome)}
          >
            {changes > 0 ? (
              <>
                <Button variant="ghost" onClick={discard} disabled={writing}>
                  Discard
                </Button>
                <Button
                  variant="primary"
                  disabled={writing || edit === undefined || fileCount === 0}
                  onClick={() => edit && void write(edit)}
                >
                  {fileCount === 0 ? 'Nothing to write' : `Write ${plural(fileCount, 'file')}`}
                </Button>
              </>
            ) : null}
          </EditBar>
        </div>
      ) : null}
    </>
  )
}

const noteProps = (note: string | undefined) => (note === undefined ? {} : { note })

const dryRunNote = (writesAllowed: boolean | undefined) =>
  writesAllowed === false ? 'Dry run: writes are off' : undefined

function describeResult(result: TagWriteResult): string {
  const refused =
    result.refused.length > 0 ? ` ${plural(result.refused.length, 'file')} refused.` : ''
  const files = plural(result.plan.files.length, 'file')
  switch (outcomeOf(result.outcome)) {
    case 'Written':
      return `Written to ${files}.${refused}`
    case 'DryRun':
      return `Dry run recorded for ${files}: writes are off, so nothing on disk changed.${refused}`
    case 'NothingToDo':
      return 'Every file already says this.'
  }
}

const messageOf = (error: unknown) => (error instanceof Error ? error.message : String(error))
