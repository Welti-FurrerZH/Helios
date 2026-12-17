// Reine Regeln der Scanner-App (Paket S6; Entwurf «Scanner-App» 2.3, 4, 8.5): Werte der Server-Aufzählungen, Menü und
// Rechte, Texte der Seiten, Sortierung der Aufträge, Mengen und Kamera-Formate. Ohne React und ohne Netz, damit die
// Tests sie direkt laden (`tests/`).

/** Funktion einer Scanliste (`ScanFunction` des Servers; Zahlen, wie die API sie liefert). */
export const scanFunctions = {
  addSerials: 1,
  storeIn: 2,
  dispose: 3,
  transferOut: 4,
  transferIn: 5,
  orderIssue: 6,
  orderReceipt: 7,
} as const
export type ScanFunction = (typeof scanFunctions)[keyof typeof scanFunctions]

/** Funktionen ohne Auftrag mit Scanliste (Einlagern, Entsorgen, Umlagern; «Hinzufügen» hat eine eigene Seite). */
export type FreeFunction = typeof scanFunctions.storeIn | typeof scanFunctions.dispose | typeof scanFunctions.transferOut | typeof scanFunctions.transferIn

/** Antwort auf einen Scan (`ScanVerdict`). */
export const scanVerdicts = {
  added: 1,
  quantityRequired: 2,
  confirmationRequired: 3,
  targetSet: 4,
  itemSelected: 5,
  duplicate: 6,
  rejected: 7,
} as const
export type ScanVerdict = (typeof scanVerdicts)[keyof typeof scanVerdicts]

/** Verlangte Bestätigung (`ScanConfirmation`). */
export const scanConfirmations = { none: 0, overbooking: 1, foreignItem: 2 } as const
export type ScanConfirmation = (typeof scanConfirmations)[keyof typeof scanConfirmations]

/** Stand eines Artikels in der Liste (`OrderLineState`): Farbe der Zeile (WR-S32, WR-S37). */
export const orderLineStates = { open: 1, complete: 2, over: 3, foreign: 4, committed: 5 } as const
export type OrderLineState = (typeof orderLineStates)[keyof typeof orderLineStates]

/** Richtung einer Etappe (`WmsDirection`): Reiter «Auslagern» bzw. «Einlagern» der Auftragsliste. */
export const directions = { issue: 1, receipt: 2 } as const
export type Direction = (typeof directions)[keyof typeof directions]

/** Name der Richtung in der Abfrage (`orders?direction=issue`, Entwurf 5.3). */
export const directionParam = (direction: Direction): string => (direction === directions.issue ? 'issue' : 'receipt')

/** Rechte am Gerät (WR-S06; `WmsScannerPermissions`). */
export const scannerPermissions = {
  view: 'warehouse.wms.scanner.view',
  edit: 'warehouse.wms.scanner.edit',
  delete: 'warehouse.wms.scanner.delete',
} as const

// ---------------------------------------------------------------------------------------------
// Menü (Seitenleiste wie heute, `APP/AppShell.cs`; neu «PIN ändern» vor «Abmelden», Entwurf 5.2). Die Einträge stehen
// im Seitenregister `pages.ts` (Entwurf 6.2); hier nur die Regeln dazu.
// ---------------------------------------------------------------------------------------------

/** Schlüssel einer Seite im Register (z. B. `add`); eine weitere Seite (Teil 5) braucht keinen neuen Typ. */
export type ScannerPageKey = string

export interface ScannerMenuEntry {
  key: ScannerPageKey
  title: string
  permission: string
}

/** Startseite wie heute (`LoginViewModel.cs:113`): «Hinzufügen». */
export const startPageKey: ScannerPageKey = 'add'

/** Nur Einträge, für die das Recht besteht (WR-S06), in der Reihenfolge des Registers. */
export function visibleMenu<T extends ScannerMenuEntry>(permissions: readonly string[], entries: readonly T[]): T[] {
  const granted = new Set(permissions)
  return entries.filter((entry) => granted.has(entry.permission))
}

/** Startseite nach der Anmeldung: «Hinzufügen» wie heute, sonst der erste erlaubte Eintrag. */
export function startPageOf(permissions: readonly string[], entries: readonly ScannerMenuEntry[]): ScannerPageKey | null {
  const visible = visibleMenu(permissions, entries)
  return visible.find((entry) => entry.key === startPageKey)?.key ?? visible[0]?.key ?? null
}

// ---------------------------------------------------------------------------------------------
// Texte der Seiten (Wortlaut des Originals, Entwurf 2.3)
// ---------------------------------------------------------------------------------------------

