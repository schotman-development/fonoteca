import { Button, Dialog, Entry } from '@fonoteca/ui-next'
import { useState } from 'react'

export type Renaming = {
  /** The entry's name; null renames the open folder itself. */
  readonly name: string | null
  readonly current: string
}

type Props = {
  readonly renaming: Renaming | undefined
  /** Throws to keep the dialog open with the server's reason. */
  readonly onRename: (renaming: Renaming, newName: string) => Promise<void>
  readonly onClose: () => void
}

export function RenameDialog({ renaming, onRename, onClose }: Props) {
  // Keyed, so each rename starts from the name of the thing being renamed.
  return (
    <Asking
      key={renaming?.current ?? ''}
      renaming={renaming}
      onRename={onRename}
      onClose={onClose}
    />
  )
}

function Asking({ renaming, onRename, onClose }: Props) {
  const [newName, setNewName] = useState(renaming?.current ?? '')
  const [problem, setProblem] = useState<string>()
  const [busy, setBusy] = useState(false)
  const trimmed = newName.trim()

  async function submit() {
    if (!renaming || trimmed === '' || trimmed === renaming.current) return
    setBusy(true)
    setProblem(undefined)
    try {
      await onRename(renaming, trimmed)
      onClose()
    } catch (error) {
      setProblem(error instanceof Error ? error.message : String(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog
      open={renaming !== undefined}
      onOpenChange={(open) => !open && onClose()}
      title={renaming?.name === null ? 'Rename folder' : 'Rename file'}
      size="sm"
      actions={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant="primary"
            disabled={busy || trimmed === '' || trimmed === renaming?.current}
            onClick={() => void submit()}
          >
            Rename
          </Button>
        </>
      }
    >
      <Entry
        label="Name"
        value={newName}
        onChange={(event) => setNewName(event.target.value)}
        onKeyDown={(event) => event.key === 'Enter' && void submit()}
      />
      {problem ? <p role="alert">{problem}</p> : null}
    </Dialog>
  )
}
