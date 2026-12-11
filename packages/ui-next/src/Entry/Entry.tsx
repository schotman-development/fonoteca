import { type InputHTMLAttributes, useId } from 'react'

import styles from './Entry.module.css'

export type EntryFormat = 'text' | 'mono' | 'list'

export type EntryProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'id'> & {
  readonly label: string
  /** Mono is for identifiers; list holds several values joined with "; ". */
  readonly format?: EntryFormat
  /** A person's correction is stored beside the catalogue's; the dot says this field has one. */
  readonly edited?: boolean
}

/** A labelled field that looks like text until it is focused, as the tag editor wants. */
export function Entry({ label, format = 'text', edited = false, className, ...rest }: EntryProps) {
  const inputId = useId()
  return (
    <div className={className ? `${styles.root} ${className}` : styles.root}>
      <label className={styles.label} htmlFor={inputId}>
        {label}
        {edited ? <span className={styles.edited}>(edited)</span> : null}
      </label>
      <input id={inputId} className={styles.input} data-format={format} {...rest} />
    </div>
  )
}
