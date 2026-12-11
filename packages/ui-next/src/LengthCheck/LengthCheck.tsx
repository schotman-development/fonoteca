import { Button } from '../Button/index.ts'
import { Choice } from '../Choice/index.ts'
import styles from './LengthCheck.module.css'

export type LengthAnswer = 'keep' | 'leave-out'

export type LengthCheckProps = {
  /** Names the radio group; unique on the page. */
  readonly name: string
  /** For example "runs 6:59, album 5:07". */
  readonly message: string
  /** For example "Track 3": the answer that files the song at its place. */
  readonly keepLabel: string
  readonly answer: LengthAnswer
  readonly onAnswer: (answer: LengthAnswer) => void
  /** Plays the file so a person can judge; leave out where it cannot be played. */
  readonly onPlay?: () => void
}

/** What to do with a file whose length is not its track's: hear it, then keep it or leave it out. */
export function LengthCheck({
  name,
  message,
  keepLabel,
  answer,
  onAnswer,
  onPlay,
}: LengthCheckProps) {
  return (
    <fieldset className={styles.root}>
      <legend className={styles.legend}>Length does not fit</legend>
      {onPlay ? (
        <Button variant="ghost" size="sm" icon="play" aria-label="Play the file" onClick={onPlay} />
      ) : null}
      <span className={styles.message}>
        <span className={styles.dot} aria-hidden="true" />
        {message}
      </span>
      <Choice
        name={name}
        value="keep"
        checked={answer === 'keep'}
        onChange={() => onAnswer('keep')}
      >
        {keepLabel}
      </Choice>
      <Choice
        name={name}
        value="leave-out"
        checked={answer === 'leave-out'}
        onChange={() => onAnswer('leave-out')}
      >
        Leave it out
      </Choice>
    </fieldset>
  )
}
