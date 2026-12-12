import { Button, Cover, DownloadRow, GroupHeading, PageHead, UploadRow } from '@fonoteca/ui-next'
import { useState, useSyncExternalStore } from 'react'

import { type DownloadJob, downloads } from '../../api/find.ts'
import { ApiError } from '../../api/http.ts'
import { type UploadBatch, uploadBatches } from '../files/uploadBatches.ts'
import { uploadQueue } from '../files/uploadQueue.ts'
import styles from './find.module.css'
import { downloadState, finishedNote, formatBytes, formatEta, landingFolder } from './findText.ts'
import { useRead } from './useRead.ts'

const POLL_MS = 2_000
const RECENT_DAYS = 7

function replacement(job: DownloadJob, future: boolean): string {
  if (!job.replacesFormat) return 'New to your library'
  return `${future ? 'Will replace' : 'Replaces'} your ${job.replacesFormat} copy`
}

function sleeve(job: DownloadJob) {
  return job.coverUrl ? <Cover name={job.title} size={40} src={job.coverUrl} /> : undefined
}

function byline(job: DownloadJob): string {
  return [job.artist, job.format].filter(Boolean).join(' · ')
}

function summary(jobs: readonly DownloadJob[], providerNames: ReadonlyMap<string, string>): string {
  const fetching = jobs.filter((job) => ['Fetching', 'Filing'].includes(downloadState(job))).length
  const queued = jobs.filter((job) => downloadState(job) === 'Queued').length
  const names = [...new Set(jobs.map((job) => providerNames.get(job.providerId) ?? job.providerId))]
  const parts = [
    fetching ? `${fetching} downloading` : '',
    queued ? `${queued} queued` : '',
  ].filter(Boolean)
  return parts.length ? `${parts.join(', ')} from ${names.join(', ')}` : ''
}

