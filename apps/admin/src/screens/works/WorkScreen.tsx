import {
  Button,
  Cover,
  FactRow,
  Menu,
  PageHead,
  RecordHeader,
  RecordingGroupHeading,
  RecordingRow,
} from '@fonoteca/ui-next'

import { coverUrl } from '../../api/artists.ts'
import { type WorkRecording, type WorkView, works } from '../../api/works.ts'
import { durationText } from '../albums/albumText.ts'
import { playFrom } from '../albums/player.ts'
import { InternalLinks } from '../artists/InternalLinks.tsx'
import { FailedNotice, Loading, Notice } from '../artists/Notice.tsx'
import { useRemote } from '../artists/useRemote.ts'
import styles from './WorkScreen.module.css'
import { creditLines } from './workCredits.ts'

const COVER_SIZE = 40
const PLAY_ALL = 'play-all'

/** One work: who wrote it and every recording of it the library holds. */
export function WorkScreen({ id }: { readonly id: string }) {
  const { remote, reload } = useRemote(() => works.find(id), id)
  const title = remote.status === 'ready' ? remote.data.entry.title : 'Work'

  return (
    <InternalLinks>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Works', href: '/works' },
          { label: title },
        ]}
      />
      {remote.status === 'loading' ? <Loading what="the work" /> : null}
      {remote.status === 'failed' ? <FailedNotice remote={remote} retry={reload} /> : null}
      {remote.status === 'ready' ? <Record view={remote.data} /> : null}
    </InternalLinks>
  )
}

function Record({ view }: { readonly view: WorkView }) {
  const { entry, credits, recordings } = view
  const songIds = recordings.map((recording) => recording.songId)

  return (
    <>
      <RecordHeader
        kind="album"
        title={entry.title}
        facts={entry.kind ?? 'Work'}
        actions={
          <Menu
            trigger={<Button variant="ghost" icon="more" aria-label="More" />}
            entries={[{ value: PLAY_ALL, label: 'Play recordings', icon: 'play' }]}
            onAction={() => playFrom(songIds)}
          />
        }
      />
      <div className={styles.body}>
        {credits.length > 0 ? (
          <div className={styles.credits}>
            {creditLines(credits).map((line) => (
              <FactRow key={line.role} label={line.role}>
                {line.names}
              </FactRow>
            ))}
          </div>
        ) : null}
        <RecordingGroupHeading title="In your library" count={recordings.length} />
        {recordings.length === 0 ? (
          <Notice title="No recordings">No song of the library is a recording of this work.</Notice>
        ) : null}
        {recordings.map((recording, index) => (
          <HeldRecording
            key={recording.songId}
            recording={recording}
            following={songIds.slice(index)}
          />
        ))}
      </div>
    </>
  )
}

function HeldRecording({
  recording,
  following,
}: {
  readonly recording: WorkRecording
  readonly following: readonly string[]
}) {
  const album = [recording.album, recording.edition].filter(Boolean).join(' · ')
  const cover =
    recording.albumId && recording.hasCover
      ? coverUrl(recording.albumId, COVER_SIZE * 2)
      : undefined
  return (
    <RecordingRow
      href={recording.albumId ? `/albums/${encodeURIComponent(recording.albumId)}` : '#'}
      performer={recording.performer ?? recording.title}
      album={album}
      year={recording.year === null ? '' : String(recording.year)}
      duration={durationText(recording.duration)}
      format={recording.format}
      cover={<Cover name={album || recording.title} src={cover} size={COVER_SIZE} />}
      onListen={() => playFrom(following)}
    />
  )
}
