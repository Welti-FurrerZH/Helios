import { useCallback, useState } from 'react'
import { ApiError } from '../../../lib/api'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import type { OfferData, OfferStageAddressData, OfferStageData } from './offerTypes'

// Eingaben der Maske «Offerte»: Kopf, gewählte Etappe und gewählte Etappenadresse werden je für
// sich geführt und mit ihrer eigenen Versionsmarke gespeichert (Entwurf Offerte 3.1).

/** Eingaben des Kopfs: wie `OfferData`, nur die Version als Text, wie das Eingabefeld sie führt. */
export type HeadDraft = Omit<OfferData, 'editionNumber'> & { editionNumber: string }

export type StageDraft = OfferStageData

export type AddressDraft = OfferStageAddressData

export const headDraftOf = (data: OfferData): HeadDraft => ({ ...data, editionNumber: String(data.editionNumber) })

/** Die Eingaben in der Form der API; die Version ist vorher geprüft. */
export const headDataOf = (draft: HeadDraft): OfferData => ({
  ...draft,
  editionNumber: Number(draft.editionNumber.trim()),
  title: draft.title.trim(),
  reference: draft.reference.trim(),
})

export const emptyStageData = (): OfferStageData => ({
  name: '',
  descriptionText: '',
  dateFrom: null,
  dateTo: null,
  timeFrom: null,
  timeTo: null,
  dateTimeText: '',
  isOption: false,
})

export const emptyAddressData = (): OfferStageAddressData => ({
  typeNumber: 0,
  companyName: '',
  name: '',
  firstName: '',
  street1: '',
  street2: '',
  zip: '',
  city: '',
  countryId: null,
  phone1: '',
  phone2: '',
  mobile: '',
  floor: '',
  distance: '',
  elevator: '',
  remarks: '',
})

/** Stand eines Formulars: worauf er beruht und was der Benutzer daraus gemacht hat. */
export interface Editing<D> {
  /** Datensatz, zu dem das Formular gehört (leer ohne Datensatz). */
  key: string
  /** Versionsmarke, auf der die Eingaben beruhen; 0 ohne Datensatz. */
  version: number
  /** Inhalt beim Füllen; weicht `draft` davon ab, gibt es nicht gespeicherte Änderungen. */
  original: D
  draft: D
}

/** Beide Stände entstehen aus derselben Umwandlung und tragen ihre Felder in derselben Reihenfolge. */
export const hasChanges = <D>(editing: Editing<D>): boolean => JSON.stringify(editing.draft) !== JSON.stringify(editing.original)

/**
 * Führt die Eingaben eines Formulars, das einem geladenen Datensatz folgt: Wechselt der Datensatz
 * oder kommt ein neuer Stand ohne eigene Änderungen, füllt sich das Formular neu. Eigene Änderungen
 * überschreibt ein neu geladener Stand nie; dann gilt `outdated`. Nachgeführt wird beim Darstellen
 * selbst, damit Formular und Auswahl keinen Durchgang lang auseinanderfallen (wie die Maske «Fahrzeug»).
 */
export function useEditing<S, D>(key: string, version: number, source: S | undefined, toDraft: (source: S) => D, empty: () => D) {
  const [stored, setStored] = useState<Editing<D>>(() => ({
    key,
    version,
    original: source === undefined ? empty() : toDraft(source),
    draft: source === undefined ? empty() : toDraft(source),
  }))
  let editing = stored
  if (editing.key !== key || (editing.version !== version && !hasChanges(editing))) {
    const draft = source === undefined ? empty() : toDraft(source)
    editing = { key, version, original: draft, draft }
    setStored(editing)
  }

  /** Ändert ein Feld. */
  const set = useCallback(<K extends keyof D>(field: K, value: D[K]) => {
    setStored((current) => ({ ...current, draft: { ...current.draft, [field]: value } }))
  }, [])

  /** Ändert mehrere Felder auf einmal (z. B. «Übernehmen» aus dem Adressstamm). */
  const patch = useCallback((values: Partial<D>) => {
    setStored((current) => ({ ...current, draft: { ...current.draft, ...values } }))
  }, [])

  /** Verwirft die Eingaben: Das Formular zeigt wieder, womit es gefüllt wurde. */
  const discard = useCallback(() => setStored((current) => ({ ...current, draft: current.original })), [])

  /** Übernimmt einen gespeicherten Stand als neue Grundlage (nach erfolgreichem Speichern). */
  const restart = useCallback(
    (nextKey: string, nextVersion: number, nextSource: S) => {
      const draft = toDraft(nextSource)
      setStored({ key: nextKey, version: nextVersion, original: draft, draft })
    },
    [toDraft],
  )

  /** Übernimmt eine neue Versionsmarke, ohne die Eingaben neu zu laden (ein Teil hat andere Felder gespeichert). */
  const adoptVersion = useCallback((nextVersion: number) => setStored((current) => ({ ...current, version: nextVersion })), [])

  return {
    editing,
    draft: editing.draft,
    isDirty: editing.key !== '' && hasChanges(editing),
    /** Der Datensatz wurde neu geladen und hat sich geändert, während das Formular Änderungen enthält. */
    outdated: editing.key !== '' && editing.version !== version,
    set,
    patch,
    discard,
    restart,
    adoptVersion,
  }
}

