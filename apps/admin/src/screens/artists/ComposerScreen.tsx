import {
  AlbumRow,
  Cover,
  PageHead,
  RecordHeader,
  SectionHeading,
  WorkRow,
} from '@fonoteca/ui-next'

import { composers } from '../../api/artists.ts'
import { recordingsText } from '../works/workSearch.ts'
import { workPath } from '../works/WorksScreen.tsx'
import styles from './ComposerScreen.module.css'
import { InternalLinks } from './InternalLinks.tsx'
import { counted, lifeSpan } from './listSearch.ts'
import { FailedNotice, Loading, Notice } from './Notice.tsx'
import { albumPath, portraitOf } from './routeLink.ts'
import { useRemote } from './useRemote.ts'

const PORTRAIT_SIZE = 72
const ALBUM_COVER_SIZE = 40

/** One composer: who they were and the albums of the library that hold their music. */
export function ComposerScreen({ id }: { readonly id: string }) {
  const { remote, reload } = useRemote(() => composers.find(id), id)
  const name = remote.status === 'ready' ? remote.data.entry.name : 'Composer'

  return (
    <InternalLinks>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Composers', href: '/composers' },
          { label: name },
        ]}
      />
      {remote.status === 'loading' ? <Loading what="the composer" /> : null}
      {remote.status === 'failed' ? <FailedNotice remote={remote} retry={reload} /> : null}
      {remote.status === 'ready' ? <Record view={remote.data} /> : null}
    </InternalLinks>
  )
}

function Record({ view }: { readonly view: Awaited<ReturnType<typeof composers.find>> }) {
  const { entry, works, albums } = view
  const portrait = portraitOf(entry.id, entry.hasCover, PORTRAIT_SIZE * 2)
  const facts = [
    lifeSpan(entry.born, entry.died),
    counted(entry.workCount, 'work'),
    counted(entry.albumCount, 'album'),
  ]
    .filter(Boolean)
    .join(' · ')

  return (
    <>
      <RecordHeader
        kind="artist"
        cover={<Cover name={entry.name} src={portrait} shape="round" size={PORTRAIT_SIZE} />}
        title={entry.name}
        facts={facts}
      />
      <div className={styles.body}>
        <SectionHeading note={counted(works.length, 'work')}>Works</SectionHeading>
        {works.length === 0 ? (
          <Notice title="No works">No song names a work by this composer.</Notice>
        ) : null}
        {works.map((work) => (
          <WorkRow
            key={work.id}
            href={workPath(work.id)}
            title={work.title}
            writers={work.writers.join(', ')}
            recordings={recordingsText(work.recordingCount)}
            covers={[]}
          />
        ))}
        <SectionHeading note={counted(albums.length, 'album')}>Albums</SectionHeading>
        {albums.length === 0 ? (
          <Notice title="No albums">No album of the library holds this composer's music.</Notice>
        ) : null}
        {albums.map((album) => {
          const src = portraitOf(album.id, album.hasCover, ALBUM_COVER_SIZE * 2)
          return (
            <AlbumRow
              key={album.id}
              href={albumPath(album.id)}
              title={album.name}
              artist={album.artist ?? ''}
              year={album.year === null ? '' : String(album.year)}
              tracks={counted(album.songCount, 'track')}
              format={album.format ?? ''}
              folder={album.isFolder}
              {...(src
                ? { cover: <Cover name={album.name} src={src} size={ALBUM_COVER_SIZE} /> }
                : {})}
            />
          )
        })}
      </div>
    </>
  )
}
