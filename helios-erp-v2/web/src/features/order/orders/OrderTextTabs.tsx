import { useState } from 'react'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import { Field, FieldError, TabBar, TabButton, Textarea } from '../../../components/ui'
import { sanitizeRichText } from '../../../lib/richText'
import { OfferSaveForm, type OfferSaving } from '../../quotation/offers/OfferSaveForm'
import { TextBlockPicker } from '../../quotation/offers/TextBlockPicker'
import { orderLimits } from './orderApi'
import type { HeadDraft } from './orderDrafts'

// Reiter «Textinhalte» (Order.resolved.xml:2439-2466): sieben formatierte Texte und die internen
// Notizen (reiner Text, Entwurf 3.12). Die Texte gehören zum Kopf und werden mit «Speichern»
// geschrieben; sie stehen in der Sprache des Auftrags. «Textblock einfügen» wie in der Offerte.

type RichKey = 'textIntroduction' | 'textOurServices' | 'textYourServices' | 'textSpecial' | 'textRemarks' | 'textClosing' | 'textFreight'
type TextTab = RichKey | 'internalNotes'

/** Reihenfolge und Beschriftung wie im Original. */
const richTabs: { key: RichKey; label: string }[] = [
  { key: 'textIntroduction', label: 'Einleitung' },
  { key: 'textOurServices', label: 'Unsere Leistungen' },
  { key: 'textYourServices', label: 'Ihre Leistungen' },
  { key: 'textSpecial', label: 'Spezielles' },
  { key: 'textRemarks', label: 'Bemerkungen' },
  { key: 'textClosing', label: 'Abschluss' },
  { key: 'textFreight', label: 'Transportgut' },
]

interface Props {
  draft: HeadDraft
  set: <K extends keyof HeadDraft>(key: K, value: HeadDraft[K]) => void
  language: string
  departmentId: string
  disabled: boolean
  fieldError: (key: string) => string | undefined
  /** Enter in einem einzeiligen Feld speichert (in den internen Notizen ist Enter ein Zeilenumbruch). */
  saving: OfferSaving
}

export function OrderTextTabs({ draft, set, language, departmentId, disabled, fieldError, saving }: Props) {
  const [tab, setTab] = useState<TextTab>('textIntroduction')
  const current = richTabs.find((entry) => entry.key === tab)

  return (
    <div className="flex min-h-0 flex-col">
      <TabBar>
        {richTabs.map((entry) => (
          <TabButton key={entry.key} current={tab} tab={entry.key} onSelect={setTab}>
            {entry.label}
          </TabButton>
        ))}
        <TabButton current={tab} tab="internalNotes" onSelect={setTab}>
          Interne Notizen
        </TabButton>
      </TabBar>
      {current !== undefined ? (
        <div className="max-w-5xl pt-3">
          <div className="mb-2 flex">
            <TextBlockPicker
              language={language}
              departmentId={departmentId === '' ? null : departmentId}
              disabled={disabled}
              fieldName={current.label}
              // Bis zum Einfügen an der Schreibmarke (V-10) wird der Textblock angehängt.
              onPick={(text) => set(current.key, sanitizeRichText(draft[current.key] + text))}
            />
          </div>
          <RichTextEditor
            key={current.key}
            id={`order-${current.key}`}
            ariaLabel={current.label}
            value={draft[current.key]}
            disabled={disabled}
            minHeightPx={360}
            invalid={fieldError(current.key) !== undefined}
            onChange={(value) => set(current.key, value)}
          />
          {fieldError(current.key) && <FieldError>{fieldError(current.key)}</FieldError>}
        </div>
      ) : (
        <OfferSaveForm saving={saving} label="Interne Notizen">
          <Field label="Interne Notizen" htmlFor="order-internalNotes" layout="stacked" error={fieldError('internalNotes')} className="max-w-5xl pt-3">
            <Textarea
              id="order-internalNotes"
              className="min-h-80"
              maxLength={orderLimits.internalNotes}
              disabled={disabled}
              value={draft.internalNotes}
              onChange={(event) => set('internalNotes', event.target.value)}
            />
          </Field>
        </OfferSaveForm>
      )}
    </div>
  )
}
