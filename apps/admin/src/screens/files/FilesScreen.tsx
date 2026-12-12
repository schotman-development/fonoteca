import {
  Button,
  ConfirmDialog,
  Cover,
  createQuestions,
  EditBar,
  Entry,
  EntryRow,
  FactRow,
  FileInspector,
  Link,
  Menu,
  PageHead,
  PreviewPlayer,
  UploadRow,
} from '@fonoteca/ui-next'
import { useNavigate } from '@tanstack/react-router'
import { useRef, useState } from 'react'

import { albums, coverUrl } from '../../api/albums.ts'
import { type FileEntry, type FileRecord, type FolderPage, files } from '../../api/files.ts'
import { useAccount } from '../../session/SessionGate.tsx'
import { clockText, durationSeconds, plural } from '../albums/albumText.ts'
import { LoadedView } from '../albums/LoadedView.tsx'
import { Notice } from '../albums/Notice.tsx'
import { useLoaded } from '../albums/useLoaded.ts'
import styles from './FilesScreen.module.css'
import {
  folderHref,
  itemCount,
  kindName,
  modifiedText,
  parentHref,
  qualityLine,
  sizeText,
  trailOf,
} from './filesText.ts'
import {
  changedFields,
  FILE_FIELDS,
  type FileDraft,
  type FileFieldKey,
  shownValues,
} from './fileTagEdit.ts'
import { RenameDialog, type Renaming } from './RenameDialog.tsx'
import { usePreview } from './usePreview.ts'
import { useUploads } from './useUploads.ts'

const ask = createQuestions()
const FOLDER_ACTIONS = [
  { value: 'rename', label: 'Rename folder' },
  { value: 'trash', label: 'Move to trash', tone: 'danger' },
] as const
const COVER_PIXELS = 192

const messageOf = (error: unknown) => (error instanceof Error ? error.message : String(error))

/** Files: one folder of the library as it lies on disk, with what the catalogue says each entry is. */
export function FilesScreen({ folderId }: { readonly folderId: string | null }) {
  const [page, reload] = useLoaded(() => files.folder(folderId), folderId ?? 'roots')
  return (
    <div className={styles.frame}>
      <LoadedView loaded={page} what="the folder" onRetry={reload}>
        {(folder) => <Folder key={folderId ?? 'roots'} page={folder} onChanged={reload} />}
      </LoadedView>
      <ConfirmDialog ask={ask} />
    </div>
  )
}

