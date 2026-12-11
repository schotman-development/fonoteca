import { AlbumEventRow, ConfirmDialog, createQuestions } from '@fonoteca/ui-next'
import { useState } from 'react'

import { albums, type HistoryEntry } from '../../api/albums.ts'
import { useAccount } from '../../session/SessionGate.tsx'
import styles from './AlbumPage.module.css'
import { dayText, eventTitle, plural, timeText, undoableFrom } from './albumText.ts'
import { LoadedView } from './LoadedView.tsx'
import { Notice } from './Notice.tsx'
import { useLoaded } from './useLoaded.ts'

const ask = createQuestions()

/** Everything that happened to the album's files, newest first, and stepping back. */
export function HistoryTab({ albumId }: { readonly albumId: string }) {
  const [history, reload] = useLoaded(() => albums.history(albumId), albumId)
  const mayUndo = useAccount().roles.includes('admin')
  const [problem, setProblem] = useState<string>()
  const now = new Date()

  async function undoTo(entry: HistoryEntry, all: readonly HistoryEntry[]) {
    const reverted = undoableFrom(all, entry)
    const agreed = await ask({
      title: 'Undo to here?',
      description: `This steps back ${plural(reverted.length, 'change')}: this one and every later one. Files already written are put back as they were.`,
      confirmLabel: `Undo ${plural(reverted.length, 'change')}`,
      tone: 'danger',
    })
    if (!agreed) return
    try {
      const result = await albums.undo(albumId, entry.id)
      setProblem(result.stopped?.reason)
    } catch (error) {
      setProblem(error instanceof Error ? error.message : String(error))
    }
    reload()
  }

  return (
    <>
      <LoadedView loaded={history} what="the history" onRetry={reload}>
        {(entries) =>
          entries.length === 0 ? (
            <Notice
              title="Nothing has happened yet"
              text="Tag edits, renames and writes to this album's files are listed here."
            />
          ) : (
            <div className={styles.rows}>
              {problem ? (
                <p className={styles.summary} role="alert">
                  {problem}
                </p>
              ) : null}
              {entries.map((entry) => (
                <AlbumEventRow
                  key={entry.id}
                  day={dayText(entry.atUtc, now)}
                  time={timeText(entry.atUtc)}
                  event={eventTitle(entry)}
                  detail={entry.sentence}
                  dryRun={entry.isDryRun}
                  {...(mayUndo && !entry.isDryRun && !entry.isUndone
                    ? { onUndo: () => void undoTo(entry, entries) }
                    : {})}
                />
              ))}
            </div>
          )
        }
      </LoadedView>
      <ConfirmDialog ask={ask} />
    </>
  )
}
