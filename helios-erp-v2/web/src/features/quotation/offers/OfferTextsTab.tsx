import { useState } from 'react'
import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import { Field, FieldError, TabBar, TabButton, Textarea } from '../../../components/ui'
import { sanitizeRichText } from '../../../lib/richText'
import { offerLimits } from './offerApi'
import type { HeadDraft } from './offerDrafts'
import { OfferSaveForm, type OfferSaving } from './OfferSaveForm'
import { TextBlockPicker } from './TextBlockPicker'

// Reiter «Textinhalte» (Quotation.resolved.xml:2004-2031): sieben formatierte Texte und die
// internen Notizen. Die Texte gehören zum Kopf und werden mit «Speichern» geschrieben; sie stehen
// in der Sprache der Offerte (Entwurf Offerte 3.2, F-19).

type RichKey = 'introText' | 'ourServicesText' | 'yourServicesText' | 'specialText' | 'remarksText' | 'closingText' | 'freightText'
type TextTab = RichKey | 'internalNotes'

/** Reihenfolge und Beschriftung wie im Original. */
const richTabs: { key: RichKey; label: string }[] = [
  { key: 'introText', label: 'Einleitung' },
  { key: 'ourServicesText', label: 'Unsere Leistungen' },
  { key: 'yourServicesText', label: 'Ihre Leistungen' },
  { key: 'specialText', label: 'Spezielles' },
  { key: 'remarksText', label: 'Bemerkungen' },
  { key: 'closingText', label: 'Abschluss' },
  { key: 'freightText', label: 'Transportgut' },
]

interface Props {
  draft: HeadDraft
  set: <K extends keyof HeadDraft>(key: K, value: HeadDraft[K]) => void
  disabled: boolean
  fieldError: (key: string) => string | undefined
  /** Enter in einem einzeiligen Feld speichert (in den internen Notizen ist Enter ein Zeilenumbruch). */
  saving: OfferSaving
}

export function OfferTextsTab({ draft, set, disabled, fieldError, saving }: Props) {
  const [tab, setTab] = useState<TextTab>('introText')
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
              language={draft.language}
              departmentId={draft.departmentId === '' ? null : draft.departmentId}
              disabled={disabled}
              fieldName={current.label}
              // Bis zum Einfügen an der Schreibmarke (V-10) wird der Textblock angehängt.
              onPick={(text) => set(current.key, sanitizeRichText(draft[current.key] + text))}
            />
          </div>
          <RichTextEditor
            key={current.key}
            id={`offer-${current.key}`}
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
        <Field label="Interne Notizen" htmlFor="offer-internalNotes" layout="stacked" error={fieldError('internalNotes')} className="max-w-5xl pt-3">
          <Textarea
            id="offer-internalNotes"
            className="min-h-80"
            maxLength={offerLimits.internalNotes}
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
