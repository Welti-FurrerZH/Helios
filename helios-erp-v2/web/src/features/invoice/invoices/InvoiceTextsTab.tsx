import { RichTextEditor } from '../../../components/richtext/RichTextEditor'
import { FieldError, Label } from '../../../components/ui'
import { sanitizeRichText } from '../../../lib/richText'
import { TextBlockPicker } from '../../quotation/offers/TextBlockPicker'

// Reiter «Kopf-/Fussbereich» (Original `tbpHeaderAndFooter`, XI:1383-1390): «Kopfbereich» oben,
// «Fussbereich» darunter, je als formatierter Text (`docs/druck/formatierte-texte.md`). Der Kopftext
// steht im Druck über den Positionen, der Fusstext darunter (Entwurf 5.7). Textblöcke lassen sich wie
// in der Offerte anhängen.

interface Props {
  headerText: string
  footerText: string
  language: string
  departmentId: string | null
  disabled: boolean
  onChange: (patch: { headerText?: string; footerText?: string }) => void
  fieldError: (key: string) => string | undefined
}

export function InvoiceTextsTab({ headerText, footerText, language, departmentId, disabled, onChange, fieldError }: Props) {
  const part = (key: 'headerText' | 'footerText', label: string, value: string) => (
    <section aria-label={label} className="min-w-0">
      <div className="mb-1.5 flex flex-wrap items-center justify-between gap-2">
        <Label htmlFor={`invoice-${key}`} strong>
          {label}
        </Label>
        <TextBlockPicker
          language={language}
          departmentId={departmentId}
          disabled={disabled}
          fieldName={label}
          onPick={(text) => onChange({ [key]: sanitizeRichText(value + text) })}
        />
      </div>
      <RichTextEditor
        id={`invoice-${key}`}
        ariaLabel={label}
        value={value}
        disabled={disabled}
        minHeightPx={200}
        invalid={fieldError(key) !== undefined}
        onChange={(next) => onChange({ [key]: next })}
      />
      {fieldError(key) && <FieldError>{fieldError(key)}</FieldError>}
    </section>
  )

  return (
    <div className="flex max-w-5xl flex-col gap-5">
      {part('headerText', 'Kopfbereich', headerText)}
      {part('footerText', 'Fussbereich', footerText)}
    </div>
  )
}
