import { useCallback, useState } from 'react'
import { ApiError } from '../../../lib/api'
import {
  type AmountSet,
  type Invoice,
  type InvoiceAdvanceInput,
  type InvoiceCalculation,
  type InvoiceCalculationInput,
  type InvoiceHeader,
  type InvoiceLine,
  type InvoiceLineInput,
  type InvoiceLineResult,
  type InvoiceTask,
  type InvoiceTotals,
  type InvoiceVatGroup,
  invoiceStatus,
  priceLineKinds,
  type SaveInvoiceInput,
} from './invoiceTypes'

// Eingaben der Maske «Rechnung». Die Rechnung wird wie im Original als Ganzes bearbeitet und
// gespeichert: Kopf, Positionen, Etappen der Liste «Auftrag» und Akonto-Abzüge bilden einen Entwurf
// im Browser. Zahlen bleiben als Text stehen, solange der Benutzer tippt; Beträge rechnet nur der
// Server (`calculate`, Entwurf 5.3) – die Maske zeigt den letzten Stand der Rechnung (`InvoiceCalc`).

// ---------------------------------------------------------------------------------------------
// Zahlen
// ---------------------------------------------------------------------------------------------

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag mit Hochkomma und zwei Stellen, z. B. «1'234.50». */
export const formatMoney = (value: number): string => amountFormat.format(value)

/** Zahl für ein Eingabefeld: ohne Tausendertrennung, zwei Stellen, «0.00» bei 0. */
export const decimalText = (value: number): string => (Number.isFinite(value) ? value.toFixed(2) : '0.00')

