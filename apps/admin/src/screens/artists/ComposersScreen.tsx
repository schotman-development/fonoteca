import { Cover, PersonRow } from '@fonoteca/ui-next'

import { composers } from '../../api/artists.ts'
import { COMPOSER_SHOWS, counted, type ListSearch, lifeSpan, serverNames } from './listSearch.ts'
import { PeopleList } from './PeopleList.tsx'
import { composerPath, portraitOf } from './routeLink.ts'
import { PAGE_SIZE, usePagedList } from './usePagedList.ts'

const PORTRAIT_SIZE = 40

export function ComposersScreen({
  search,
  onSearch,
}: {
  readonly search: ListSearch
  readonly onSearch: (next: ListSearch) => void
}) {
  const { show, sort } = serverNames(search, COMPOSER_SHOWS)
  const list = usePagedList(
    (offset) =>
      composers.list({
        q: search.q ?? '',
        show: show,
        sort: sort,
        offset,
        count: PAGE_SIZE,
      }),
    `${search.q}|${show}|${sort}`,
  )

  return (
    <PeopleList
      title="Composers"
      shows={COMPOSER_SHOWS}
      search={search}
      onSearch={onSearch}
      list={list}
      nothingHeld="Composers appear here once songs name a composer."
      row={(composer) => {
        const src = portraitOf(composer.id, composer.hasCover)
        return (
          <PersonRow
            key={composer.id}
            href={composerPath(composer.id)}
            name={composer.name}
            detail={lifeSpan(composer.born, composer.died)}
            portrait={
              src ? (
                <Cover name={composer.name} src={src} shape="round" size={PORTRAIT_SIZE} />
              ) : undefined
            }
            extraCount={counted(composer.workCount, 'work')}
            count={counted(composer.albumCount, 'album')}
          />
        )
      }}
    />
  )
}
