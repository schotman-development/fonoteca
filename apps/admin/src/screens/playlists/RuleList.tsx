import {
  Button,
  FieldSelect,
  LabelledSelect,
  OperatorSelect,
  RuleRow,
  ValueInput,
} from '@fonoteca/ui-next'
import { useState } from 'react'

import { artists } from '../../api/artists.ts'
import type { SmartCondition, SmartField, SmartRules } from '../../api/playlists.ts'
import { ChipPicker } from './ChipPicker.tsx'
import styles from './SmartPlaylist.module.css'
import {
  conditionFor,
  LIMITS,
  ORDERS,
  operatorLabel,
  removeAt,
  replaceAt,
  takesSeveral,
} from './smartEdit.ts'

const ARTIST_SUGGESTIONS = 8
const NO_LIMIT = 'none'

/** Artist ids stand in the rules; the chips show names, so the editor keeps the pairs it has met. */
export type ArtistNames = {
  readonly names: ReadonlyMap<string, string>
  readonly remember: (id: string, name: string) => void
}

export type RuleListProps = {
  readonly rules: SmartRules
  readonly fields: readonly SmartField[]
  readonly artistNames: ArtistNames
  readonly onChange: (next: SmartRules) => void
}

/** The top-level conditions of the rules, then the order and the limit. */
export function RuleList({ rules, fields, artistNames, onChange }: RuleListProps) {
  const { conditions } = rules.where
  const setConditions = (next: readonly SmartCondition[]) =>
    onChange({ ...rules, where: { ...rules.where, conditions: next } })
  const fieldOf = (id: string) => fields.find((field) => field.id === id)
  const first = fields[0]

  return (
    <div className={styles.editor}>
      {conditions.map((condition, index) => {
        const field = fieldOf(condition.field)
        return (
          <RuleRow
            // biome-ignore lint/suspicious/noArrayIndexKey: a rule has no identity apart from its place.
            key={index}
            ruleName={`${field?.label ?? condition.field} ${operatorLabel(condition.operator)} ${condition.values.join(', ')}`}
            field={
              <FieldSelect
                aria-label="Field"
                value={condition.field}
                onChange={(event) => {
                  const next = fieldOf(event.target.value)
                  if (next) setConditions(replaceAt(conditions, index, conditionFor(next)))
                }}
              >
                {fields.map((each) => (
                  <option key={each.id} value={each.id}>
                    {each.label}
                  </option>
                ))}
              </FieldSelect>
            }
            operator={
              <OperatorSelect
                aria-label="Operator"
                value={condition.operator}
                onChange={(event) =>
                  setConditions(
                    replaceAt(conditions, index, {
                      ...condition,
                      operator: event.target.value,
                      values:
                        takesSeveral(event.target.value) === takesSeveral(condition.operator)
                          ? condition.values
                          : condition.values.slice(0, 1),
                    }),
                  )
                }
              >
                {(field?.operators ?? [condition.operator]).map((operator) => (
                  <option key={operator} value={operator}>
                    {operatorLabel(operator)}
                  </option>
                ))}
              </OperatorSelect>
            }
            value={
              <ValueControl
                condition={condition}
                {...(field ? { field } : {})}
                artistNames={artistNames}
                onChange={(next) => setConditions(replaceAt(conditions, index, next))}
              />
            }
            onRemove={() => setConditions(removeAt(conditions, index))}
          />
        )
      })}
      <div className={styles.options}>
        <Button
          variant="ghost"
          size="sm"
          icon="plus"
          {...(first
            ? { onClick: () => setConditions([...conditions, conditionFor(first)]) }
            : { disabled: true })}
        >
          Add rule
        </Button>
        <span className={styles.spacer} />
        <LabelledSelect
          label="Order"
          value={rules.order}
          onChange={(event) => onChange({ ...rules, order: event.target.value })}
        >
          {ORDERS.map((order) => (
            <option key={order.value} value={order.value}>
              {order.label}
            </option>
          ))}
        </LabelledSelect>
        <LabelledSelect
          label="Limit"
          value={rules.limit === null ? NO_LIMIT : String(rules.limit)}
          onChange={(event) =>
            onChange({
              ...rules,
              limit: event.target.value === NO_LIMIT ? null : Number(event.target.value),
            })
          }
        >
          <option value={NO_LIMIT}>None</option>
          {limitsWith(rules.limit).map((limit) => (
            <option key={limit} value={limit}>
              {limit}
            </option>
          ))}
        </LabelledSelect>
      </div>
    </div>
  )
}

/** A limit a file states that the list does not offer still shows, or the select would lie. */
const limitsWith = (current: number | null) =>
  current === null || LIMITS.includes(current) ? LIMITS : [...LIMITS, current].sort((a, b) => a - b)

function ValueControl({
  condition,
  field,
  artistNames,
  onChange,
}: {
  readonly condition: SmartCondition
  readonly field?: SmartField
  readonly artistNames: ArtistNames
  readonly onChange: (next: SmartCondition) => void
}) {
  const [suggested, setSuggested] = useState<readonly string[]>([])
  const label = field?.label ?? condition.field

  if (takesSeveral(condition.operator) && field?.kind === 'Artists') {
    const shown = (id: string) => artistNames.names.get(id) ?? id
    const idOf = (name: string) =>
      condition.values.find((id) => shown(id) === name) ??
      [...artistNames.names].find(([, known]) => known === name)?.[0]
    return (
      <ChipPicker
        label={label}
        placeholder="Add artist"
        chosen={condition.values.map(shown)}
        options={suggested}
        onType={(text) => {
          if (text.trim().length < 2) return
          void artists
            .list({ q: text.trim(), show: '', sort: '', offset: 0, count: ARTIST_SUGGESTIONS })
            .then((page) => {
              for (const { artist } of page.items) artistNames.remember(artist.id, artist.name)
              setSuggested(page.items.map(({ artist }) => artist.name))
            })
            .catch(() => setSuggested([]))
        }}
        onAdd={(name) => {
          const id = idOf(name)
          if (id !== undefined) onChange({ ...condition, values: [...condition.values, id] })
        }}
        onRemove={(name) => {
          const id = idOf(name)
          onChange({ ...condition, values: condition.values.filter((value) => value !== id) })
        }}
      />
    )
  }

  if (takesSeveral(condition.operator)) {
    return (
      <ChipPicker
        label={label}
        placeholder={`Add ${label.toLowerCase()}`}
        chosen={condition.values}
        options={(field?.choices ?? []).filter((choice) => !condition.values.includes(choice))}
        onAdd={(choice) => onChange({ ...condition, values: [...condition.values, choice] })}
        onRemove={(choice) =>
          onChange({ ...condition, values: condition.values.filter((value) => value !== choice) })
        }
      />
    )
  }

  const numeric = field?.kind === 'Number' || field?.kind === 'Days'
  return (
    <ValueInput
      aria-label={label}
      type={numeric ? 'number' : 'text'}
      min={numeric ? 0 : undefined}
      value={condition.values[0] ?? ''}
      onChange={(event) => onChange({ ...condition, values: [event.target.value] })}
    />
  )
}
