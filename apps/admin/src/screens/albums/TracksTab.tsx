import { TrackRow } from '@fonoteca/ui-next'

import type { AlbumView } from '../../api/albums.ts'
import styles from './AlbumPage.module.css'
import { clockText, durationSeconds, plural } from './albumText.ts'
import { Notice } from './Notice.tsx'
import { playFrom } from './player.ts'

/** The songs the library holds of the album, in the order the files number them. */
export function TracksTab({ view }: { readonly view: AlbumView }) {
  const { tracks } = view
  if (tracks.length === 0) {
    return <Notice title="No tracks" text="The library holds no songs of this album." />
  }
  const ids = tracks.map((track) => track.id)
  return (
    <>
      <p className={styles.summary}>
        {plural(tracks.length, 'track')} · {clockText(durationSeconds(view.duration))}
      </p>
      <div className={styles.rows}>
        {tracks.map((track, index) => (
          <TrackRow
            key={track.id}
            number={track.track ?? index + 1}
            title={track.title}
            {...(track.performer === null ? {} : { performer: track.performer })}
            duration={track.duration === null ? '' : clockText(durationSeconds(track.duration))}
            format={track.format}
            onPlay={() => playFrom(ids.slice(index))}
          />
        ))}
      </div>
    </>
  )
}
