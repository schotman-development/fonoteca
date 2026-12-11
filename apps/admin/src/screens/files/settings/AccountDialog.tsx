import { Button, Check, Dialog, Entry } from '@fonoteca/ui-next'
import { useState } from 'react'

import type { Account } from '../../../api/session.ts'
import styles from './AccountsScreen.module.css'
import { accounts } from './accounts.ts'
import { NEW_ACCOUNT_ROLES, ROLE_CHOICES, withRole } from './roles.ts'

type Props = {
  /** The account being edited; none adds one. */
  readonly editing: Account | undefined
  readonly isOpen: boolean
  readonly onClose: () => void
  readonly onSaved: () => void
}

export function AccountDialog({ editing, isOpen, onClose, onSaved }: Props) {
  // Keyed, so each opening starts from the account it is for.
  return (
    <Form
      key={editing?.username ?? 'new'}
      editing={editing}
      isOpen={isOpen}
      onClose={onClose}
      onSaved={onSaved}
    />
  )
}

function Form({ editing, isOpen, onClose, onSaved }: Props) {
  const [username, setUsername] = useState(editing?.username ?? '')
  const [displayName, setDisplayName] = useState(
    editing && editing.displayName !== editing.username ? editing.displayName : '',
  )
  const [password, setPassword] = useState('')
  const [email, setEmail] = useState(editing?.email ?? '')
  const [bitRate, setBitRate] = useState(String(editing?.maximumBitRateKbps ?? 0))
  const [roles, setRoles] = useState<readonly string[]>(editing?.roles ?? NEW_ACCOUNT_ROLES)
  const [problem, setProblem] = useState<string>()
  const [busy, setBusy] = useState(false)

  const kbps = Number(bitRate)
  const isValid =
    Number.isInteger(kbps) &&
    kbps >= 0 &&
    (editing !== undefined || (username.trim() !== '' && password !== ''))

  async function save() {
    setBusy(true)
    setProblem(undefined)
    const settings = {
      roles,
      email: email.trim() === '' ? null : email.trim(),
      maximumBitRateKbps: kbps,
      // The folder limit has no control here yet: an edit hands back what the account had.
      musicRootIds: editing?.musicRootIds ?? null,
      displayName: displayName.trim() === '' ? null : displayName.trim(),
    }
    try {
      if (editing) await accounts.save(editing.username, settings)
      else await accounts.add(username.trim(), password, settings)
      onSaved()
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
      title={editing ? `Edit ${editing.displayName}` : 'Add account'}
      dismissible={!busy}
      actions={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="primary" disabled={busy || !isValid} onClick={() => void save()}>
            {editing ? 'Save' : 'Add account'}
          </Button>
        </>
      }
    >
      <div className={styles.form}>
        {editing ? null : (
          <>
            <Entry
              label="Username"
              value={username}
              onChange={(event) => setUsername(event.target.value)}
            />
            <Entry
              label="Password"
              type="password"
              autoComplete="new-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
          </>
        )}
        <Entry
          label="Name shown"
          value={displayName}
          onChange={(event) => setDisplayName(event.target.value)}
        />
        <Entry
          label="Email"
          type="email"
          value={email}
          onChange={(event) => setEmail(event.target.value)}
        />
        <Entry
          label="Bit rate limit (kbps, 0 for none)"
          inputMode="numeric"
          value={bitRate}
          onChange={(event) => setBitRate(event.target.value)}
        />
        <fieldset className={styles.roles}>
          <legend className={styles.legend}>Roles</legend>
          {ROLE_CHOICES.map((choice) => (
            <Check
              key={choice.role}
              checked={roles.includes(choice.role)}
              onChange={(event) => setRoles(withRole(roles, choice.role, event.target.checked))}
            >
              {choice.label}
            </Check>
          ))}
        </fieldset>
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
      </div>
    </Dialog>
  )
}
