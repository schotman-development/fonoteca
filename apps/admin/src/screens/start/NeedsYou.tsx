import { KindRow, PageHead, Stack } from '@fonoteca/ui-next'

import { type NeedKind, needsYou } from '../../api/needsYou.ts'
import styles from './NeedsYou.module.css'
import { Notice } from './Notice.tsx'
import { useLinkTo } from './useLinkTo.ts'
import { useLoad } from './useLoad.ts'

type KindText = { readonly kind: string; readonly meaning: string; readonly path: string }

export const KIND_TEXT: Readonly<Record<NeedKind, KindText>> = {
  Unidentified: {
    kind: 'Unidentified folders',
    meaning: 'Folders no album explains. Pick the album, then check how the files land.',
    path: '/needs-you/unidentified',
  },
  Duplicates: {
    kind: 'Duplicates',
    meaning: 'The same recording held more than once. Choose the copy that stays.',
    path: '/needs-you/duplicates',
  },
  Incomplete: {
    kind: 'Incomplete albums',
    meaning: 'Albums with tracks missing. Find the files, or accept the album as it is.',
    path: '/needs-you/incomplete',
  },
  Upgrades: {
    kind: 'Upgrades',
    meaning: 'A better copy is for sale on Qobuz. Buy it, or keep what you have.',
    path: '/needs-you/upgrades',
  },
  Damaged: {
    kind: 'Damaged files',
    meaning: 'Files that no longer play to the end. Replace them, or leave them out.',
    path: '/needs-you/damaged',
  },
}

export function NeedsYou() {
  const counts = useLoad(needsYou.counts, 'counts')
  const link = useLinkTo()
  return (
    <>
      <PageHead trail={[{ label: 'Fonoteca' }]} title="Needs you" />
      <p className={styles.intro}>
        Questions Fonoteca will not answer by guessing. Each waits here until you decide.
      </p>
      {counts.status === 'ready' ? (
        <Stack direction="column" gap={0} className={styles.list}>
          {counts.data.kinds.map(({ kind, count }) => (
            <KindRow
              key={kind}
              kind={KIND_TEXT[kind].kind}
              meaning={KIND_TEXT[kind].meaning}
              count={count}
              {...link(KIND_TEXT[kind].path)}
            />
          ))}
        </Stack>
      ) : (
        <Notice {...(counts.status === 'failed' ? { onRetry: counts.retry } : {})}>
          {counts.status === 'failed'
            ? 'The questions could not be counted.'
            : 'Counting the questions…'}
        </Notice>
      )}
    </>
  )
}
