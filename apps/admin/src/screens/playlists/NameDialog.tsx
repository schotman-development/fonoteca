import { Button, Dialog, ValueInput } from '@fonoteca/ui-next'
import { type FormEvent, useState } from 'react'

import { ApiError } from '../../api/http.ts'
import styles from './NameDialog.module.css'

export type NameDialogProps = {
  readonly title: string
  readonly confirmLabel: string
  readonly initialName?: string
  readonly open: boolean
  readonly onClose: () => void
  /** Rejects with the sentence to show where the server refused. */
  readonly onSubmit: (name: string) => Promise<void>
}

/** Asks for a playlist's name; the server's refusal stays in the dialog so the name is not lost. */
export function NameDialog({
  title,
  confirmLabel,
  initialName = '',
  open,
  onClose,
  onSubmit,
}: NameDialogProps) {
  const [name, setName] = useState(initialName)
  const [problem, setProblem] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    setBusy(true)
    setProblem(null)
    try {
      await onSubmit(name.trim())
    } catch (error) {
      setProblem(error instanceof ApiError ? error.message : 'The server could not be reached.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog
      title={title}
      size="sm"
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose()
      }}
      actions={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant="primary"
            type="submit"
            form="playlist-name"
            disabled={busy || name.trim() === ''}
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <form id="playlist-name" className={styles.form} onSubmit={(event) => void submit(event)}>
        <ValueInput
          aria-label="Playlist name"
          placeholder="Name"
          value={name}
          maxLength={200}
          onChange={(event) => setName(event.target.value)}
        />
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
      </form>
    </Dialog>
  )
}