/** Liest eine eingegebene Zahl («1'234,50», «1234.5», «-3»); leer oder unlesbar → `null`. */
export function parseDecimal(text: string): number | null {
  const cleaned = text.trim().replace(/['’\s]/g, '').replace(',', '.')
  if (cleaned === '' || cleaned === '-' || cleaned === '.') {
    return null
  }
  const value = Number(cleaned)
  return Number.isFinite(value) ? value : null
}

/** Eingegebene Zahl oder 0. */
export const decimalOr0 = (text: string): number => parseDecimal(text) ?? 0

/** Prozent mit zwei Stellen, z. B. «8.10 %». */
export const formatPercent = (value: number | null): string => (value === null ? '' : `${value.toFixed(2)} %`)

// ---------------------------------------------------------------------------------------------
// Entwurf
// ---------------------------------------------------------------------------------------------

/** Kopf mit den Zahlen als Text und den Anzeigenamen, die mit einer Änderung wechseln. */
export interface HeaderDraft extends Omit<InvoiceHeader, 'discountPercent' | 'advanceAmount' | 'advanceAmountForeign'> {
  discountPercent: string
  advanceAmount: string
  advanceAmountForeign: string
  customerName: string
  customerNumber: number | null
  dossierNumber: number | null
  dossierName: string
  targetDossierNumber: number | null
}

/** Eine Position der Maske: angekreuzt oder nicht, mit den Zahlen als Text. */
export interface LineDraft {
  /** Schlüssel in der Maske: Id der Position oder `new:<n>`. */
  key: string
  /** Angekreuzt: gerechnet und gespeichert (`XI:12`). */
  checked: boolean
  line: InvoiceLineInput
  quantity: string
  factor: string
  unitPrice: string
  unitPriceForeign: string
  discountPercent: string
}

/** Eine Etappe der Liste «Auftrag» mit Auswahl und «Datum (Von)». */
export type TaskDraft = InvoiceTask

export interface InvoiceDraft {
  header: HeaderDraft
  lines: LineDraft[]
  tasks: TaskDraft[]
  /** Gewählte Akontorechnungen (R-52) mit Nummer zur Anzeige. */
  advances: (InvoiceAdvanceInput & { number: number | null })[]
}

/** Letzter Stand der Rechnung des Servers. */
export interface InvoiceCalc {
  /** Ergebnis je Position (Schlüssel der Maske). */
  lines: Record<string, InvoiceLineResult>
  vatGroups: InvoiceVatGroup[]
  totals: InvoiceTotals
  exchangeRate: number
  isForeignCurrency: boolean
  currencyIsoCode: string
  isInternalCustomer: boolean
  warnings: string[]
  /** Eingabe, aus der dieser Stand entstand (JSON); weicht die heutige davon ab, wird neu gerechnet. */
  signature: string
}

let newLineSeq = 0

/** Schlüssel für eine neue Position. */
export const newLineKey = (): string => {
  newLineSeq += 1
  return `new:${newLineSeq}`
}

const inputOfLine = (line: InvoiceLine): InvoiceLineInput => {
  const { result: _result, ...input } = line
  return input
}

export function lineDraftOf(line: InvoiceLine, checked: boolean, key = line.id ?? newLineKey()): LineDraft {
  return {
    key,
    checked,
    line: inputOfLine(line),
    quantity: decimalText(line.quantity),
    factor: decimalText(line.factor),
    unitPrice: decimalText(line.unitPrice),
    unitPriceForeign: decimalText(line.unitPriceForeign),
    discountPercent: decimalText(line.discountPercent),
  }
}

export function headerDraftOf(invoice: Invoice): HeaderDraft {
  const h = invoice.header
  return {
    ...h,
    discountPercent: decimalText(h.discountPercent),
    advanceAmount: decimalText(h.advanceAmount),
    advanceAmountForeign: decimalText(h.advanceAmountForeign),
    customerName: invoice.names.customerName,
    customerNumber: invoice.names.customerNumber,
    dossierNumber: invoice.names.dossierNumber,
    dossierName: invoice.names.dossierName,
    targetDossierNumber: invoice.names.targetDossierNumber,
  }
}

export function draftOf(invoice: Invoice): InvoiceDraft {
  return {
    header: headerDraftOf(invoice),
    lines: [...invoice.lines.map((line) => lineDraftOf(line, true)), ...invoice.suggestedLines.map((line) => lineDraftOf(line, false, newLineKey()))],
    tasks: invoice.tasks.map((task) => ({ ...task })),
    advances: invoice.advances.map((entry) => ({ advanceInvoiceId: entry.advanceInvoiceId, amount: entry.amount, number: entry.advanceInvoiceNumber })),
  }
}

/** Kopf in der Form der API. */
export function headerInputOf(draft: HeaderDraft): InvoiceHeader {
  const {
    customerName: _customerName,
    customerNumber: _customerNumber,
    dossierNumber: _dossierNumber,
    dossierName: _dossierName,
    targetDossierNumber: _targetDossierNumber,
    ...rest
  } = draft
  return {
    ...rest,
    discountPercent: decimalOr0(draft.discountPercent),
    advanceAmount: decimalOr0(draft.advanceAmount),
    advanceAmountForeign: decimalOr0(draft.advanceAmountForeign),
  }
}

/** Position in der Form der API. */
export function lineInputOf(draft: LineDraft): InvoiceLineInput {
  return {
    ...draft.line,
    quantity: decimalOr0(draft.quantity),
    factor: decimalOr0(draft.factor),
    unitPrice: decimalOr0(draft.unitPrice),
    unitPriceForeign: decimalOr0(draft.unitPriceForeign),
    discountPercent: decimalOr0(draft.discountPercent),
  }
}

const checkedLines = (draft: InvoiceDraft): LineDraft[] => draft.lines.filter((line) => line.checked)

const advancesInputOf = (draft: InvoiceDraft): InvoiceAdvanceInput[] => draft.advances.map(({ advanceInvoiceId, amount }) => ({ advanceInvoiceId, amount }))

/** Was «Speichern» sendet: nur die angekreuzten Positionen (`XI:12`). */
export function saveInputOf(draft: InvoiceDraft): SaveInvoiceInput {
  return { header: headerInputOf(draft.header), lines: checkedLines(draft).map(lineInputOf), advances: advancesInputOf(draft) }
}

/** Was «Rechnen» sendet. */
export function calculationInputOf(draft: InvoiceDraft, invoiceId: string | null, options: CalcOptions): InvoiceCalculationInput {
  return {
    invoiceId,
    header: headerInputOf(draft.header),
    lines: checkedLines(draft).map(lineInputOf),
    advances: advancesInputOf(draft),
    previousDiscountPercent: options.previousDiscountPercent,
    applyCustomerDefaults: options.applyCustomerDefaults,
  }
}

/** Einmalige Angaben der nächsten Rechnung (R-39, R-44); sie zählen nicht zur Signatur. */
export interface CalcOptions {
  previousDiscountPercent: number | null
  applyCustomerDefaults: boolean
}

export const noCalcOptions: CalcOptions = { previousDiscountPercent: null, applyCustomerDefaults: false }

/** Signatur der Rechnung: Kopf, angekreuzte Positionen, Akonto. */
export const calcSignatureOf = (draft: InvoiceDraft, invoiceId: string | null): string =>
  JSON.stringify(calculationInputOf(draft, invoiceId, noCalcOptions))

/** Stand der Rechnung aus der gelesenen Rechnung; ein Vorschlag wird gleich neu gerechnet. */
export function calcOf(invoice: Invoice, draft: InvoiceDraft): InvoiceCalc {
  // `draftOf` legt die gespeicherten Positionen in ihrer Reihenfolge an den Anfang.
  const lines: Record<string, InvoiceLineResult> = {}
  invoice.lines.forEach((line, index) => {
    const key = draft.lines[index]?.key
    if (key !== undefined) {
      lines[key] = line.result
    }
  })
  return {
    lines,
    vatGroups: invoice.vatGroups,
    totals: invoice.totals,
    exchangeRate: invoice.exchangeRate,
    isForeignCurrency: invoice.isForeignCurrency,
    currencyIsoCode: invoice.names.currencyIsoCode,
    isInternalCustomer: invoice.names.isInternalCustomer,
    warnings: invoice.warnings,
    signature: invoice.isProposal ? '' : calcSignatureOf(draft, invoice.id),
  }
}

/**
 * Übernimmt das Ergebnis des Servers. Zurück in die Eingaben gehen nur die Werte, die der Server
 * bestimmt: der nicht führende Preis (R-47), der Rabatt nach «Gesamtrabatt auf 0» (R-39), der
 * MwSt.-Code eines internen Kunden (R-44) und das Akonto in der nicht eingegebenen Währung (R-51) –
 * mit gewählten Akontorechnungen (R-52) beide Akonto-Beträge, denn dann zählt nur ihre Summe.
 */
export function applyCalculation(draft: InvoiceDraft, result: InvoiceCalculation, options: CalcOptions, invoiceId: string | null): { draft: InvoiceDraft; calc: InvoiceCalc } {
  const checked = checkedLines(draft)
  const byKey: Record<string, InvoiceLineResult> = {}
  const updated = new Map<string, LineDraft>()
  checked.forEach((entry, index) => {
    const line = result.lines[index]
    if (line === undefined) {
      return
    }
    byKey[entry.key] = line.result
    const next: LineDraft = { ...entry, line: { ...entry.line } }
    if (entry.line.isForeignPriceLeading) {
      next.unitPrice = decimalText(line.unitPrice)
    } else {
      next.unitPriceForeign = decimalText(line.unitPriceForeign)
    }
    if (options.previousDiscountPercent !== null) {
      next.discountPercent = decimalText(line.discountPercent)
    }
    if (options.applyCustomerDefaults) {
      next.line.vatCodeId = line.vatCodeId
    }
    updated.set(entry.key, next)
  })
  const withVat = options.applyCustomerDefaults && result.vatCodeId !== null ? { ...draft.header, vatCodeId: result.vatCodeId } : draft.header
  // R-51: Eingegeben ist eine Währung; die andere rechnet der Server (Fremdwährung → Hauswährung auf 5 Rappen).
  const advanceHome = decimalText(result.totals.advanceAmount)
  const advanceForeign = decimalText(result.totals.advanceAmountForeign)
  const header: HeaderDraft =
    draft.advances.length > 0 ? { ...withVat, advanceAmount: advanceHome, advanceAmountForeign: advanceForeign }
    : withVat.isAdvanceInForeignCurrency ? { ...withVat, advanceAmount: advanceHome }
    : { ...withVat, advanceAmountForeign: advanceForeign }
  const nextDraft: InvoiceDraft = { ...draft, header, lines: draft.lines.map((entry) => updated.get(entry.key) ?? entry) }
  return {
    draft: nextDraft,
    calc: {
      lines: byKey,
      vatGroups: result.vatGroups,
      totals: result.totals,
      exchangeRate: result.exchangeRate,
      isForeignCurrency: result.isForeignCurrency,
      currencyIsoCode: result.currencyIsoCode,
      isInternalCustomer: result.isInternalCustomer,
      warnings: result.warnings,
      signature: calcSignatureOf(nextDraft, invoiceId),
    },
  }
}

// ---------------------------------------------------------------------------------------------
// Stand der Maske
// ---------------------------------------------------------------------------------------------

interface Working {
  /** Rechnung bzw. Vorschlag, zu dem die Eingaben gehören (leer ohne). */
  key: string
  /** Aus einem gelesenen Stand gefüllt (sonst leer, bis er geladen ist). */
  loaded: boolean
  version: number
  original: InvoiceDraft
  draft: InvoiceDraft
  /** Rechnung des gelesenen Stands, für «Verwerfen». */
  originalCalc: InvoiceCalc
  calc: InvoiceCalc
}

export const emptyTotals: InvoiceTotals = {
  netAmount: 0,
  discountAmount: 0,
  vatAmount: 0,
  grossAmount: 0,
  roundingDifference: 0,
  advanceAmount: 0,
  payableAmount: 0,
  netAmountForeign: 0,
  discountAmountForeign: 0,
  vatAmountForeign: 0,
  grossAmountForeign: 0,
  advanceAmountForeign: 0,
  payableAmountForeign: 0,
}

const emptyDraft: InvoiceDraft = {
  header: {
    kind: 1,
    dossierId: null,
    targetDossierId: null,
    departmentId: null,
    branchId: null,
    responsibleUserId: null,
    customerId: null,
    invoiceAddressId: null,
    invoiceContactId: null,
    addressText: '',
    valueDate: null,
    periodEndDate: null,
    paymentTermNumber: 0,
    currencyId: null,
    vatCodeId: null,
    bankId: null,
    paymentSlipKind: 2,
    discountPercent: '0.00',
    discount2Percent: 0,
    discount3Percent: 0,
    discount4Percent: 0,
    headerText: '',
    footerText: '',
    advanceAmount: '0.00',
    advanceAmountForeign: '0.00',
    isAdvanceInForeignCurrency: false,
    sourceInvoiceId: null,
    customerName: '',
    customerNumber: null,
    dossierNumber: null,
    dossierName: '',
    targetDossierNumber: null,
  },
  lines: [],
  tasks: [],
  advances: [],
}

const emptyCalc: InvoiceCalc = {
  lines: {},
  vatGroups: [],
  totals: emptyTotals,
  exchangeRate: 1,
  isForeignCurrency: false,
  currencyIsoCode: '',
  isInternalCustomer: false,
  warnings: [],
  signature: '',
}

/** Vergleich ohne die Reihenfolge der Schlüssel: beide Stände entstehen aus denselben Umwandlungen. */
const sameDraft = (left: InvoiceDraft, right: InvoiceDraft): boolean => JSON.stringify(left) === JSON.stringify(right)

function workingOf(key: string, source: Invoice | undefined): Working {
  if (source === undefined) {
    return { key, loaded: false, version: 0, original: emptyDraft, draft: emptyDraft, originalCalc: emptyCalc, calc: emptyCalc }
  }
  const draft = draftOf(source)
  const calc = calcOf(source, draft)
  return { key, loaded: true, version: source.version, original: draft, draft, originalCalc: calc, calc }
}

/**
 * Führt die Eingaben zur geladenen Rechnung bzw. zum Vorschlag: Wechselt der Schlüssel oder kommt
 * ein neuer Stand ohne eigene Änderungen, füllt sich die Maske neu. Eigene Änderungen überschreibt
 * ein neu geladener Stand nie; dann gilt `outdated` (Vorbild `useEditing` der Offerte).
 */
export function useInvoiceWorking(key: string, source: Invoice | undefined) {
  const [stored, setStored] = useState<Working>(() => workingOf(key, source))
  let working = stored
  const dirty = !sameDraft(working.draft, working.original)
  if (working.key !== key || (source !== undefined && (!working.loaded || (working.version !== source.version && !dirty)))) {
    working = workingOf(key, source)
    setStored(working)
  }

  /** Ändert den Entwurf. */
  const update = useCallback((change: (draft: InvoiceDraft) => InvoiceDraft) => {
    setStored((current) => ({ ...current, draft: change(current.draft) }))
  }, [])

  /** Übernimmt ein Ergebnis von «Rechnen», wenn es noch zur heutigen Eingabe passt; sonst folgt ohnehin die nächste Rechnung. */
  const applyResult = useCallback((forKey: string, signature: string, result: InvoiceCalculation, options: CalcOptions, invoiceId: string | null) => {
    setStored((current) => {
      if (current.key !== forKey || calcSignatureOf(current.draft, invoiceId) !== signature) {
        return current
      }
      const next = applyCalculation(current.draft, result, options, invoiceId)
      return { ...current, draft: next.draft, calc: next.calc }
    })
  }, [])

  /** Verwirft die Eingaben: wieder der gelesene Stand samt seiner Rechnung. */
  const discard = useCallback(() => setStored((current) => ({ ...current, draft: current.original, calc: current.originalCalc })), [])

  /** Füllt die Maske neu aus einem gelesenen Stand (nach Speichern, «Aktuellen Stand laden»). */
  const restart = useCallback((nextKey: string, next: Invoice) => setStored(workingOf(nextKey, next)), [])

  return {
    draft: working.draft,
    calc: working.calc,
    isDirty: working.key !== '' && dirty,
    /**
     * Versionsmarke des Stands, auf dem die Eingaben beruhen. Speichern, Abschliessen und Löschen
     * senden diese Marke (nicht die des zuletzt geladenen Stands): Hat jemand anders inzwischen
     * gespeichert, lehnt der Server mit 409 ab, statt die fremde Änderung zu überschreiben.
     */
    version: working.version,
    /** Die Rechnung wurde neu geladen und hat sich geändert, während die Maske Eingaben enthält. */
    outdated: working.key !== '' && source !== undefined && working.version !== source.version,
    update,
    applyResult,
    discard,
    restart,
  }
}

// ---------------------------------------------------------------------------------------------
// Regeln der Oberfläche
// ---------------------------------------------------------------------------------------------

/**
 * Die Rechnung ist abgeschlossen (Status 40 oder 45): nichts mehr änderbar (R-70). Ein übernommener
 * Entwurf (Status 35, `isLegacy`) bleibt ein Entwurf und ist änderbar und löschbar (Entwurf 7.2).
 */
export const isClosedInvoice = (invoice: Invoice): boolean => invoice.status >= invoiceStatus.legacyClosed

/** Art «Miete» (auch Lagermiete): nur sie trägt Datum (Von/Bis) und «Abschlussrechnung» (`XI:535-537`). */
export const isRentKind = (kind: number | null): boolean => kind === priceLineKinds.rent || kind === priceLineKinds.warehouseRent

/** Art einer Position aus dem Typ der Artikelgruppe (Typgruppe 1078) und dem Kennzeichen «Lagermiete». */
export function kindOfItem(groupTypeNumber: number, isWarehouseRent: boolean): number {
  if (groupTypeNumber === priceLineKinds.rent && isWarehouseRent) {
    return priceLineKinds.warehouseRent
  }
  return Object.values(priceLineKinds).includes(groupTypeNumber as never) ? groupTypeNumber : priceLineKinds.other
}

/** Beträge einer Position in der gezeigten Währung; `null`, solange der Server sie nicht gerechnet hat. */
export const amountsOfLine = (calc: InvoiceCalc, key: string, foreign: boolean): AmountSet | null => {
  const result = calc.lines[key]
  return result === undefined ? null : foreign ? result.foreign : result.home
}

export const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

/** Bestätigung vor dem Verwerfen ungespeicherter Eingaben (Wortlaut wie in allen Masken). */
export const confirmDiscard = (): boolean => window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')
