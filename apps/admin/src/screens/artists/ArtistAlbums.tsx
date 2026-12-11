import { Cover, ReleaseRow, SectionHead } from '@fonoteca/ui-next'
import { useState } from 'react'

import { type ArtistView, artists, type ReleaseKindGroup } from '../../api/artists.ts'
import styles from './ArtistAlbums.module.css'
import { FailedNotice, Loading, Notice } from './Notice.tsx'
import { albumPath, portraitOf } from './routeLink.ts'
import { useRemote } from './useRemote.ts'

const ROW_COVER_SIZE = 40

/** The artist's releases by type: from MusicBrainz where it answers, else the albums the library holds. */
export function ArtistAlbums({ view }: { readonly view: ArtistView }) {
  const { artist } = view.entry
  const { remote, reload } = useRemote(() => artists.releases(artist.id), artist.id)
  const [wanted, setWanted] = useState<ReadonlySet<string>>(new Set())
  const [refused, setRefused] = useState<string | null>(null)

  if (remote.status === 'loading')
    return (
      <div className={styles.body}>
        <Loading what="albums" />
      </div>
    )
  if (remote.status === 'failed')
    return (
      <div className={styles.body}>
        <FailedNotice remote={remote} retry={reload} />
      </div>
    )

  const coverOf = new Map(view.albums.map((album) => [album.id, album.hasCover]))
  const answer = remote.data
  const groups: readonly ReleaseKindGroup[] =
    answer.state === 'Known' ? answer.groups : heldOnly(view)

  async function want(groupId: string, title: string, year: number | null) {
    setRefused(null)
    try {
      await artists.want(artist.name, title, year, groupId)
      setWanted((held) => new Set(held).add(groupId))
    } catch (error) {
      setRefused(error instanceof Error ? error.message : 'Could not add that to Wanted')
    }
  }

  return (
    <div className={styles.body}>
      {answer.state !== 'Known' ? (
        <p className={styles.note}>
          {answer.state === 'Unavailable'
            ? 'MusicBrainz could not be asked, so only the albums held here are shown.'
            : 'MusicBrainz has no discography for this artist; the albums held here are shown.'}
        </p>
      ) : null}
      {refused ? (
        <p className={styles.note} role="alert">
          {refused}
        </p>
      ) : null}
      {groups.length === 0 ? (
        <Notice title="No albums">The library holds no album by this artist.</Notice>
      ) : null}
      {groups.map((group, index) => (
        <Section key={group.kind} group={group} initiallyOpen={index === 0}>
          {group.releases.map((release) => {
            const src =
              release.albumId && coverOf.get(release.albumId)
                ? portraitOf(release.albumId, true)
                : undefined
            return (
              <ReleaseRow
                key={release.releaseGroupId}
                title={release.title}
                year={release.year === null ? '' : String(release.year)}
                held={release.isHeld}
                wanted={release.isWanted || wanted.has(release.releaseGroupId)}
                {...(release.albumId ? { href: albumPath(release.albumId) } : {})}
                {...(src
                  ? { cover: <Cover name={release.title} src={src} size={ROW_COVER_SIZE} /> }
                  : {})}
                {...(release.isHeld
                  ? {}
                  : {
                      onWant: () => void want(release.releaseGroupId, release.title, release.year),
                    })}
              />
            )
          })}
        </Section>
      ))}
    </div>
  )
}

function Section({
  group,
  initiallyOpen,
  children,
}: {
  readonly group: ReleaseKindGroup
  readonly initiallyOpen: boolean
  readonly children: React.ReactNode
}) {
  const [open, setOpen] = useState(initiallyOpen)
  return (
    <section className={styles.section}>
      <SectionHead
        title={pluralKind(group.kind)}
        count={group.total}
        note={group.inLibrary > 0 ? `${group.inLibrary} in library` : undefined}
        expanded={open}
        onClick={() => setOpen(!open)}
      />
      {open ? <div className={styles.releases}>{children}</div> : null}
    </section>
  )
}

/** Without MusicBrainz's list every held album is one of the albums. */
function heldOnly(view: ArtistView): ReleaseKindGroup[] {
  if (view.albums.length === 0) return []
  return [
    {
      kind: 'Album',
      total: view.albums.length,
      inLibrary: view.albums.length,
      releases: view.albums.map((album) => ({
        releaseGroupId: album.id,
        title: album.name,
        firstReleaseDate: null,
        year: album.year,
        albumId: album.id,
        isHeld: true,
        isWanted: false,
      })),
    },
  ]
}

const PLURAL: Readonly<Record<string, string>> = {
  Album: 'Albums',
  EP: 'EPs',
  Single: 'Singles',
  Soundtrack: 'Soundtracks',
}

const pluralKind = (kind: string) => PLURAL[kind] ?? kind
