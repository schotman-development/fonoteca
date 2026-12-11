import { Button, Cover, Menu, PageHead, RecordHeader, Tab, TabList } from '@fonoteca/ui-next'
import { useState } from 'react'

import { type ArtistView, artists } from '../../api/artists.ts'
import { ArtistAlbums } from './ArtistAlbums.tsx'
import { ArtistBiography } from './ArtistBiography.tsx'
import styles from './ArtistScreen.module.css'
import { artistSubtitle } from './artistFacts.ts'
import { InternalLinks } from './InternalLinks.tsx'
import { FailedNotice, Loading } from './Notice.tsx'
import { portraitOf } from './routeLink.ts'
import { useRemote } from './useRemote.ts'

export type ArtistTab = 'albums' | 'biography'

const PORTRAIT_SIZE = 72
const MUSICBRAINZ_ARTIST = 'https://musicbrainz.org/artist/'

export function ArtistScreen({
  id,
  tab,
  onTab,
}: {
  readonly id: string
  readonly tab: ArtistTab
  readonly onTab: (tab: ArtistTab) => void
}) {
  const { remote, reload } = useRemote(() => artists.find(id), id)

  if (remote.status === 'loading')
    return (
      <Page name="Artist">
        <Loading what="the artist" />
      </Page>
    )
  if (remote.status === 'failed')
    return (
      <Page name="Artist">
        <FailedNotice remote={remote} retry={reload} />
      </Page>
    )
  return <Record view={remote.data} tab={tab} onTab={onTab} />
}

function Page({ name, children }: { readonly name: string; readonly children: React.ReactNode }) {
  return (
    <InternalLinks>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Artists', href: '/artists' },
          { label: name },
        ]}
      />
      {children}
    </InternalLinks>
  )
}

function Record({
  view,
  tab,
  onTab,
}: {
  readonly view: ArtistView
  readonly tab: ArtistTab
  readonly onTab: (tab: ArtistTab) => void
}) {
  const { artist, genres, isFollowed } = view.entry
  const [following, setFollowing] = useState(isFollowed)
  const [followFailed, setFollowFailed] = useState(false)
  const portrait = portraitOf(artist.id, artist.hasCover, PORTRAIT_SIZE * 2)

  async function toggleFollow() {
    const next = !following
    setFollowing(next)
    setFollowFailed(false)
    try {
      await (next ? artists.follow(artist.name) : artists.unfollow(artist.name))
    } catch {
      setFollowing(!next)
      setFollowFailed(true)
    }
  }

  const musicBrainzId = view.facts.musicBrainzId
  return (
    <InternalLinks>
      <PageHead
        kind="record"
        trail={[
          { label: 'Fonoteca', href: '/' },
          { label: 'Artists', href: '/artists' },
          { label: artist.name },
        ]}
      />
      <RecordHeader
        kind="artist"
        cover={<Cover name={artist.name} src={portrait} shape="round" size={PORTRAIT_SIZE} />}
        title={artist.name}
        facts={artistSubtitle(view.facts.facts, genres)}
        actions={
          <>
            {followFailed ? (
              <span className={styles.failed} role="alert">
                Could not change follow
              </span>
            ) : null}
            <Button
              variant="secondary"
              {...(following ? { icon: 'check' as const } : {})}
              aria-pressed={following}
              onClick={() => void toggleFollow()}
            >
              {following ? 'Following' : 'Follow'}
            </Button>
            <Menu
              trigger={<Button variant="ghost" icon="more" aria-label="More about this artist" />}
              entries={[
                {
                  value: 'musicbrainz',
                  label: 'Open on MusicBrainz',
                  icon: 'external',
                  disabled: !musicBrainzId,
                },
              ]}
              onAction={() => {
                if (musicBrainzId)
                  window.open(`${MUSICBRAINZ_ARTIST}${musicBrainzId}`, '_blank', 'noopener')
              }}
            />
          </>
        }
        tabs={
          <TabList label="Artist sections">
            <Tab selected={tab === 'albums'} onClick={() => onTab('albums')}>
              Albums
            </Tab>
            <Tab selected={tab === 'biography'} onClick={() => onTab('biography')}>
              Biography
            </Tab>
          </TabList>
        }
      />
      {tab === 'albums' ? <ArtistAlbums view={view} /> : <ArtistBiography id={artist.id} />}
    </InternalLinks>
  )
}
