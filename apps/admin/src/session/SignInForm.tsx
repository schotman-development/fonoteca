import { Button, Stack } from '@fonoteca/ui-next'
import { type FormEvent, useState } from 'react'

import type { Account } from '../api/session.ts'
import styles from './SignInForm.module.css'

export type SignInFormProps = {
  readonly signIn: (username: string, password: string) => Promise<Account>
  readonly onSignedIn: (account: Account) => void
}

export function SignInForm({ signIn, onSignedIn }: SignInFormProps) {
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    setBusy(true)
    setError(undefined)
    try {
      onSignedIn(await signIn(username.trim(), password))
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Signing in failed')
      setBusy(false)
    }
  }

  return (
    <main className={styles.page}>
      <form className={styles.form} onSubmit={(event) => void submit(event)}>
        <h1 className={styles.title}>Sign in to Fonoteca</h1>
        <label className={styles.field}>
          Username
          <input
            className={styles.input}
            value={username}
            autoComplete="username"
            autoCapitalize="none"
            required
            onChange={(event) => setUsername(event.target.value)}
          />
        </label>
        <label className={styles.field}>
          Password
          <input
            className={styles.input}
            type="password"
            value={password}
            autoComplete="current-password"
            required
            onChange={(event) => setPassword(event.target.value)}
          />
        </label>
        {error ? (
          <p className={styles.error} role="alert">
            {error}
          </p>
        ) : null}
        <Stack justify="end">
          <Button type="submit" variant="primary" disabled={busy}>
            Sign in
          </Button>
        </Stack>
      </form>
    </main>
  )
}