export interface FreeFunctionTexts {
  /** Hauptknopf der unteren Leiste. */
  complete: string
  /** Rückfrage vor dem Abschluss. */
  completeQuestion: string
  /** Meldung nach dem Abschluss. */
  success: string
  /** Rückfrage vor «Löschen». */
  deleteQuestion: string
  /** Die Funktion verlangt einen gescannten Lagerplatz (WR-S25, WR-S43). */
  needsTarget: boolean
  /** Bild des Artikels beim Aufklappen (Entsorgen, Umlagern Ausgang; WR-S42). */
  showsPicture: boolean
}

export const freeFunctionTexts: Record<FreeFunction, FreeFunctionTexts> = {
  [scanFunctions.storeIn]: {
    complete: 'Einlagern',
    completeQuestion: 'Möchten Sie die aktuellen Artikel wirklich einlagern?',
    success: 'Einlagerung erfolgreich übermittelt',
    deleteQuestion: 'Möchten Sie die aktuelle Einlagerung wirklich löschen?',
    needsTarget: true,
    showsPicture: false,
  },
  [scanFunctions.dispose]: {
    complete: 'Entsorgen',
    completeQuestion: 'Möchten Sie die Entsorgung wirklich bestätigen?',
    success: 'Entsorgung erfolgreich übermittelt',
    deleteQuestion: 'Möchten Sie die aktuelle Entsorgung wirklich löschen?',
    needsTarget: false,
    showsPicture: true,
  },
  [scanFunctions.transferOut]: {
    complete: 'Auslagern',
    completeQuestion: 'Möchten Sie die Auslagerung wirklich bestätigen?',
    success: 'Auslagerung erfolgreich übermittelt',
    deleteQuestion: 'Möchten Sie die aktuelle Auslagerung wirklich löschen?',
    needsTarget: false,
    showsPicture: true,
  },
  [scanFunctions.transferIn]: {
    complete: 'Einlagern',
    completeQuestion: 'Möchten Sie die aktuellen Artikel wirklich einlagern?',
    success: 'Einlagerung erfolgreich übermittelt',
    deleteQuestion: 'Möchten Sie die aktuelle Einlagerung wirklich löschen?',
    needsTarget: true,
    showsPicture: false,
  },
}

export interface OrderTexts {
  tab: string
  complete: string
  success: string
  function: ScanFunction
}

export const orderTexts: Record<Direction, OrderTexts> = {
  [directions.issue]: { tab: 'Auslagern', complete: 'Auslagern', success: 'Auftrag wurde erfolgreich ausgelagert', function: scanFunctions.orderIssue },
  [directions.receipt]: { tab: 'Einlagern', complete: 'Einlagern', success: 'Auftrag wurde erfolgreich eingelagert', function: scanFunctions.orderReceipt },
}

/** Rückfragen des Originals: Titel und Text (`OrderViewModel.cs:124`, `OrderMoveOutViewModel.cs:217-232`, `OrderMoveInViewModel.cs:101`). */
export const questions = {
  accept: { title: 'Annehmen', text: 'Möchten Sie den ausgewählten Auftrag wirklich annehmen?' },
  completeOrder: { title: 'Auftrag abschliessen', text: 'Möchten Sie den aktuellen Auftrag wirklich abschliessen?' },
  cancelOrder: { title: 'Auftrag Abbrechen', text: 'Möchten Sie den aktuellen Auftrag wirklich abbrechen und alle erfassten Daten löschen?' },
  commitBatch: { title: 'Zwischenspeichern', text: 'Möchten Sie diese Buchungen wirklich zwischenspeichern?' },
  addSerials: { title: 'Bestätigen', text: 'Möchten Sie die aktuellen Seriennummern wirklich erfassen?' },
  deleteSerials: { title: 'Bestätigen', text: 'Möchten Sie die aktuellen Seriennummern wirklich löschen?' },
  changeItem: { title: 'Bestätigen', text: 'Ein Wechsel leert die Liste der Seriennummern. Möchten Sie fortfahren?' },
} as const

/** Titel der Rückfrage bei einer verlangten Bestätigung (`OrderMoveOutViewModel.cs:342`, `:361`). */
export function confirmationTitle(confirmation: ScanConfirmation): string {
  return confirmation === scanConfirmations.foreignItem ? 'Artikel Hinzufügen' : 'Warnung'
}

/** Meldung nach einem gelungenen Abschluss (Erfolgstext; Warnungen von Teil 1 als Zeilen). */
export interface CompletionMessage {
  tone: 'success' | 'warning'
  text: string
  lines?: string[]
}

