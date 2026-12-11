import { Person, RoleRow, SectionHeading } from '@fonoteca/ui-next'

import { albums, type CreditGroup } from '../../api/albums.ts'
import styles from './AlbumPage.module.css'
import { creditsByRole, groupHeading } from './albumText.ts'
import { LoadedView } from './LoadedView.tsx'
import { Notice } from './Notice.tsx'
import { useLoaded } from './useLoaded.ts'

/** Who made the album, by line-up: songs next to each other that state the same people share a section. */
export function CreditsTab({ albumId }: { readonly albumId: string }) {
  const [credits, reload] = useLoaded(() => albums.credits(albumId), albumId)
  return (
    <LoadedView loaded={credits} what="the credits" onRetry={reload}>
      {(groups) => {
        const stated = groups.filter((group) => group.credits.length > 0)
        if (stated.length === 0) {
          return (
            <Notice
              title="No credits"
              text="The files of this album state no performers, producers or engineers."
            />
          )
        }
        return (
          <div className={styles.rows}>
            {stated.map((group) => (
              <Section key={group.songs[0]?.id ?? groupHeading(group)} group={group} />
            ))}
          </div>
        )
      }}
    </LoadedView>
  )
}

function Section({ group }: { readonly group: CreditGroup }) {
  return (
    <section>
      <SectionHeading>{groupHeading(group)}</SectionHeading>
      {creditsByRole(group.credits).map(({ role, people }) => (
        <RoleRow key={role} roleName={role}>
          {people.map((credit) => (
            <Person
              key={credit.artist.id}
              name={credit.artist.name}
              href={`/artists/${encodeURIComponent(credit.artist.id)}`}
            />
          ))}
        </RoleRow>
      ))}
    </section>
  )
}
