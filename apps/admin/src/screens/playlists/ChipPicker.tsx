import { ValueInput } from '@fonoteca/ui-next'
import { useId, useState } from 'react'

export type ChipPickerProps = {
  readonly label: string
  readonly placeholder: string
  /** What the chips say; the caller maps a label back to its value. */
  readonly chosen: readonly string[]
  /** What may be added, offered as the person types. */
  readonly options: readonly string[]
  /** Called as the person types, for a source that asks the server. */
  readonly onType?: (text: string) => void
  readonly onAdd: (option: string) => void
  readonly onRemove: (label: string) => void
}

const pickedFromList = (event: Event) =>
  !(event instanceof InputEvent) || event.inputType === 'insertReplacementText'

/** Chips of the values chosen, and a field that adds one of `options` by Enter or by picking it. */
export function ChipPicker({
  label,
  placeholder,
  chosen,
  options,
  onType,
  onAdd,
  onRemove,
}: ChipPickerProps) {
  const listId = useId()
  const [text, setText] = useState('')

  const offer = (typed: string) =>
    options.find((option) => option.toLowerCase() === typed.toLowerCase())

  const add = (typed: string) => {
    const option = offer(typed.trim())
    if (option === undefined || chosen.includes(option)) return false
    onAdd(option)
    setText('')
    return true
  }

  return (
    <>
      <ValueInput
        aria-label={label}
        placeholder={placeholder}
        list={listId}
        values={chosen}
        onRemoveValue={onRemove}
        value={text}
        onChange={(event) => {
          const typed = event.target.value
          setText(typed)
          onType?.(typed)
          // Typing "Jazz" on the way to "Jazz Fusion" must not add; only picking from the list does.
          if (pickedFromList(event.nativeEvent)) add(typed)
        }}
        onKeyDown={(event) => {
          if (event.key !== 'Enter') return
          event.preventDefault()
          add(text)
        }}
      />
      <datalist id={listId}>
        {options.map((option) => (
          <option key={option} value={option} />
        ))}
      </datalist>
    </>
  )
}
