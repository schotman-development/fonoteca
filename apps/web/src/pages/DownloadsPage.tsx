import type { components } from '@fonoteca/api-client'
import { Badge, Button, Stack, Text } from '@fonoteca/ui'
import { useEffect, useState } from 'react'

import { useCan } from '../AccountGate.tsx'
import { api } from '../api.ts'
import { useApiQuery } from '../useApiQuery.ts'
import styles from './AcquirePage.module.css'
import { isActive, jobLine, jobState } from './acquire.ts'
import { JobResult } from './OfferedAlbumDialog.tsx'

type DownloadJob = components['schemas']['DownloadJobResponse']

/** How often the list asks while something is still going. Idle, it never asks again. */
const POLL_MS = 3_000

/**
 * Every download the server has carried out or is carrying out.
 *
 * Read from the rows, so a download started in another tab, over MCP or before
 * a restart is here too, and closing the dialog that started one loses nothing.
 */
export function DownloadsPage() {
  const admin = useCan('Admin')
  const [round, setRound] = useState(0)
  const jobs = useApiQuery(() => api.get('/api/acquire/downloads'), [round])
  const anyActive = jobs.status === 'ready' && jobs.data.some(isActive)

  useEffect(() => {
    if (!anyActive) return
    const timer = setTimeout(() => setRound((previous) => previous + 1), POLL_MS)
    return () => clearTimeout(timer)
  }, [anyActive, round])

  const cancel = async (job: DownloadJob) => {
    await api.delete('/api/acquire/downloads/{id}', { params: { path: { id: job.id } } })
    setRound((previous) => previous + 1)
  }

  return (
    <Stack direction="column" gap={16}>
      <h1 className={styles.title}>
        <Text size="xl" weight="semibold" block>
          Downloads
        </Text>
      </h1>

      {jobs.status === 'error' ? (
        <Stack direction="column" gap={4} align="start">
          <Badge tone="danger">Could not read the downloads</Badge>
          <Text size="sm" tone="tertiary">
            {jobs.message}
          </Text>
        </Stack>
      ) : null}

      {jobs.status === 'ready' && jobs.data.length === 0 ? (
        <Text tone="secondary">Nothing has been downloaded yet.</Text>
      ) : null}

      {jobs.status === 'ready'
        ? jobs.data.map((job) => {
            const state = jobState(job)
            const line = jobLine(job)

            return (
              <details key={job.id} open={state.active}>
                <summary>
                  <Stack gap={8} align="center" wrap>
                    <Badge tone={state.tone} size="sm">
                      {state.label}
                    </Badge>
                    <Text size="sm">
                      {job.title}
                      {job.artist != null ? ` \u2014 ${job.artist}` : ''}
                    </Text>
                    <Text size="xs" tone="tertiary" family="mono">
                      {job.provider}
                    </Text>
                    <Text size="xs" tone="tertiary">
                      {new Date(job.updatedUtc).toLocaleString()}
                    </Text>
                    {line !== null ? (
                      <Text size="xs" tone="tertiary">
                        {line}
                      </Text>
                    ) : null}
                    {admin && state.active ? (
                      <Button size="sm" variant="ghost" onClick={() => void cancel(job)}>
                        Cancel
                      </Button>
                    ) : null}
                  </Stack>
                </summary>
                <JobResult job={job} />
              </details>
            )
          })
        : null}
    </Stack>
  )
}
