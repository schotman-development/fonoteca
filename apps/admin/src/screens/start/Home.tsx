import {
  Figure,
  GroupHeading,
  HealthRow,
  Link,
  PageHead,
  ProgressRow,
  ReleaseEventRow,
  SectionHeading,
  Stack,
} from '@fonoteca/ui-next'
import { useState } from 'react'
import { needsYou } from '../../api/needsYou.ts'
import { type FlowStatus, passes } from '../../api/passes.ts'
import {
  type CalendarRelease,
  DOWNLOAD_STATE,
  type DownloadJob,
  downloads,
  type HealthCount,
  type LibraryFigures,
  library,
  wanted,
} from '../../api/start.ts'
import { runningPass } from '../../shell/passFeed.ts'
import { usePolled } from '../../usePolled.ts'
import { byDay, dayLabel, gigabytes, needsYouSentence, plural, spoken } from './format.ts'
import styles from './Home.module.css'
import { Notice } from './Notice.tsx'
import { useLinkTo } from './useLinkTo.ts'
import { useLoad } from './useLoad.ts'

const WORK_POLL_MS = 5_000

export function Home() {
  const summary = useLoad(library.summary, 'summary')
  return (
    <>
      <PageHead trail={[{ label: 'Fonoteca' }]} title="Home" />
      <div className={styles.columns}>
        <div className={styles.library}>
          {summary.status === 'ready' ? (
            <Figures figures={summary.data} />
          ) : (
            <Notice {...(summary.status === 'failed' ? { onRetry: summary.retry } : {})}>
              {summary.status === 'failed'
                ? 'The library could not be counted.'
                : 'Counting the library…'}
            </Notice>
          )}
          <Releases />
        </div>
        <div className={styles.work}>
          <InProgress />
          <NeedsYouSummary />
          {summary.status === 'ready' ? <Health figures={summary.data} /> : null}
        </div>
      </div>
    </>
  )
}

function Figures({ figures }: { readonly figures: LibraryFigures }) {
  const link = useLinkTo()
  const count = (value: number) => value.toLocaleString('en')
  return (
    <Stack direction="column" gap={24}>
      <Stack gap={32} wrap>
        <Figure value={count(figures.albumArtists)} unit="album artists" />
        <Figure value={count(figures.albums)} unit="albums" />
        <Figure value={count(figures.songs)} unit="tracks" />
        <Figure value={count(figures.works)} unit="works" />
        <Figure value={count(figures.composers)} unit="composers" />
        <Figure value={gigabytes(figures.bytes)} unit="on disk" />
      </Stack>
      <Stack direction="column" gap={8}>
        <SectionHeading>Quality</SectionHeading>
        <Stack gap={32} wrap>
          <Figure value={count(figures.quality.hiRes)} unit="hi-res" />
          <Figure value={count(figures.quality.cdQuality)} unit="CD quality" />
          <Figure
            value={count(figures.quality.lossy)}
            unit="lossy"
            {...link('/albums?status=Upgrade')}
          />
        </Stack>
      </Stack>
    </Stack>
  )
}

function Releases() {
  const calendar = useLoad(library.releases, 'releases')
  const link = useLinkTo()
  const [wantedHere, setWantedHere] = useState<ReadonlySet<string>>(new Set())
  const today = new Date()

  if (calendar.status !== 'ready') {
    return (
      <Notice {...(calendar.status === 'failed' ? { onRetry: calendar.retry } : {})}>
        {calendar.status === 'failed'
          ? 'The release calendar could not be read.'
          : 'Reading the release calendar…'}
      </Notice>
    )
  }

  const want = async (release: CalendarRelease) => {
    await wanted.want(release)
    setWantedHere((current) => new Set(current).add(release.releaseGroupId))
  }
  const row = (release: CalendarRelease) => {
    const canWant = !release.isHeld && !release.isWanted && !wantedHere.has(release.releaseGroupId)
    return (
      <ReleaseEventRow
        key={release.releaseGroupId}
        title={release.title}
        detail={`${release.artistName} · ${release.kind}`}
        held={release.isHeld}
        following={release.isFollowing}
        {...link(release.albumId ? `/albums/${release.albumId}` : '/wanted')}
        {...(canWant ? { onWant: () => void want(release) } : {})}
      />
    )
  }
  const upcoming = calendar.data.releases
    .filter((release) => release.isUpcoming)
    .toSorted((a, b) => a.date.localeCompare(b.date))
  const lately = calendar.data.releases
    .filter((release) => !release.isUpcoming)
    .toSorted((a, b) => b.date.localeCompare(a.date))

  return (
    <Stack direction="column" gap={4}>
      <SectionHeading note="Albums and EPs">Releases</SectionHeading>
      {upcoming.length + lately.length === 0 ? (
        <Notice>
          {calendar.data.artistsNotYetAsked > 0
            ? `No releases yet: ${plural(calendar.data.artistsNotYetAsked, 'artist')} not asked yet.`
            : 'No releases by the artists you follow or hold.'}
        </Notice>
      ) : null}
      {byDay(upcoming).map((group) => (
        <div key={group.day}>
          <GroupHeading kind="calendar-day">{dayLabel(group.day, today)}</GroupHeading>
          {group.items.map(row)}
        </div>
      ))}
      {lately.length > 0 ? <GroupHeading kind="group">Released lately</GroupHeading> : null}
      {byDay(lately).map((group) => (
        <div key={group.day}>
          <GroupHeading kind="calendar-day">{dayLabel(group.day, today)}</GroupHeading>
          {group.items.map(row)}
        </div>
      ))}
    </Stack>
  )
}

