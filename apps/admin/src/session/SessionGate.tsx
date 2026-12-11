import { createContext, type ReactNode, useContext, useEffect, useState } from 'react'

import { ApiError, onSignedOut } from '../api/http.ts'
import { type Account, session } from '../api/session.ts'
import { SignInForm } from './SignInForm.tsx'

const SignedIn = createContext<Account | undefined>(undefined)

/** The signed-in account; only callable under the gate, which renders nothing else until there is one. */
export function useAccount(): Account {
  const account = useContext(SignedIn)
  if (!account) throw new Error('useAccount outside the SessionGate')
  return account
}

type Gate =
  | { readonly kind: 'checking' }
  | { readonly kind: 'signed-out' }
  | { readonly kind: 'in'; readonly account: Account }

/**
 * The app, or the form that signs somebody in to it. The session is a cookie
 * the server sets; any request that comes back 401 later closes the gate again.
 */
export function SessionGate({ children }: { readonly children: ReactNode }) {
  const [gate, setGate] = useState<Gate>({ kind: 'checking' })

  useEffect(() => {
    session.read().then(
      (account) => setGate({ kind: 'in', account }),
      (error: unknown) => {
        // A 401 is the expected answer; anything else (the server down) is shown by the form's own request.
        if (!(error instanceof ApiError) || error.status !== 401) console.error(error)
        setGate({ kind: 'signed-out' })
      },
    )
    return onSignedOut(() => setGate({ kind: 'signed-out' }))
  }, [])

  if (gate.kind === 'checking') return null
  if (gate.kind === 'signed-out') {
    return (
      <SignInForm
        onSignedIn={(account) => setGate({ kind: 'in', account })}
        signIn={session.signIn}
      />
    )
  }
  return <SignedIn value={gate.account}>{children}</SignedIn>
}
