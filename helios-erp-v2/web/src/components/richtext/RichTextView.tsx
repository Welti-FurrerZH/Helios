import { type JSX, useMemo } from 'react'
import { richTextContentClass, sanitizeRichText } from '../../lib/richText'

/**
 * Zeigt formatierten Text an. Der einzige Ort, an dem HTML aus Daten ausgegeben wird: Der Wert
 * läuft immer zuerst durch die Prüfung, die nur die erlaubten Marken und maskierten Text
 * neu schreibt.
 */
export function RichTextView(props: { value: string; className?: string }): JSX.Element {
  const html = useMemo(() => sanitizeRichText(props.value), [props.value])
  return (
    <div
      className={props.className ? `${richTextContentClass} ${props.className}` : richTextContentClass}
      dangerouslySetInnerHTML={{ __html: html }}
    />
  )
}