function InProgress() {
  const feed = usePolled(passes.feed, WORK_POLL_MS)
  // An administrator's list; anyone else gets none and sees the passes alone.
  const jobs = usePolled(() => downloads.list().catch(() => []), WORK_POLL_MS)
  const pass = runningPass(feed)
  const download = leadingDownload(jobs ?? [])

  return (
    <Stack direction="column" gap={8}>
      <SectionHeading>In progress</SectionHeading>
      {download ? (
        <ProgressRow
          icon="download"
          label={`${download.title}${download.format ? ` in ${download.format}` : ''}`}
          value={download.progress}
          caption={downloadCaption(jobs ?? [])}
        />
      ) : null}
      {pass ? (
        <ProgressRow
          icon="waveform"
          label={pass.label}
          value={pass.value}
          caption={passCaption(feed)}
        />
      ) : null}
      {!download && !pass ? <Notice>Nothing is running.</Notice> : null}
    </Stack>
  )
}

function leadingDownload(jobs: readonly DownloadJob[]): DownloadJob | undefined {
  return jobs.find(
    (job) => job.state === DOWNLOAD_STATE.fetching || job.state === DOWNLOAD_STATE.filing,
  )
}

function downloadCaption(jobs: readonly DownloadJob[]): string {
  const queued = jobs.filter((job) => job.state === DOWNLOAD_STATE.queued).length
  const failed = jobs.filter((job) => job.state === DOWNLOAD_STATE.failed).length
  return `${queued} queued · ${failed} failed`
}

function passCaption(feed: FlowStatus | undefined): string | undefined {
  const running = feed?.running
  if (!running) return undefined
  const left = running.progress?.estimatedRemaining
  return `Step ${running.step} of ${running.steps}${left ? ` · about ${spoken(left)} left` : ''}`
}

function NeedsYouSummary() {
  const counts = useLoad(needsYou.counts, 'needs-you')
  const link = useLinkTo()
  if (counts.status !== 'ready') return null
  const byKind = Object.fromEntries(counts.data.kinds.map(({ kind, count }) => [kind, count]))
  return (
    <Stack direction="column" gap={8} align="start">
      <SectionHeading>Needs you</SectionHeading>
      <p className={styles.sentence}>{needsYouSentence(byKind)}</p>
      <Link {...link('/needs-you')}>Open Needs you</Link>
    </Stack>
  )
}

function Health({ figures }: { readonly figures: LibraryFigures }) {
  const link = useLinkTo()
  const share = (count: HealthCount) => (count.total === 0 ? 0 : count.passing / count.total)
  const label = (count: HealthCount) =>
    `${count.passing.toLocaleString('en')} of ${count.total.toLocaleString('en')}`
  const without = (count: HealthCount) => count.total - count.passing
  const { musicBrainz, tagsComplete, cover } = figures.health
  return (
    <Stack direction="column" gap={8}>
      <SectionHeading>Library health</SectionHeading>
      <HealthRow
        label="MusicBrainz match"
        count={label(musicBrainz)}
        value={share(musicBrainz)}
        meaning="A MusicBrainz album id in the tags"
        action={
          without(musicBrainz) > 0 ? (
            <Link {...link('/albums?health=NoMusicBrainz')}>{without(musicBrainz)} without</Link>
          ) : null
        }
      />
      <HealthRow
        label="Tags complete"
        count={label(tagsComplete)}
        value={share(tagsComplete)}
        meaning="Genre and label both set"
        action={
          without(tagsComplete) > 0 ? (
            <Link {...link('/albums?health=Incomplete')}>{without(tagsComplete)} incomplete</Link>
          ) : null
        }
      />
      <HealthRow
        label="Cover"
        count={label(cover)}
        value={share(cover)}
        meaning="A cover.jpg in the album folder"
        action={
          without(cover) > 0 ? (
            <Link {...link('/albums?health=NoCover')}>{without(cover)} without</Link>
          ) : null
        }
      />
    </Stack>
  )
}
