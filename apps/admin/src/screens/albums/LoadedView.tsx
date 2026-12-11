import { Button } from '@fonoteca/ui-next'
import type { ReactNode } from 'react'

import { Notice } from './Notice.tsx'
import type { Loaded } from './useLoaded.ts'

/** Shows `children` for a ready answer, and the loading or failure notice until there is one. */
export function LoadedView<T>({
  loaded,
  what,
  onRetry,
  children,
}: {
  readonly loaded: Loaded<T>
  /** Names the thing being loaded, such as "the tracks". */
  readonly what: string
  readonly onRetry: () => void
  readonly children: (data: T) => ReactNode
}) {
  if (loaded.state === 'loading') {
    return <Notice title={`Loading ${what}`} text="Asking the server." />
  }
  if (loaded.state === 'failed') {
    return (
      <Notice title={`${capitalised(what)} could not be loaded`} text={loaded.message}>
        <Button onClick={onRetry}>Try again</Button>
      </Notice>
    )
  }
  return children(loaded.data)
}

const capitalised = (text: string) => text.charAt(0).toLocaleUpperCase() + text.slice(1)