/**
 * Meldung nach einem gebuchten Abschluss: der Erfolgstext der Seite; liefert der Server zur gelungenen Buchung Warnungen
 * von Teil 1 (z. B. «Seriennummer hat kein Fach; der Bestand bleibt unverändert»), stehen sie als Zeilen darunter und die
 * Meldung ist gelb. Abgewiesene Abschlüsse zeigt `useDraftScanner` selbst.
 */
export function completionMessage(successText: string, warnings: readonly { message: string }[]): CompletionMessage {
  const lines = warnings.map((warning) => warning.message.trim()).filter((message) => message.length > 0)
  return lines.length > 0 ? { tone: 'warning', text: successText, lines } : { tone: 'success', text: successText }
}

/** Abweisung eines Scans, solange eine Rückfrage offen ist (Entwurf 8.5, `OrderMoveOutViewModel.cs:302-306`). */
export const answerFirstText = 'Bitte zuerst die Frage beantworten'

/** Netzfehler nach der einen Wiederholung (WR-S50). */
export const noConnectionScanText = 'Keine Verbindung – bitte erneut scannen'
export const noConnectionText = 'Keine Verbindung – bitte erneut versuchen'

// ---------------------------------------------------------------------------------------------
// Fachwahl am Gerät (W6b): «Aus welchem Fach?» bei Mengenartikeln in mehreren Fächern
// ---------------------------------------------------------------------------------------------

/** Ein Fach der Rückfrage mit dem Bestand des Kundenartikels. */
export interface SourceOption {
  locationId: string
  code: string
  quantity: number
}

/** Regel der Rückfrage «Aus welchem Fach?» (Server `ScanSourceChoice.Rule`; kein Fehler). */
export const sourceChoiceRule = 'wms.scanner.source_choice'

/** Titel der Rückfrage. */
export const sourceQuestionTitle = 'Aus welchem Fach?'

/** Text der Rückfrage ohne die Frage selbst (der Server schreibt «A-200 Sockel: Aus welchem Fach?»). */
export function sourceQuestionText(message: string): string {
  const suffix = `: ${sourceQuestionTitle}`
  return message.endsWith(suffix) ? message.slice(0, -suffix.length).trim() : message
}

/** Die Antwort auf einen Scan fragt nach dem Fach (Regel und mindestens ein Fach). */
export function isSourceQuestion(result: { rule: string | null; sources?: readonly SourceOption[] | null }): boolean {
  return result.rule === sourceChoiceRule && (result.sources?.length ?? 0) > 0
}

/** Steuerzeichen wie `char.IsControl` (C0, DEL, C1). */
const isControl = (character: string): boolean => {
  const code = character.codePointAt(0) ?? 0
  return code < 0x20 || (code >= 0x7f && code <= 0x9f)
}

/**
 * Gescannter Text wie auf dem Server (WR-S10, WR-S11): Steuerzeichen weg, Leerzeichen am Rand weg, eine AIM-Kennung
 * («]», Kennbuchstabe, Zusatzzeichen, z. B. «]C0» für Code 128) ab.
 */
export function cleanScanText(raw: string): string {
  const text = Array.from(raw)
    .filter((character) => !isControl(character))
    .join('')
    .trim()
  return text.length >= 3 && text.startsWith(']') && /[A-Za-z0-9]/.test(text.charAt(1)) ? text.slice(3).trim() : text
}

/** Das Fach zum gescannten Fachetikett (Platzcode, ohne Gross- und Kleinschreibung); `null` = nicht in der Liste. */
export function matchSource<T extends SourceOption>(sources: readonly T[], scanned: string): T | null {
  const code = cleanScanText(scanned).toLocaleUpperCase('de-CH')
  if (code.length === 0) {
    return null
  }
  return sources.find((source) => source.code.trim().toLocaleUpperCase('de-CH') === code) ?? null
}

/** Meldung, wenn das gescannte Fachetikett nicht zur Rückfrage passt. */
export function sourceNotListedText(scanned: string): string {
  const code = cleanScanText(scanned)
  return code.length > 0 ? `Das Fach «${code}» steht nicht in der Liste.` : 'Bitte ein Fach aus der Liste wählen.'
}

// ---------------------------------------------------------------------------------------------
// Aufträge
// ---------------------------------------------------------------------------------------------

export interface SortableOrder {
  date: string
  orderNumber: string
}

/**
 * Teile der Schreibweise des Servers «‹Block›-‹Nr›-M‹Etappe›» (z. B. «150-00123-M2», `BookingFormat.OrderTask`) als
 * Zahlen [Block, Nr., Etappe]; ohne Etappe 0. Passt die Schreibweise nicht, `null`.
 */
