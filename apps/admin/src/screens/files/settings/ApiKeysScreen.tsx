import { Button, Entry } from '@fonoteca/ui-next'
import { type FormEvent, useState } from 'react'

import { LoadedView } from '../../albums/LoadedView.tsx'
import { Notice } from '../../albums/Notice.tsx'
import { useLoaded } from '../../albums/useLoaded.ts'
import { apiKeys } from './apiKeys.ts'
import styles from './SettingsPage.module.css'
import { SettingsPage } from './SettingsPage.tsx'

const messageOf = (error: unknown) => (error instanceof Error ? error.message : String(error))

/** Settings, API keys: the signed-in account's own keys; a new key's secret is shown once. */
export function ApiKeysScreen() {
  const [keys, reload] = useLoaded(apiKeys.list, 'api-keys')
  const [name, setName] = useState('')
  const [made, setMade] = useState<{ readonly name: string; readonly key: string }>()
  const [problem, setProblem] = useState<string>()

  async function act(work: () => Promise<unknown>) {
    setProblem(undefined)
    try {
      await work()
      reload()
    } catch (error) {
      setProblem(messageOf(error))
    }
  }

  const create = (event: FormEvent) => {
    event.preventDefault()
    void act(async () => {
      const created = await apiKeys.create(name.trim())
      setMade({ name: created.name, key: created.key })
      setName('')
    })
  }

  return (
    <SettingsPage path="/settings/api-keys" title="API keys">
      <div className={styles.stack}>
        <form className={styles.form} onSubmit={create}>
          <Entry label="Name" value={name} onChange={(event) => setName(event.target.value)} />
          <Button type="submit" variant="primary" disabled={name.trim() === ''}>
            Create key
          </Button>
        </form>
        {made ? (
          <Notice
            title={`Key ${made.name} made`}
            text={`${made.key} — copy it now; it is not shown again.`}
          />
        ) : null}
        {problem ? <p role="alert">{problem}</p> : null}
        <LoadedView loaded={keys} what="the keys" onRetry={reload}>
          {(all) =>
            all.length === 0 ? (
              <Notice
                title="No keys"
                text="Make one above to sign a client in without a password."
              />
            ) : (
              all.map((key) => (
                <div key={key.id} className={styles.row}>
                  <span>
                    {key.name} · made {new Date(key.created).toLocaleDateString()} ·{' '}
                    {key.lastUsed
                      ? `last used ${new Date(key.lastUsed).toLocaleDateString()}`
                      : 'never used'}
                  </span>
                  <Button variant="ghost" onClick={() => void act(() => apiKeys.revoke(key.id))}>
                    Revoke
                  </Button>
                </div>
              ))
            )
          }
        </LoadedView>
      </div>
    </SettingsPage>
  )
}
