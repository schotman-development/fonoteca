import { FactRow, FactValue, Link, SectionHeading } from '@fonoteca/ui-next'
import { Fragment } from 'react'

import {
  type ArtistFacts,
  type ArtistLink,
  artists,
  type BiographyView,
} from '../../api/artists.ts'
import styles from './ArtistBiography.module.css'
import {
  linkGroups,
  linkLabel,
  paragraphsOf,
  partialDate,
  ratingText,
  relationshipNote,
} from './artistFacts.ts'
import { FailedNotice, Loading, Notice } from './Notice.tsx'
import { useRemote } from './useRemote.ts'

export function ArtistBiography({ id }: { readonly id: string }) {
  const { remote, reload } = useRemote(() => artists.biography(id), id)
  if (remote.status === 'loading')
    return (
      <div className={styles.page}>
        <Loading what="the biography" />
      </div>
    )
  if (remote.status === 'failed')
    return (
      <div className={styles.page}>
        <FailedNotice remote={remote} retry={reload} />
      </div>
    )
  const view = remote.data
  return (
    <div className={styles.page}>
      <div className={styles.about}>
        <About view={view} />
        {view.facts.facts && view.facts.facts.relationships.length > 0 ? (
          <Relationships facts={view.facts.facts} />
        ) : null}
      </div>
      <div className={styles.facts}>
        <Facts view={view} />
      </div>
    </div>
  )
}

function About({ view }: { readonly view: BiographyView }) {
  if (!view.text)
    return <Notice title="No biography">Nothing has been written about this artist yet.</Notice>
  const { source } = view
  return (
    <div className={styles.text}>
      {paragraphsOf(view.text).map((paragraph) => (
        <p key={paragraph}>{paragraph}</p>
      ))}
      {source ? (
        <p className={styles.source}>
          {source.url ? (
            <Link href={source.url} target="_blank" rel="noopener noreferrer">
              From {source.name}
            </Link>
          ) : (
            `From ${source.name}`
          )}
          {source.licence ? ` · Text under ${source.licence}` : ''}
        </p>
      ) : null}
    </div>
  )
}

function Relationships({ facts }: { readonly facts: ArtistFacts }) {
  return (
    <section>
      <SectionHeading note="from MusicBrainz">Relationships</SectionHeading>
      <dl className={styles.relationships}>
        {facts.relationships.map((group) => (
          <Fragment key={group.label}>
            <dt>{group.label}</dt>
            <dd>
              {group.entries.map((entry) => {
                const { years, qualifiers } = relationshipNote(entry)
                return (
                  <div key={`${entry.id}${entry.begin}`} className={styles.relation}>
                    <span>{entry.name}</span>
                    {years || qualifiers ? (
                      <span className={styles.relationNote}>
                        {[years, qualifiers].filter(Boolean).join(' · ')}
                      </span>
                    ) : null}
                  </div>
                )
              })}
            </dd>
          </Fragment>
        ))}
      </dl>
    </section>
  )
}

function Facts({ view }: { readonly view: BiographyView }) {
  const { state, facts, musicBrainzId } = view.facts
  if (!facts) {
    return (
      <Notice title="MusicBrainz facts unavailable">
        {state === 'NoId'
          ? 'The files state no MusicBrainz id for this artist, so there is nothing to ask.'
          : state === 'NotFound'
            ? 'MusicBrainz has no such artist.'
            : 'MusicBrainz could not be asked just now.'}
      </Notice>
    )
  }
  const rating = ratingText(facts.rating)
  const born = [partialDate(facts.begin), facts.beginPlace && `in ${facts.beginPlace}`]
    .filter(Boolean)
    .join(' ')
  return (
    <>
      <SectionHeading level={3}>From MusicBrainz</SectionHeading>
      <div className={styles.group}>
        <FactRow label="Name">
          <FactValue
            note={
              facts.sortName && facts.sortName !== facts.name
                ? `sorts as ${facts.sortName}`
                : undefined
            }
          >
            {facts.name}
          </FactValue>
        </FactRow>
        {text('Type', facts.type)}
        {text('Gender', facts.gender)}
        {text(facts.type === 'Person' ? 'Born' : 'Formed', born)}
        {facts.ended
          ? text(facts.type === 'Person' ? 'Died' : 'Ended', partialDate(facts.end))
          : null}
        {text('Area', facts.area ?? facts.country)}
        {facts.aliases.length > 0 ? (
          <FactRow label="Alias">
            {facts.aliases.map((alias) => (
              <FactValue key={alias}>{alias}</FactValue>
            ))}
          </FactRow>
        ) : null}
        {facts.ipis.length > 0 ? (
          <FactRow label="IPI">
            {facts.ipis.map((ipi) => (
              <FactValue key={ipi}>{ipi}</FactValue>
            ))}
          </FactRow>
        ) : null}
        {text('MBID', musicBrainzId)}
      </div>
      <div className={styles.group}>
        {text('Genres', facts.genres.join(', '))}
        {text('Tags', facts.tags.join(', '))}
        {text('Rating', rating)}
      </div>
      <div className={styles.group}>
        {linkGroups(facts.links).map((group) => (
          <FactRow key={group.kind} label={group.kind}>
            <FactValue>
              <Links links={group.links} />
            </FactValue>
          </FactRow>
        ))}
      </div>
    </>
  )
}

function text(label: string, value: string | null | undefined) {
  return value ? (
    <FactRow label={label}>
      <FactValue>{value}</FactValue>
    </FactRow>
  ) : null
}

/** Dot-separated; an ended address is named but not offered. */
function Links({ links }: { readonly links: readonly ArtistLink[] }) {
  return (
    <span className={styles.links}>
      {links.map((link, index) => (
        <Fragment key={link.url}>
          {index > 0 ? <span aria-hidden="true"> {'·'} </span> : null}
          {link.ended ? (
            <span className={styles.ended}>{linkLabel(link)} (ended)</span>
          ) : (
            <Link size="sm" href={link.url} target="_blank" rel="noopener noreferrer">
              {linkLabel(link)}
            </Link>
          )}
        </Fragment>
      ))}
    </span>
  )
}