export function orderNumberParts(orderNumber: string): [number, number, number] | null {
  const match = /^\s*(\d+)-(\d+)(?:-M(\d+))?\s*$/i.exec(orderNumber)
  if (!match?.[1] || !match[2]) {
    return null
  }
  return [Number(match[1]), Number(match[2]), match[3] ? Number(match[3]) : 0]
}

/** WR-S30: nach Datum, dann Auftrags-Nr. und Etappe (heute wirkungslos, VF-S09). Gibt eine neue Liste zurück. */
export function sortOrders<T extends SortableOrder>(orders: readonly T[]): T[] {
  return [...orders].sort((a, b) => {
    if (a.date !== b.date) {
      return a.date < b.date ? -1 : 1
    }
    const left = orderNumberParts(a.orderNumber)
    const right = orderNumberParts(b.orderNumber)
    if (left && right) {
      return left[0] - right[0] || left[1] - right[1] || left[2] - right[2]
    }
    return a.orderNumber.localeCompare(b.orderNumber, 'de-CH', { numeric: true })
  })
}

/**
 * WR-S37: Hinweis in «Auftrag Einlagern», solange Zeilen ohne Fach bestehen («Einlagern» bleibt bis dahin gesperrt);
 * ohne solche Zeilen `null`.
 */
export function uncommittedHint(count: number): string | null {
  if (!Number.isFinite(count) || count <= 0) {
    return null
  }
  const lines = count === 1 ? '1 Zeile' : `${formatQuantity(count)} Zeilen`
  return `${lines} ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen`
}

/** Farbe einer Artikelzeile (WR-S32): grün bei Ist = Soll und zwischengespeichert, orange bei Überbuchung und Fremdartikel. */
export function rowTone(state: OrderLineState): 'open' | 'complete' | 'over' {
  if (state === orderLineStates.complete || state === orderLineStates.committed) {
    return 'complete'
  }
  return state === orderLineStates.over || state === orderLineStates.foreign ? 'over' : 'open'
}

// ---------------------------------------------------------------------------------------------
// Mengen, Datum
// ---------------------------------------------------------------------------------------------

/** Grösste Menge eines Mengenartikels (WR-S22: Eingabe höchstens 4 Ziffern). */
export const maxQuantity = 9999

/** Eingabe «Anzahl:»: ganze Zahl 1 bis 9'999, nur Ziffern; sonst `null`. */
export function parseQuantity(text: string): number | null {
  const trimmed = text.trim()
  if (!/^\d{1,4}$/.test(trimmed)) {
    return null
  }
  const value = Number(trimmed)
  return value >= 1 && value <= maxQuantity ? value : null
}

const quantityFormat = new Intl.NumberFormat('de-CH', { maximumFractionDigits: 3 })

export function formatQuantity(value: number | null | undefined): string {
  return value === null || value === undefined || Number.isNaN(value) ? '' : quantityFormat.format(value)
}

const pad = (value: number) => String(value).padStart(2, '0')

/** Zeitpunkt (ISO 8601) als «TT.MM.JJJJ HH:MM» in Ortszeit. */
export function formatDateTime(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return iso
  }
  return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()} ${pad(date.getHours())}:${pad(date.getMinutes())}`
}

// ---------------------------------------------------------------------------------------------
// Kamera (WR-S16)
// ---------------------------------------------------------------------------------------------

/** Formate der Barcode-Erkennung des Browsers, die die App annimmt. */
export const cameraFormats = ['qr_code', 'data_matrix', 'code_128', 'code_39'] as const

/**
 * Symbologie für den Server (`ScanText.ParseSymbology`: Buchstaben und Ziffern) zum Format der Barcode-Erkennung;
 * heute lieferte die Kamera kein Format (VF-S04). Unbekannte Formate → `null` (der Server entscheidet nach Muster).
 */
export function symbologyOfFormat(format: string): string | null {
  switch (format.toLowerCase()) {
    case 'code_128':
      return 'CODE128'
    case 'code_39':
      return 'CODE39'
    case 'qr_code':
      return 'QRCODE'
    case 'data_matrix':
      return 'DATAMATRIX'
    default:
      return null
  }
}

// ---------------------------------------------------------------------------------------------
// Kennungen
// ---------------------------------------------------------------------------------------------

/**
 * Neue Kennung (UUID v4) für `scanId` und `bookingId` (WR-S23, WR-S27). `crypto.randomUUID` gibt es nur in sicherem
 * Kontext; sonst aus `getRandomValues`.
 */
export function newId(source: Pick<Crypto, 'getRandomValues'> & { randomUUID?: () => string } = globalThis.crypto): string {
  if (typeof source.randomUUID === 'function') {
    return source.randomUUID()
  }
  const bytes = source.getRandomValues(new Uint8Array(16))
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}
