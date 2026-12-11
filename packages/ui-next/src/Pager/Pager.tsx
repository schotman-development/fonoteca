import { Button } from '../Button/index.ts'
import styles from './Pager.module.css'

export type PagerProps = {
  /** From 1, among the questions still open. */
  readonly position: number
  readonly total: number
  /** Leave out at the first question: the button is then disabled. */
  readonly onPrevious?: () => void
  readonly onNext?: () => void
}

/** "1 of 14" with the two buttons that walk a queue. */
export function Pager({ position, total, onPrevious, onNext }: PagerProps) {
  return (
    <div className={styles.root}>
      <span className={styles.position}>
        {position} of {total}
      </span>
      <Button
        variant="ghost"
        size="sm"
        icon="chevron-left"
        aria-label="Previous question"
        disabled={!onPrevious}
        {...(onPrevious ? { onClick: onPrevious } : {})}
      />
      <Button
        variant="ghost"
        size="sm"
        icon="chevron-right"
        aria-label="Next question"
        disabled={!onNext}
        {...(onNext ? { onClick: onNext } : {})}
      />
    </div>
  )
}
