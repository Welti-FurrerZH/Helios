import { RichTextEditor } from '../../../../components/richtext/RichTextEditor'
import { Field, FieldError, Label, Section, Textarea } from '../../../../components/ui'
import { orderLimits } from '../orderApi'
import type { TaskDraft } from '../orderDrafts'

// Reiter «Transportgut/Volumen» und «weitere Angaben» der gewählten Etappe
// (Order.resolved.xml:2330-2387). Transportgut und Beschreibung sind formatierter Text (Entwurf
// 3.12), die übrigen Felder reiner Text. Gespeichert wird mit «Speichern» der Maske.

interface Props {
  draft: TaskDraft
  set: <K extends keyof TaskDraft>(key: K, value: TaskDraft[K]) => void
  disabled: boolean
  fieldError: (key: string) => string | undefined
}

const id = (key: string) => `order-task-${key}`

type PlainKey = 'volume' | 'dispoRemarks' | 'heavyItems' | 'auxiliaryMaterial' | 'assembly' | 'packing' | 'instructions'

function PlainField({ field, label, rows, draft, set, disabled, fieldError }: Props & { field: PlainKey; label: string; rows: number }) {
  return (
    <Field label={label} htmlFor={id(field)} layout="stacked" error={fieldError(field)}>
      <Textarea id={id(field)} rows={rows} maxLength={orderLimits.taskText} disabled={disabled} value={draft[field]} onChange={(event) => set(field, event.target.value)} />
    </Field>
  )
}

/** «Transportgut/Volumen»: links Transportgut (formatiert), rechts Volumen. */
export function TaskFreightTab(props: Props) {
  const { draft, set, disabled, fieldError } = props
  return (
    <div className="@container">
      <div className="grid gap-x-6 gap-y-4 @[44rem]:grid-cols-2">
        <Section title="Transportgut">
          <RichTextEditor
            id={id('freight')}
            ariaLabel="Transportgut"
            value={draft.freight}
            disabled={disabled}
            minHeightPx={220}
            invalid={fieldError('freight') !== undefined}
            onChange={(value) => set('freight', value)}
          />
          {fieldError('freight') && <FieldError>{fieldError('freight')}</FieldError>}
        </Section>
        <Section title="Volumen">
          <Label htmlFor={id('volume')} srOnly>
            Volumen
          </Label>
          <Textarea id={id('volume')} className="min-h-56" maxLength={orderLimits.taskText} disabled={disabled} value={draft.volume} onChange={(event) => set('volume', event.target.value)} />
          {fieldError('volume') && <FieldError>{fieldError('volume')}</FieldError>}
        </Section>
      </div>
    </div>
  )
}

/** «weitere Angaben»: links Beschreibung (formatiert) und Dispo Bemerkungen, rechts die Angaben für die Ausführung. */
export function TaskMoreTab(props: Props) {
  const { draft, set, disabled, fieldError } = props
  return (
    <div className="@container">
      <div className="grid gap-x-6 gap-y-3 @[44rem]:grid-cols-2">
        <div className="flex min-w-0 flex-col gap-3">
          <div>
            <Label htmlFor={id('description')} stacked>
              Beschreibung
            </Label>
            <RichTextEditor
              id={id('description')}
              ariaLabel="Beschreibung"
              value={draft.description}
              disabled={disabled}
              minHeightPx={200}
              invalid={fieldError('description') !== undefined}
              onChange={(value) => set('description', value)}
            />
            {fieldError('description') && <FieldError>{fieldError('description')}</FieldError>}
          </div>
          <PlainField {...props} field="dispoRemarks" label="Dispo Bemerkungen" rows={4} />
        </div>
        <div className="flex min-w-0 flex-col gap-3">
          <PlainField {...props} field="heavyItems" label="Schwercolis" rows={2} />
          <PlainField {...props} field="auxiliaryMaterial" label="Hilfsmaterial" rows={2} />
          <PlainField {...props} field="assembly" label="De.-/Montagen" rows={2} />
          <PlainField {...props} field="packing" label="Verpackung von" rows={2} />
          <PlainField {...props} field="instructions" label="Instruktionen" rows={2} />
        </div>
      </div>
    </div>
  )
}
