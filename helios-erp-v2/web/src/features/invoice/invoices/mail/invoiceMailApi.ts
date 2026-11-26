import { api } from '../../../../lib/api'

// Mail der Rechnung (Entwurf Rechnung 5.8). Routen unter `api/v1/invoice/invoices`
// (`InvoicePrintController`): `GET {id}/mail-proposal`, `POST {id}/mail`.

/** Vorschlag der Mail für den Dialog «Mailen». */
export interface InvoiceMailProposal {
  invoiceId: string
  /** Druckvorlage, deren Mailtext vorgeschlagen ist (die gewählte, sonst die Vorgabe des Bereichs); `null`, wenn es keine gibt. */
  templateId: string | null
  templateName: string
  /** Vorgeschlagene Empfänger: E-Mail des Kontakts, sonst der Rechnungsadresse. */
  to: string[]
  /** «Rechnung {Nr}» in der Sprache der Rechnung. */
  subject: string
  /** Formatierter Text (`docs/druck/formatierte-texte.md`) mit ersetzten Marken. */
  body: string
  /** `shared`: Vorgabe-Absender des Servers, Antwort an den Sachbearbeiter; `clerk`: Absender ist der Sachbearbeiter. */
  senderMode: 'shared' | 'clerk'
  /** Absender, wenn er feststeht; leer = Vorgabe-Absender des Servers. */
  from: string
  replyTo: string | null
  /** Dateiname des PDF-Anhangs, z. B. «Rechnung-1256965.pdf». */
  attachmentFileName: string
  /** Marken ohne Wert oder unbekannt; sie stehen im Text und müssen vor dem Senden weg. */
  unresolved: string[]
  /** Marken, die durch Formatierung zerrissen sind. */
  split: string[]
  warnings: string[]
}

export interface SendInvoiceMailInput {
  templateId: string | null
  to: string[]
  subject: string
  body: string
}

export interface InvoiceMailSent {
  recipientCount: number
  attachmentFileName: string
  warnings: string[]
}

export const invoiceMailKeys = {
  proposal: (invoiceId: string, templateId: string) => ['invoice', 'invoices', invoiceId, 'mail-proposal', templateId] as const,
}

const base = '/invoice/invoices'

export const invoiceMailApi = {
  proposal: (invoiceId: string, templateId: string) =>
    api<InvoiceMailProposal>(
      `${base}/${encodeURIComponent(invoiceId)}/mail-proposal${templateId !== '' ? `?templateId=${encodeURIComponent(templateId)}` : ''}`,
    ),
  send: (invoiceId: string, input: SendInvoiceMailInput) =>
    api<InvoiceMailSent>(`${base}/${encodeURIComponent(invoiceId)}/mail`, { method: 'POST', body: input }),
}

/** Empfänger aus der Eingabe: getrennt durch Komma, Strichpunkt oder Zeilenumbruch, ohne Doppel. */
export function parseRecipients(text: string): string[] {
  const seen = new Set<string>()
  const result: string[] = []
  for (const part of text.split(/[,;\n]/)) {
    const address = part.trim()
    if (address !== '' && !seen.has(address.toLowerCase())) {
      seen.add(address.toLowerCase())
      result.push(address)
    }
  }
  return result
}

/** Marke als Text: `[[Name]]`. */
export const tokenOf = (name: string) => `[[${name}]]`

/** Marken `[[Name]]` in einem Text (beim formatierten Text im sichtbaren Text, auch wenn Formatierung sie zerreisst). */
export function placeholdersIn(text: string): string[] {
  const plain = text.replace(/<[^>]*>/g, '')
  return [...new Set([...plain.matchAll(/\[\[([\p{L}\p{Nd}_]+)\]\]/gu)].map((match) => match[1] ?? ''))].filter((name) => name !== '')
}