/** «HH:mm:ss» der API als «HH:mm» des Eingabefelds. */
export const shortTime = (value: string | null): string => (value === null ? '' : value.slice(0, 5))

/** «HH:mm» des Eingabefelds in der Form der API; leer heisst «keine Zeit». */
export const apiTime = (value: string): string | null => (value === '' ? null : `${value.slice(0, 5)}:00`)

/** Leeres Datumsfeld heisst «kein Datum». */
export const apiDate = (value: string): string | null => (value === '' ? null : value)

/** Leere Auswahl heisst «keine». */
export const apiId = (value: string): string | null => (value === '' ? null : value)

export const toApiError = (failure: unknown): ApiError =>
  failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), [])

/** Feldname der API zu einem Feld des Formulars, z. B. «Title». */
export const propertyOf = (key: string): string => key.charAt(0).toUpperCase() + key.slice(1)

/** Meldung der API zu einem Feld, auch wenn sie es als «Data.Title» nennt. */
export function apiFieldError(error: ApiError | null, key: string): string | undefined {
  if (error === null) {
    return undefined
  }
  const property = propertyOf(key)
  return error.messageFor(`Data.${property}`) ?? error.messageFor(property)
}

/** Meldung der API zu einer Geschäftsregel. */
export const ruleError = (error: ApiError | null, rules: readonly string[]): string | undefined =>
  error?.details.find((detail) => detail.rule !== undefined && rules.includes(detail.rule))?.message

export interface SelectOption {
  value: string
  label: string
}

/**
 * Einträge eines Auswahlfelds aus der Typenverwaltung: die nicht gelöschten Werte und zusätzlich der
 * gespeicherte, auch wenn er gelöscht oder (noch) nicht geladen ist. 0 heisst «leer».
 */
export function typeOptions(values: readonly TypeValueItem[], current: number, allowed?: readonly number[]): SelectOption[] {
  const options = values
    .filter((value) => !value.isDeleted && (allowed === undefined || allowed.includes(value.number)))
    .map((value) => ({ value: String(value.number), label: value.name }))
  if (current !== 0 && !options.some((option) => option.value === String(current))) {
    const known = values.find((value) => value.number === current)
    options.push({ value: String(current), label: known ? `${known.name}${known.isDeleted ? ' (gelöscht)' : ''}` : `Nr. ${current}` })
  }
  return options
}

/** Name eines Typwerts, z. B. für eine Liste. */
export function typeLabel(values: readonly TypeValueItem[], number: number): string {
  if (number === 0) {
    return ''
  }
  return values.find((value) => value.number === number)?.name ?? `Nr. ${number}`
}

const amountFormat = new Intl.NumberFormat('de-CH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Betrag mit Hochkomma und zwei Stellen, z. B. «1'234.50». */
export const formatAmount = (value: number): string => amountFormat.format(value)

/** Bestätigung vor dem Verwerfen ungespeicherter Eingaben (Wortlaut wie in allen Masken). */
export const confirmDiscard = (): boolean => window.confirm('Die Änderungen sind noch nicht gespeichert. Verwerfen?')
