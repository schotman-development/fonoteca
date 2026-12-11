import { Notice } from '../../albums/Notice.tsx'
import { SettingsPage } from './SettingsPage.tsx'

/** A settings page the server has nothing to back yet, so it says so instead of offering controls. */
export function NotOfferedScreen({
  path,
  title,
  text,
}: {
  readonly path: string
  readonly title: string
  readonly text: string
}) {
  return (
    <SettingsPage path={path} title={title}>
      <Notice title="Nothing to set here yet" text={text} />
    </SettingsPage>
  )
}
