import { Cover, EditionRow } from '@fonoteca/ui-next'

import { albums, type Edition, type MusicBrainzState } from '../../api/albums.ts'
import styles from './AlbumPage.module.css'
import { plural } from './albumText.ts'
import { LoadedView } from './LoadedView.tsx'
import { Notice } from './Notice.tsx'
import { useLoaded } from './useLoaded.ts'

const STATE_TEXT: Record<Exclude<MusicBrainzState, 'Known'>, { title: string; text: string }> = {
  NoId: {
    title: 'No MusicBrainz id',
    text: 'The files of this album state no MusicBrainz id, so there is nothing to look up.',
  },
  NotFound: {
    title: 'MusicBrainz has no such release',
    text: 'It is asked again after a week.',
  },
  Unavailable: {
    title: 'MusicBrainz could not be reached',
    text: 'Nothing was kept; opening this tab asks again.',
  },
}

/** The editions of the album's release group, the one the library holds marked. */
export function EditionsTab({
  albumId,
  cover,
}: {
  readonly albumId: string
  readonly cover: string | undefined
}) {
  const [editions, reload] = useLoaded(() => albums.editions(albumId), albumId)
  return (
    <LoadedView loaded={editions} what="the editions" onRetry={reload}>
      {(answer) => {
        if (answer.state !== 'Known') {
          const { title, text } = STATE_TEXT[answer.state]
          return <Notice title={title} text={text} />
        }
        return (
          <>
            <div className={styles.rows}>
              {answer.editions.map((edition) => (
                <EditionRow
                  key={edition.releaseId ?? edition.date ?? 'held'}
                  year={edition.year === null ? '' : String(edition.year)}
                  label={edition.labels.join(', ') || 'No label'}
                  {...noteOf(edition)}
                  medium={edition.medium ?? ''}
                  tracks={tracksText(edition)}
                  held={edition.isHeld}
                  cover={cover ? <Cover name="" size={48} src={cover} /> : undefined}
                />
              ))}
            </div>
            {answer.otherEditionsKnown ? null : (
              <p className={styles.summary}>
                Only the edition you hold is shown: the other editions of this album are not looked
                up yet.
              </p>
            )}
          </>
        )
      }}
    </LoadedView>
  )
}

function noteOf(edition: Edition): { note?: string } {
  const note = [edition.country, edition.status, edition.barcode].filter(Boolean).join(' · ')
  return note === '' ? {} : { note }
}

function tracksText(edition: Edition): string {
  return plural(edition.trackCount ?? edition.heldCount, 'track')
}
