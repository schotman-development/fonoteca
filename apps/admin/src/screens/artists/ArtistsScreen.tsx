import { Cover, PersonRow, Status } from '@fonoteca/ui-next'

import { artists } from '../../api/artists.ts'
import { ARTIST_SHOWS, counted, type ListSearch, serverNames } from './listSearch.ts'
import { PeopleList } from './PeopleList.tsx'
import { artistPath, portraitOf } from './routeLink.ts'
import { PAGE_SIZE, usePagedList } from './usePagedList.ts'

const PORTRAIT_SIZE = 40

export function ArtistsScreen({
  search,
  onSearch,
}: {
  readonly search: ListSearch
  readonly onSearch: (next: ListSearch) => void
}) {
  const { show, sort } = serverNames(search, ARTIST_SHOWS)
  const list = usePagedList(
    (offset) =>
      artists.list({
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
      title="Artists"
      shows={ARTIST_SHOWS}
      search={search}
      onSearch={onSearch}
      list={list}
      nothingHeld="Artists appear here once a scan has read songs that name them."
      row={({ artist, genres, isFollowed }) => {
        const src = portraitOf(artist.id, artist.hasCover)
        return (
          <PersonRow
            key={artist.id}
            href={artistPath(artist.id)}
            name={artist.name}
            detail={genres.join(', ')}
            portrait={
              src ? (
                <Cover name={artist.name} src={src} shape="round" size={PORTRAIT_SIZE} />
              ) : undefined
            }
            status={isFollowed ? <Status>Following</Status> : undefined}
            count={counted(artist.albumCount, 'album')}
          />
        )
      }}
    />
  )
}