export function DownloadsScreen() {
  const jobs = useRead(downloads.list, 'downloads', POLL_MS)
  const providers = useRead(downloads.providers, 'providers')
  const [refused, setRefused] = useState<string | null>(null)
  const uploads = uploadBatches(useSyncExternalStore(uploadQueue.subscribe, uploadQueue.snapshot))

  const act = (run: () => Promise<unknown>) => async () => {
    setRefused(null)
    try {
      await run()
    } catch (error) {
      setRefused(error instanceof ApiError ? error.message : 'The server did not answer')
    }
    if (jobs.status === 'ready') jobs.reload()
  }

  const names = new Map(
    providers.status === 'ready'
      ? providers.data.map((provider) => [provider.id, provider.name])
      : [],
  )
  const all = jobs.status === 'ready' ? jobs.data : []
  const inState = (...states: string[]) => all.filter((job) => states.includes(downloadState(job)))
  const failed = inState('Failed')
  const fetching = inState('Fetching', 'Filing')
  const asking = inState('AwaitingAnswer')
  const paused = inState('Paused')
  const queued = inState('Queued')
  const now = new Date()
  const recent = inState('Done').filter(
    (job) => now.getTime() - new Date(job.updated).getTime() < RECENT_DAYS * 86_400_000,
  )
  const canPause = fetching.length + queued.length > 0

  return (
    <div className={styles.page}>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Downloads' }]}
        title="Downloads"
        controls={
          <>
            <span className={styles.summary}>{summary(all, names)}</span>
            {paused.length > 0 && !canPause ? (
              <Button
                variant="ghost"
                size="sm"
                icon="play"
                onClick={() => void act(downloads.resumeAll)()}
              >
                Resume all
              </Button>
            ) : (
              <Button
                variant="ghost"
                size="sm"
                icon="pause"
                disabled={!canPause}
                onClick={() => void act(downloads.pauseAll)()}
              >
                Pause all
              </Button>
            )}
          </>
        }
      />
      {refused ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          {refused}
        </p>
      ) : null}
      {jobs.status === 'loading' ? (
        <p className={styles.note} role="status">
          Loading downloads
        </p>
      ) : jobs.status === 'failed' ? (
        <p className={`${styles.note} ${styles.error}`} role="alert">
          Downloads could not be read: {jobs.message}{' '}
          <Button size="sm" onClick={jobs.reload}>
            Try again
          </Button>
        </p>
      ) : all.length === 0 && uploads.length === 0 ? (
        <p className={styles.note}>No downloads. Start one from Wanted.</p>
      ) : null}

      <Group title="Failed" jobs={failed}>
        {(job) => (
          <DownloadRow
            key={job.id}
            state="failed"
            title={job.title}
            byline={byline(job)}
            landing={replacement(job, true)}
            folder={landingFolder(job)}
            reason={job.message ?? 'The download failed'}
            cover={sleeve(job)}
            onRetry={() => void act(() => downloads.retry(job.id))()}
          />
        )}
      </Group>
      <Group title="Downloading" jobs={fetching}>
        {(job) => (
          <DownloadRow
            key={job.id}
            state="downloading"
            title={job.title}
            byline={byline(job)}
            landing={replacement(job, false)}
            folder={landingFolder(job)}
            value={job.progress}
            caption={[
              job.bytesTotal
                ? `${formatBytes(job.bytesDone)} of ${job.bytesTotalIsEstimate ? 'about ' : ''}${formatBytes(job.bytesTotal)}`
                : '',
              job.secondsLeft !== null ? formatEta(job.secondsLeft) : '',
            ]
              .filter(Boolean)
              .join(' · ')}
            cover={sleeve(job)}
            onPause={() => void act(() => downloads.pause(job.id))()}
            onCancel={() => void act(() => downloads.cancel(job.id))()}
          />
        )}
      </Group>
      <Group title="Waiting for your answer" jobs={asking}>
        {(job) => (
          <div key={job.id}>
            <DownloadRow
              state="queued"
              title={job.title}
              byline={byline(job)}
              landing="Already in your library"
              folder={job.held.join(', ')}
              note="Fetched, not filed"
              cover={sleeve(job)}
              onCancel={() => void act(() => downloads.cancel(job.id))()}
            />
            <div className={styles.filters}>
              <Button size="sm" onClick={() => void act(() => downloads.answer(job.id, true))()}>
                File it as another copy
              </Button>
              <Button
                size="sm"
                variant="ghost"
                onClick={() => void act(() => downloads.answer(job.id, false))()}
              >
                Discard it
              </Button>
            </div>
          </div>
        )}
      </Group>
      <Group title="Queued" jobs={[...queued, ...paused]}>
        {(job) => {
          const isPaused = downloadState(job) === 'Paused'
          return (
            <div key={job.id}>
              <DownloadRow
                state="queued"
                title={job.title}
                byline={byline(job)}
                landing={replacement(job, true)}
                folder={landingFolder(job)}
                note={
                  isPaused
                    ? 'Paused'
                    : job.bytesTotal
                      ? `About ${formatBytes(job.bytesTotal)}`
                      : 'Waiting'
                }
                cover={sleeve(job)}
                onPause={() => void act(() => downloads.pause(job.id))()}
                onCancel={() => void act(() => downloads.cancel(job.id))()}
              />
              {isPaused ? (
                <Button
                  size="sm"
                  variant="ghost"
                  icon="play"
                  onClick={() => void act(() => downloads.resume(job.id))()}
                >
                  Resume {job.title}
                </Button>
              ) : null}
            </div>
          )
        }}
      </Group>
      <Group title="Finished recently" jobs={recent}>
        {(job) => (
          <DownloadRow
            key={job.id}
            state="finished"
            title={job.title}
            byline={byline(job)}
            landing={`Filed in ${job.filedTo ?? landingFolder(job)}`}
            note={finishedNote(job.updated, now)}
            cover={sleeve(job)}
            {...(job.filedAlbumId ? { openHref: `/albums/${job.filedAlbumId}` } : {})}
          />
        )}
      </Group>
      <UploadGroup batches={uploads} />
    </div>
  )
}

function uploadCaption(batch: UploadBatch): string {
  return `${formatBytes(batch.bytesSent)} of ${formatBytes(batch.bytesTotal)}`
}

/** What is being sent into Files from this browser, a row per pick. */
function UploadGroup({ batches }: { readonly batches: readonly UploadBatch[] }) {
  if (batches.length === 0) return null
  return (
    <section aria-label="Uploading to Files">
      <GroupHeading>Uploading to Files</GroupHeading>
      {batches.map((batch) => (
        <UploadRow
          key={batch.batch}
          state={batch.isSending ? 'sending' : 'waiting'}
          name={batch.name}
          destination={`Into ${batch.destination} · ${batch.filesSent} of ${batch.filesTotal} files`}
          value={batch.bytesTotal === 0 ? 0 : batch.bytesSent / batch.bytesTotal}
          caption={uploadCaption(batch)}
          note={`Waiting · ${formatBytes(batch.bytesTotal)}`}
          onCancel={() => {
            for (const key of batch.keys) uploadQueue.cancel(key)
          }}
        />
      ))}
    </section>
  )
}

type GroupProps = {
  readonly title: string
  readonly jobs: readonly DownloadJob[]
  readonly children: (job: DownloadJob) => React.ReactNode
}

function Group({ title, jobs, children }: GroupProps) {
  if (jobs.length === 0) return null
  return (
    <section aria-label={title}>
      <GroupHeading>{title}</GroupHeading>
      {jobs.map(children)}
    </section>
  )
}
