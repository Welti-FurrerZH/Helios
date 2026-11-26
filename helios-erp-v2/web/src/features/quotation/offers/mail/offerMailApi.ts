import { api } from '../../../../lib/api'
import { offersQueryKey } from '../offerApi'

// Mail und Nachfassen der Offerte (Paket 5; Entwurf Offerte 5.8, 5.9 und 8.5). Routen unter
// `api/v1/quotation/offers` (`OfferMailController`).

/** Entwurf der Offert-Mail für den Dialog «Mailen». */
export interface OfferMailDraft {
  offerId: string
  templateId: string
  templateName: string
  /** Vorgeschlagene Empfänger: E-Mail der Kontaktperson, sonst der Kundenadresse. */
  to: string[]
  subject: string
  /** Formatierter Text (`docs/druck/formatierte-texte.md`) mit ersetzten Platzhaltern. */
  body: string
  /** `shared`: Vorgabe-Absender des Servers, Antwort an den Sachbearbeiter; `clerk`: Absender ist der Sachbearbeiter. */
  senderMode: 'shared' | 'clerk'
  /** Absender, wenn er feststeht; leer = Vorgabe-Absender des Servers. */
  from: string
  replyTo: string | null
  attachmentFileName: string
  /** Die Druckvorlage nennt einen Vertrag; er kann als zweites PDF beiliegen (wie im Druck). */
  canAttachContract: boolean
  /** Dateiname des Vertrags; fehlt oder `null` ohne Vertrag. */
  contractFileName?: string | null
  /** Platzhalter ohne Wert oder unbekannt; sie stehen im Text und müssen vor dem Senden weg. */
  unresolved: string[]
  /** Platzhalter, die durch Formatierung zerrissen sind. */
  split: string[]
  warnings: string[]
}

export interface SendOfferMailInput {
  templateId: string
  to: string[]
  subject: string
  body: string
  /** Den Vertrag der Vorlage als zweites PDF anhängen. */
  attachContract: boolean
}

export interface OfferMailSent {
  recipientCount: number
  attachmentFileName: string
  /** Dateiname des Vertrags als zweiter Anhang; fehlt oder `null` ohne Vertrag. */
  contractFileName?: string | null
  /** Marken der Druckvorlage (und des Vertrags), die im PDF nicht ersetzt werden konnten. */
  unresolved: string[]
  warnings: string[]
}

export type OfferFollowUpStatus = 'pending' | 'sent' | 'failed'

/** Ein Eintrag im Protokoll des Nachfassens. */
export interface OfferFollowUp {
  id: string
  sourceOfferId: string
  sourceNumber: string
  copyOfferId: string
  copyNumber: string
  /** «JJJJ-MM-TT». */
  runDate: string
  discountPercent: number
  status: OfferFollowUpStatus
  attempts: number
  lastAttemptAt: string | null
  sentAt: string | null
  lastError: string
  recipient: string
  subject: string
  hasAttachment: boolean
  warnings: string
  createdAt: string
  createdBy: string
  canRetry: boolean
}

/** Die Einstellungen des Nachfassens (Register C-042, C-043). */
export interface OfferFollowUpSettings {
  isEnabled: boolean
  /** «HH:mm». */
  windowFrom: string
  windowTo: string
  intervalMinutes: number
  maxAttempts: number
  /** «JJJJ-MM-TT». */
  createdAfter: string
  attachPdf: boolean
  includeFlatRateOffers: boolean
  senderMode: 'shared' | 'clerk'
  /** Lauf von Hand erlaubt (Administrator). */
  canRun: boolean
}

export interface OfferFollowUpOverview {
  settings: OfferFollowUpSettings
  items: OfferFollowUp[]
}

export type OfferFollowUpOutcome =
  | 'planned'
  | 'followedUp'
  | 'sendFailed'
  | 'skipped'
  | 'failed'
  | 'retried'
  | 'retryFailed'
  | 'retryPlanned'

export interface OfferFollowUpRunItem {
  offerId: string
  number: string
  outcome: OfferFollowUpOutcome
  /** Bei `skipped` der Grund, z. B. `noRecipientEmail`. */
  reason: string
  message: string
  copyOfferId: string | null
  copyNumber: string | null
  discountPercent: number | null
  recipient: string | null
  followUpId: string | null
}

export interface OfferFollowUpRun {
  today: string
  dryRun: boolean
  isWorkday: boolean
  candidateCount: number
  notYetDueCount: number
  items: OfferFollowUpRunItem[]
}

export const offerMailKeys = {
  draft: (offerId: string, templateId: string) => [...offersQueryKey, 'mail', offerId, templateId] as const,
  followUps: (offerId: string) => [...offersQueryKey, 'follow-ups', offerId] as const,
}

const base = '/quotation/offers'

export const offerMailApi = {
  prepare: (offerId: string, templateId: string) =>
    api<OfferMailDraft>(`${base}/${encodeURIComponent(offerId)}/mail?templateId=${encodeURIComponent(templateId)}`),
  send: (offerId: string, input: SendOfferMailInput) =>
    api<OfferMailSent>(`${base}/${encodeURIComponent(offerId)}/mail`, { method: 'POST', body: input }),
  followUps: (offerId: string) => api<OfferFollowUpOverview>(`${base}/follow-ups?offerId=${encodeURIComponent(offerId)}`),
  retry: (followUpId: string) => api<OfferFollowUp>(`${base}/follow-ups/${encodeURIComponent(followUpId)}/retry`, { method: 'POST' }),
  run: (dryRun: boolean) => api<OfferFollowUpRun>(`${base}/follow-up/run?dryRun=${dryRun ? 'true' : 'false'}`, { method: 'POST' }),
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

/** Platzhalter als Text: `[[Name]]`. */
export const tokenOf = (name: string) => `[[${name}]]`

/** Zeitpunkt als «TT.MM.JJJJ HH:mm» in der Zeit des Browsers. */
export function formatDateTime(value: string | null): string {
  if (value === null || value === '') {
    return ''
  }
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    return value
  }
  const pad = (number: number) => String(number).padStart(2, '0')
  return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()} ${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** Prozentsatz ohne überflüssige Nullen: «5», «2.5». */
export const formatPercent = (value: number) => `${Number(value.toFixed(2))} %`

export const followUpStatusLabels: Record<OfferFollowUpStatus, string> = {
  pending: 'offen',
  sent: 'gesendet',
  failed: 'aufgegeben',
}

export const followUpOutcomeLabels: Record<OfferFollowUpOutcome, string> = {
  planned: 'würde nachgefasst',
  followedUp: 'nachgefasst',
  sendFailed: 'Versand offen',
  skipped: 'übergangen',
  failed: 'gescheitert',
  retried: 'erneut gesendet',
  retryFailed: 'erneut gescheitert',
  retryPlanned: 'würde erneut gesendet',
}
