import { Icon } from '../Icon/Icon.tsx'
import parts from '../RowParts/RowParts.module.css'
import styles from './FileRow.module.css'

export type FileRowProps = {
  readonly number: number
  readonly title: string
  readonly artist: string
  readonly fileName: string
  /** The file is playing now. */
  readonly listening?: boolean
  /** The title is an input. */
  readonly editing?: boolean
  readonly onTitleChange?: (title: string) => void
  /** Makes the title a button that starts editing it. */
  readonly onEdit?: () => void
  readonly onPlay: () => void
}

/** A file in the tag editor: its number plays it, its title can be edited in place. */
export function FileRow({
  number,
  title,
  artist,
  fileName,
  listening = false,
  editing = false,
  onTitleChange,
  onEdit,
  onPlay,
}: FileRowProps) {
  return (
    <div
      className={`${parts.row} ${parts.interactive} ${styles.root}`}
      data-active={listening || undefined}
    >
      <button
        type="button"
        className={`${parts.link} ${parts.number} ${parts.above}`}
        data-swap={listening ? undefined : ''}
        aria-label={`${listening ? 'Pause' : 'Play'} ${title}`}
        onClick={onPlay}
      >
        {listening ? <Icon name="pause" size={16} /> : <span>{number}</span>}
        {listening ? null : <Icon name="play" size={16} />}
      </button>
      {editing ? (
        <input
          className={styles.input}
          aria-label="Title"
          value={title}
          onChange={(event) => onTitleChange?.(event.target.value)}
        />
      ) : onEdit ? (
        <button
          type="button"
          className={`${styles.title} ${styles.editable}`}
          data-listening={listening || undefined}
          aria-label={`Edit title of ${title}`}
          onClick={onEdit}
        >
          {title}
        </button>
      ) : (
        <span className={styles.title} data-listening={listening || undefined}>
          {title}
        </span>
      )}
      <span className={styles.artist}>{artist}</span>
      <span className={styles.fileName}>{fileName}</span>
    </div>
  )
}