function Folder({
  page,
  onChanged,
}: {
  readonly page: FolderPage
  readonly onChanged: () => void
}) {
  const navigate = useNavigate()
  const roles = useAccount().roles
  const isAdmin = roles.includes('admin')
  const mayUpload = isAdmin || roles.includes('upload')
  const mayEditTags = isAdmin || roles.includes('coverArt')
  const [system] = useLoaded(() => albums.system(), 'system')
  const writesAllowed = system.state === 'ready' ? system.data.fileWritesAllowed : undefined

  const preview = usePreview()
  const uploads = useUploads(page.id, page.name, onChanged)
  const picker = useRef<HTMLInputElement>(null)
  const [selectedName, setSelectedName] = useState<string>()
  const [renaming, setRenaming] = useState<Renaming>()
  const [draft, setDraft] = useState<FileDraft>()
  const [problem, setProblem] = useState<string>()
  const [outcome, setOutcome] = useState<string>()
  const [saving, setSaving] = useState(false)

  const selected = page.entries.find((entry) => entry.name === selectedName)
  const selectedSongId = selected?.kind === 'Audio' ? selected.id : null
  const [record] = useLoaded(
    () => (selectedSongId === null ? Promise.resolve(undefined) : files.file(selectedSongId)),
    selectedSongId ?? '',
  )

  const clearSelection = () => {
    preview.stop()
    setSelectedName(undefined)
    setDraft(undefined)
    setOutcome(undefined)
  }

  function open(entry: FileEntry) {
    setProblem(undefined)
    if (entry.kind === 'Folder' && entry.id !== null) {
      void navigate({ to: folderHref(entry.id) })
      return
    }
    setDraft(undefined)
    setOutcome(undefined)
    if (entry.name === selectedName) {
      if (entry.kind === 'Audio') preview.toggle()
      return
    }
    setSelectedName(entry.name)
    if (entry.kind === 'Audio' && entry.id !== null) preview.start(entry.id)
    else preview.stop()
  }

  async function rename(target: Renaming, newName: string) {
    if (page.id === null) return
    await files.rename(page.id, target.name, newName)
    if (target.name === null) {
      await navigate({ to: parentHref(page) })
      return
    }
    clearSelection()
    onChanged()
  }

  async function trash(name: string | null) {
    if (page.id === null) return
    const agreed = await ask({
      title: name === null ? `Move ${page.name} to the trash?` : `Move ${name} to the trash?`,
      description:
        'It is moved, not deleted: the trash folder keeps it, and the library stops listing it.',
      confirmLabel: 'Move to trash',
      tone: 'danger',
    })
    if (!agreed) return
    try {
      await files.trash(page.id, name)
      if (name === null) {
        await navigate({ to: parentHref(page) })
        return
      }
      clearSelection()
      onChanged()
    } catch (error) {
      setProblem(messageOf(error))
    }
  }

  async function saveTags(song: FileRecord, edits: ReturnType<typeof changedFields>) {
    setSaving(true)
    setProblem(undefined)
    try {
      const result = await files.writeTags(song.id, edits)
      const refusal = result.refused[0]
      if (refusal) setProblem(refusal.reason)
      else
        setOutcome(
          result.outcome === 'DryRun' || result.outcome === 1
            ? 'Dry run recorded: writes are off, so the file did not change.'
            : 'Tags written.',
        )
      setDraft(undefined)
      onChanged()
    } catch (error) {
      setProblem(messageOf(error))
    } finally {
      setSaving(false)
    }
  }

  const songRecord = record.state === 'ready' ? record.data : undefined
  const edits = songRecord && draft ? changedFields(songRecord, draft) : {}
  const changes = Object.keys(edits).length

  return (
    <>
      <div className={styles.main}>
        <PageHead
          trail={trailOf(page)}
          title={page.name}
          count={itemCount(page.entries.length)}
          controls={
            page.id === null ? undefined : (
              <>
                {mayUpload ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    icon="upload"
                    onClick={() => picker.current?.click()}
                  >
                    Upload
                  </Button>
                ) : null}
                {isAdmin ? (
                  <Menu
                    trigger={<Button variant="ghost" size="sm" icon="more" aria-label="More" />}
                    entries={FOLDER_ACTIONS}
                    onAction={(value) =>
                      value === 'rename'
                        ? setRenaming({ name: null, current: page.name })
                        : void trash(null)
                    }
                  />
                ) : null}
              </>
            )
          }
        />
        <input
          ref={picker}
          type="file"
          multiple
          className={styles.hidden}
          aria-label="Files to upload"
          onChange={(event) => {
            uploads.add([...(event.target.files ?? [])])
            event.target.value = ''
          }}
        />
        {page.isOnDisk ? null : (
          <p className={styles.offline} role="status">
            This folder is not on the disk, or its music folder is not mounted. Only what the index
            holds is listed.
          </p>
        )}
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
        {uploads.problem ? (
          <p className={styles.problem} role="alert">
            {uploads.problem}
          </p>
        ) : null}
        <div className={styles.uploads}>
          {uploads.queue.map((each) => (
            <UploadRow
              key={each.key}
              state={each.isSending ? 'sending' : 'waiting'}
              name={each.name}
              destination={`Into ${page.name}`}
              value={each.fraction}
              caption={`${Math.round(each.fraction * 100)}%`}
              note="Waiting for the uploads ahead"
              onCancel={() => uploads.cancel(each.key)}
            />
          ))}
        </div>
        <div className={styles.list}>
          {page.entries.length === 0 ? (
            <Notice
              title="This folder is empty"
              text={
                mayUpload && page.id !== null
                  ? 'Upload files into it, or leave it as it is.'
                  : 'Nothing is in it.'
              }
            />
          ) : (
            page.entries.map((entry) => (
              <EntryRow
                key={entry.name}
                name={entry.name}
                catalogue={entry.catalogue ?? undefined}
                modified={modifiedText(entry.modified)}
                size={sizeText(entry.size)}
                icon={entry.kind === 'Folder' ? 'folder' : 'file'}
                playable={entry.kind === 'Audio'}
                selected={entry.name === selectedName}
                onClick={() => open(entry)}
              />
            ))
          )}
        </div>
        {draft && songRecord ? (
          <div className={styles.bar}>
            <EditBar
              {...(changes > 0 ? { summary: plural(changes, 'change') } : {})}
              {...(writesAllowed === false ? { note: 'Dry run: writes are off' } : {})}
            >
              <Button variant="ghost" onClick={() => setDraft(undefined)} disabled={saving}>
                Discard
              </Button>
              <Button
                variant="primary"
                disabled={saving || changes === 0}
                onClick={() => void saveTags(songRecord, edits)}
              >
                Save
              </Button>
            </EditBar>
          </div>
        ) : null}
      </div>
      {selected ? (
        <div className={styles.side}>
          <FileInspector
            title={selected.name}
            onClose={clearSelection}
            {...(songRecord ? inspectorHead(songRecord) : {})}
            actions={
              <>
                {selectedSongId !== null && mayEditTags && !draft ? (
                  <Button
                    size="sm"
                    disabled={songRecord === undefined}
                    onClick={() => songRecord && setDraft(shownValues(songRecord))}
                  >
                    Edit tags
                  </Button>
                ) : null}
                {isAdmin ? (
                  <>
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => setRenaming({ name: selected.name, current: selected.name })}
                    >
                      Rename
                    </Button>
                    <Button
                      variant="danger-ghost"
                      size="sm"
                      onClick={() => void trash(selected.name)}
                    >
                      Move to trash
                    </Button>
                  </>
                ) : null}
              </>
            }
          >
            {selectedSongId === null ? (
              <Facts
                rows={[
                  ['Kind', kindName(selected.kind)],
                  ['Modified', modifiedText(selected.modified)],
                  ['Size', sizeText(selected.size)],
                ]}
              />
            ) : (
              <SongBody
                record={record}
                draft={draft}
                outcome={outcome}
                preview={preview}
                onDraft={(key, value) => draft && setDraft({ ...draft, [key]: value })}
              />
            )}
          </FileInspector>
        </div>
      ) : null}
      <RenameDialog renaming={renaming} onRename={rename} onClose={() => setRenaming(undefined)} />
    </>
  )
}

