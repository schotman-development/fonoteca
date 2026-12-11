import styles from './ColumnHeader.module.css'

type Column = {
  readonly key: string
  /** Empty for a column that only holds space over a cover or a chevron. */
  readonly label: string
  readonly grow?: boolean
}

const COLUMNS = {
  albums: [
    { key: 'cover', label: '' },
    { key: 'title', label: 'Title', grow: true },
    { key: 'artist', label: 'Artist' },
    { key: 'year', label: 'Year' },
    { key: 'tracks', label: 'Tracks' },
    { key: 'format', label: 'Format' },
    { key: 'status', label: '' },
    { key: 'chevron', label: '' },
  ],
  albumFiles: [
    { key: 'number', label: '#' },
    { key: 'title', label: 'Title', grow: true },
    { key: 'artist', label: 'Artist' },
    { key: 'fileName', label: 'File' },
  ],
  playlist: [
    { key: 'position', label: '#' },
    { key: 'art', label: '' },
    { key: 'title', label: 'Title', grow: true },
    { key: 'playlistArtist', label: 'Artist' },
    { key: 'playlistAlbum', label: 'Album' },
    { key: 'length', label: 'Length' },
    { key: 'action', label: '' },
  ],
  smartPlaylist: [
    { key: 'art', label: '' },
    { key: 'title', label: 'Title', grow: true },
    { key: 'smartArtist', label: 'Artist' },
    { key: 'smartAlbum', label: 'Album' },
    { key: 'length', label: 'Length' },
    { key: 'smartFormat', label: 'Format' },
  ],
} as const satisfies Record<string, readonly Column[]>

export type ColumnHeaderProps = {
  /** Which table the header sits over: the album list, the files of one album, or a playlist's songs. */
  readonly columns: keyof typeof COLUMNS
}

/** The titles over a table of rows; it takes the widths of the rows it sits over. */
export function ColumnHeader({ columns }: ColumnHeaderProps) {
  return (
    <div className={styles.root}>
      {COLUMNS[columns].map((column) => (
        <span
          key={column.key}
          className={styles.cell}
          data-column={column.key}
          data-grow={'grow' in column || undefined}
        >
          {column.label}
        </span>
      ))}
    </div>
  )
}
