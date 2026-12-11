import {
  AccountRow,
  Button,
  ConfirmDialog,
  createQuestions,
  PageHead,
  SignedInStrip,
} from '@fonoteca/ui-next'
import { useState } from 'react'
import type { Account } from '../../../api/session.ts'
import { session } from '../../../api/session.ts'
import { useAccount } from '../../../session/SessionGate.tsx'
import { LoadedView } from '../../albums/LoadedView.tsx'
import { Notice } from '../../albums/Notice.tsx'
import { useLoaded } from '../../albums/useLoaded.ts'
import { AccountDialog } from './AccountDialog.tsx'
import styles from './AccountsScreen.module.css'
import { accounts } from './accounts.ts'
import { PasswordDialog } from './PasswordDialog.tsx'
import { adminCount } from './roles.ts'
import { SettingsLayout } from './SettingsLayout.tsx'

const ask = createQuestions()

type Dialogs =
  | { readonly kind: 'none' }
  | { readonly kind: 'edit'; readonly account: Account | undefined }
  | { readonly kind: 'password'; readonly username: string | undefined }

/** Settings, accounts: who is signed in, and for an administrator everyone, with what each may do. */
export function AccountsScreen() {
  const me = useAccount()
  const isAdmin = me.roles.includes('admin')
  const mayChangePassword = isAdmin || me.roles.includes('settings')
  const [everyone, reload] = useLoaded(
    () => (isAdmin ? accounts.list() : Promise.resolve([] as readonly Account[])),
    'accounts',
  )
  const [dialog, setDialog] = useState<Dialogs>({ kind: 'none' })
  const [problem, setProblem] = useState<string>()
  const close = () => setDialog({ kind: 'none' })

  async function signOut() {
    await session.signOut()
    window.location.reload()
  }

  async function remove(account: Account) {
    const agreed = await ask({
      title: `Delete ${account.displayName}?`,
      description: 'Their hearts, ratings, plays and playlists go with the account.',
      confirmLabel: 'Delete account',
      tone: 'danger',
    })
    if (!agreed) return
    try {
      await accounts.remove(account.username)
      setProblem(undefined)
      reload()
    } catch (error) {
      setProblem(error instanceof Error ? error.message : String(error))
    }
  }

  return (
    <div className={styles.frame}>
      <PageHead
        trail={[{ label: 'Fonoteca', href: '/' }, { label: 'Settings' }]}
        title="Accounts"
        count={isAdmin && everyone.state === 'ready' ? everyone.data.length : undefined}
        controls={
          isAdmin ? (
            <Button
              variant="primary"
              icon="plus"
              onClick={() => setDialog({ kind: 'edit', account: undefined })}
            >
              Add account
            </Button>
          ) : undefined
        }
      />
      <SettingsLayout current="/settings/accounts">
        <SignedInStrip
          className={styles.strip}
          name={me.displayName}
          caption={`Signed in as ${me.username}`}
        >
          {mayChangePassword ? (
            <Button
              variant="ghost"
              size="sm"
              onClick={() => setDialog({ kind: 'password', username: undefined })}
            >
              Change password
            </Button>
          ) : null}
          <Button variant="ghost" size="sm" onClick={() => void signOut()}>
            Sign out
          </Button>
        </SignedInStrip>
        {problem ? (
          <p className={styles.problem} role="alert">
            {problem}
          </p>
        ) : null}
        {isAdmin ? (
          <LoadedView loaded={everyone} what="the accounts" onRetry={reload}>
            {(all) =>
              all.length === 0 ? (
                <Notice title="No accounts" text="Add the first one." />
              ) : (
                <div className={styles.list}>
                  {all.map((account) => {
                    const isLastAdmin = account.roles.includes('admin') && adminCount(all) === 1
                    return (
                      <AccountRow
                        key={account.username}
                        name={account.displayName}
                        roles={account.roleText}
                        isYou={account.username === me.username}
                        actions={[
                          { value: 'edit', label: 'Edit roles and limits' },
                          { value: 'password', label: 'Set password' },
                          { separator: 'Remove' },
                          {
                            value: 'delete',
                            label: 'Delete account',
                            tone: 'danger',
                            disabled: isLastAdmin,
                            ...(isLastAdmin ? { detail: 'The last administrator stays' } : {}),
                          },
                        ]}
                        onAction={(value) => {
                          if (value === 'edit') setDialog({ kind: 'edit', account })
                          else if (value === 'password')
                            setDialog({ kind: 'password', username: account.username })
                          else void remove(account)
                        }}
                      />
                    )
                  })}
                </div>
              )
            }
          </LoadedView>
        ) : null}
      </SettingsLayout>
      <AccountDialog
        editing={dialog.kind === 'edit' ? dialog.account : undefined}
        isOpen={dialog.kind === 'edit'}
        onClose={close}
        onSaved={reload}
      />
      <PasswordDialog
        username={dialog.kind === 'password' ? dialog.username : undefined}
        isOpen={dialog.kind === 'password'}
        onClose={close}
      />
      <ConfirmDialog ask={ask} />
    </div>
  )
}