function inspectorHead(record: FileRecord) {
  return {
    cover: (
      <Cover
        name={record.album ?? record.title}
        size={96}
        src={record.hasCover && record.albumId ? coverUrl(record.albumId, COVER_PIXELS) : undefined}
      />
    ),
    link: record.albumId ? (
      <Link href={`/albums/${encodeURIComponent(record.albumId)}`}>Open album</Link>
    ) : undefined,
  }
}

function Facts({ rows }: { readonly rows: readonly (readonly [string, string])[] }) {
  return (
    <div className={styles.facts}>
      {rows
        .filter(([, value]) => value !== '')
        .map(([label, value]) => (
          <FactRow key={label} label={label}>
            {value}
          </FactRow>
        ))}
    </div>
  )
}

function SongBody({
  record,
  draft,
  outcome,
  preview,
  onDraft,
}: {
  readonly record: ReturnType<typeof useLoaded<FileRecord | undefined>>[0]
  readonly draft: FileDraft | undefined
  readonly outcome: string | undefined
  readonly preview: ReturnType<typeof usePreview>
  readonly onDraft: (key: FileFieldKey, value: string) => void
}) {
  if (record.state === 'loading')
    return <Notice title="Loading the file" text="Asking the server." />
  if (record.state === 'failed')
    return <Notice title="The file could not be loaded" text={record.message} />
  const song = record.data
  if (!song) return null

  const isLoaded = preview.songId === song.id
  const total =
    isLoaded && preview.totalSeconds > 0
      ? preview.totalSeconds
      : song.duration === null
        ? 0
        : durationSeconds(song.duration)
  const shown = shownValues(song)
  return (
    <>
      <PreviewPlayer
        playing={isLoaded && preview.isPlaying}
        value={isLoaded && total > 0 ? preview.seconds / total : 0}
        time={`${clockText(isLoaded ? Math.floor(preview.seconds) : 0)} / ${clockText(Math.round(total))}`}
        label={song.fileName}
        onToggle={() => (isLoaded ? preview.toggle() : preview.start(song.id))}
      />
      <p className={styles.quality}>{qualityLine(song)}</p>
      {draft ? (
        FILE_FIELDS.map((field) => (
          <Entry
            key={field.key}
            label={field.label}
            format={field.key === 'genres' ? 'list' : 'text'}
            value={draft[field.key]}
            edited={draft[field.key] !== shown[field.key]}
            onChange={(event) => onDraft(field.key, event.target.value)}
          />
        ))
      ) : (
        <Facts
          rows={FILE_FIELDS.map((field) => [field.label, shown[field.key].replaceAll('; ', ', ')])}
        />
      )}
      {outcome ? <p className={styles.note}>{outcome}</p> : null}
    </>
  )
}
