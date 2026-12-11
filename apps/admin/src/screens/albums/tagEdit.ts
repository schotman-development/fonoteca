import type { AlbumTags, AlbumTagsEdit, TagField, TagValues } from '../../api/albums.ts'
import { dateText, joinValues, splitValues } from './albumText.ts'

/** The album-level fields of the tag grid a person may change; the rest are shown as the files state them. */
export type AlbumFieldKey = 'title' | 'albumArtist' | 'sortName' | 'released' | 'label' | 'genres'

export type AlbumDraft = Partial<Record<AlbumFieldKey, string>>

const TAG_FIELD: Record<AlbumFieldKey, TagField> = {
  title: 'Album',
  albumArtist: 'AlbumArtist',
  sortName: 'AlbumSort',
  released: 'Date',
  label: 'Label',
  genres: 'Genre',
}

/** What each field shows before anybody types: the files' own values. */
export function shownValues(tags: AlbumTags): Record<AlbumFieldKey, string> {
  return {
    title: tags.title,
    albumArtist: tags.albumArtist ?? '',
    sortName: tags.sortName ?? '',
    released: dateText(tags.released),
    label: joinValues(tags.labels),
    genres: joinValues(tags.genres),
  }
}

const valuesOf = (key: AlbumFieldKey, text: string): string[] =>
  key === 'label' || key === 'genres' ? splitValues(text) : text.trim() === '' ? [] : [text.trim()]

/** The fields a person changed: a field typed back to what the files say is no change, and a title is never blank. */
export function changedAlbumFields(tags: AlbumTags, draft: AlbumDraft): AlbumFieldKey[] {
  const shown = shownValues(tags)
  return (Object.keys(draft) as AlbumFieldKey[]).filter((key) => {
    const text = draft[key] ?? shown[key]
    if (text === shown[key]) return false
    return key !== 'title' || text.trim() !== ''
  })
}

export function changedTitles(
  files: readonly { readonly id: string; readonly title: string }[],
  titles: Readonly<Record<string, string>>,
): string[] {
  return files
    .filter((file) => titles[file.id] !== undefined && titles[file.id] !== file.title)
    .filter((file) => (titles[file.id] ?? '').trim() !== '')
    .map((file) => file.id)
}

/** The request body for the planner and the writer; empty when nothing was changed. */
export function buildEdit(
  tags: AlbumTags,
  draft: AlbumDraft,
  files: readonly { readonly id: string; readonly title: string }[],
  titles: Readonly<Record<string, string>>,
): AlbumTagsEdit | undefined {
  const album: TagValues = {}
  for (const key of changedAlbumFields(tags, draft)) {
    album[TAG_FIELD[key]] = valuesOf(key, draft[key] ?? '')
  }
  const fileEdits: Record<string, TagValues> = {}
  for (const id of changedTitles(files, titles)) {
    fileEdits[id] = { Title: [(titles[id] ?? '').trim()] }
  }
  return Object.keys(album).length === 0 && Object.keys(fileEdits).length === 0
    ? undefined
    : { album, files: fileEdits }
}
