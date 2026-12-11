import { Button, Dialog, Entry } from '@fonoteca/ui-next'
import { useState } from 'react'
import styles from './AccountsScreen.module.css'
import { accounts } from './accounts.ts'

type Props = {
  /** Whose password is set; none changes the signed-in person's own, which asks for the current one. */
  readonly username: string | undefined
  readonly isOpen: boolean
  readonly onClose: () => void
}

export function PasswordDialog(props: Props) {
  return <Form key={`${props.isOpen}${props.username ?? ''}`} {...props} />
}

function Form({ username, isOpen, onClose }: Props) {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [problem, setProblem] = useState<string>()
  const [busy, setBusy] = useState(false)

  async function save() {
    setBusy(true)
    setProblem(undefined)
    try {
      if (username === undefined) await accounts.changeOwnPassword(current, next)
      else await accounts.setPassword(username, next)
      onClose()
    } catch (error) {
      setProblem(error instanceof Error ? error.message : String(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Dialog
      open={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={username === undefined ? 'Change password' : `Set a password for ${username}`}
      size="sm"
      dismissible={!busy}
      actions={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant="primary"
            disabled={busy || next === '' || (username === undefined && current === '')}
            onClick={() => void save()}
          >
            Save password
          </Button>
        </>
      }
    >
      <div className={styles.form}>
        {username === undefined ? (
          <Entry
            label="Current password"
            type="password"
            autoComplete="current-password"
            value={current}
            onChange={(event) => setCurrent(event.target.value)}
          />
        ) : null}
        <Entry
          label="New password"
          type="password"
          autoComplete="new-password"
          value={next}
          onChange={(event) => setNext(event.target.value)}
        />
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
      </div>
    </Dialog>
  )
}
