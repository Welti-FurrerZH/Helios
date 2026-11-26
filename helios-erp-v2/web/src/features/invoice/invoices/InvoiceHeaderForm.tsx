import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { Badge, Button, Checkbox, Field, FieldHint, FormGrid, Label, LinkButton, NumberInput, ResultItem, ResultList, ResultMessage, SearchInput, Section, Select, TextInput } from '../../../components/ui'
import { formatDate, formatRate, todayIso } from '../../../lib/format'
import { dossierApi, formatDossierNumber } from '../../project/dossiers/dossierApi'
import { isClerk, userOptions, useOfferUsers } from '../../quotation/offers/OfferHeaderForm'
import { typeOptions } from '../../quotation/offers/offerDrafts'
import { decimalOr0, type HeaderDraft } from './invoiceDrafts'
import {
  invoiceStatusLabel,
  kindLabel,
  ledgerStateLabel,
  ledgerStateTone,
  slipLabel,
  useBankOptions,
  useCurrencyOptions,
  useInvoiceTypeValues,
  useVatOptions,
  vatOptionLabel,
} from './invoiceOptions'
import { type Invoice, invoiceKinds, invoiceStatus, invoiceTypeGroups, paymentSlipKinds } from './invoiceTypes'

// Reiter «Allgemein», Gruppe «Rechnung» (Original `gbxInvoice`, XI:1140-1192). Reihenfolge und
// Beschriftungen wie im Original: Bereich und Sparte gesperrt, Sachbearbeiter, Rechnungs-Nr. und
// Rechnungsstatus gesperrt, Gutschrifts- und Belastungs-Dossier, Rechnungsdatum (gesperrt, R-77),
// Periodendatum, Valutadatum, daneben Gesamtrabatt (%) und – nur wenn ≠ 0 und schreibgeschützt – die
// Rabattstufen 2 bis 4 (A-Inv-19), Bank, Rechnungsart, Zahlungskondition, Währung mit Kurs, MwSt.,
// das Kästchen «Rechnungspositionen Mengen/Stunden wie Auftrag», «QR oder Bank (leer)» und das
// Kästchen «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.», das das Abschliessen
// auslöst (5.5). Raster: Beschriftung 12rem, Feld, zweite Beschriftung, zweites Feld 8rem.

const id = (key: string) => `invoice-${key}`

export interface InvoiceFinalizeControl {
  /** Die Rechnung ist definitiv. */
  checked: boolean
  disabled: boolean
  title?: string
  busy: boolean
  onFinalize: () => void
}

interface Props {
  invoice: Invoice
  draft: HeaderDraft
  /** Ändert Felder des Kopfs; `previousDiscount` meldet einen Gesamtrabatt, der von ≠ 0 auf 0 gesetzt wird (R-39). */
  onChange: (patch: Partial<HeaderDraft>, options?: { previousDiscount?: number }) => void
  /** Alle Felder gesperrt (definitiv, Sperrgrund, kein Recht, lädt). */
  disabled: boolean
  exchangeRate: number
  isInternalCustomer: boolean
  fieldError: (key: string) => string | undefined
  finalize: InvoiceFinalizeControl
  onOpenDossier: (dossierId: string) => void
}

export function InvoiceHeaderForm({ invoice, draft, onChange, disabled, exchangeRate, isInternalCustomer, fieldError, finalize, onOpenDossier }: Props) {
  const { users } = useOfferUsers()
  const statuses = useInvoiceTypeValues(invoiceTypeGroups.status)
  const kinds = useInvoiceTypeValues(invoiceTypeGroups.kind)
  const paymentTerms = useInvoiceTypeValues(invoiceTypeGroups.paymentTerm)
  const slips = useInvoiceTypeValues(invoiceTypeGroups.paymentSlip)
  const banks = useBankOptions()
  const currencies = useCurrencyOptions()
  const vatDate = draft.valueDate ?? draft.periodEndDate ?? invoice.invoiceDate ?? todayIso()
  const vatOptions = useVatOptions(vatDate || todayIso())

  const clerks = useMemo(() => userOptions(users, draft.responsibleUserId, isClerk), [users, draft.responsibleUserId])
  const termChoices = typeOptions(paymentTerms, draft.paymentTermNumber)
  const kindChoices = useMemo(() => {
    const listed = kinds.filter((value) => !value.isDeleted).map((value) => ({ value: value.number, label: value.name }))
    const base = listed.length > 0 ? listed : [invoiceKinds.invoice, invoiceKinds.creditNote].map((value) => ({ value, label: kindLabel([], value) }))
    return base.some((entry) => entry.value === draft.kind) ? base : [...base, { value: draft.kind, label: kindLabel(kinds, draft.kind) }]
  }, [kinds, draft.kind])
  const slipChoices = useMemo(() => {
    const listed = slips.filter((value) => !value.isDeleted && value.number !== paymentSlipKinds.none).map((value) => value.number)
    const numbers = listed.length > 0 ? listed : [paymentSlipKinds.qr]
    return [paymentSlipKinds.none, ...(numbers.includes(draft.paymentSlipKind) || draft.paymentSlipKind === paymentSlipKinds.none ? numbers : [...numbers, draft.paymentSlipKind])]
  }, [slips, draft.paymentSlipKind])

  const statusText = invoice.isProposal ? 'Vorschlag (noch nicht gespeichert)' : invoiceStatusLabel(statuses, invoice.status)
  const numberText = invoice.number !== null ? String(invoice.number) : ''
  const discountRows = [
    { key: 'discount2Percent', label: 'Projektrabatt', value: draft.discount2Percent },
    { key: 'discount3Percent', label: 'Skonto', value: draft.discount3Percent },
    { key: 'discount4Percent', label: 'Allg. Abzug', value: draft.discount4Percent },
  ] as const
  const currencyKnown = draft.currencyId === null || currencies.some((currency) => currency.id === draft.currencyId)
  const bankKnown = draft.bankId === null || banks.some((bank) => bank.id === draft.bankId)
  const vatKnown = draft.vatCodeId === null || vatOptions.some((option) => option.vatCodeId === draft.vatCodeId)
  const isFinal = invoice.status >= invoiceStatus.final

  /** Zwei Felder in einer Zeile: links das Datum, rechts eine Rabattstufe (wie im Original Spalte 2 und 3). */
  const discountCell = (index: 0 | 1 | 2) => {
    const entry = discountRows[index]
    if (entry.value === 0) {
      return (
        <>
          <span />
          <span />
        </>
      )
    }
    return (
      <>
        <Label htmlFor={id(entry.key)}>{entry.label}</Label>
        <NumberInput id={id(entry.key)} readOnly value={entry.value.toFixed(2)} title="Rabattstufe des Auftrags; schreibgeschützt" />
      </>
    )
  }

  return (
    <Section title="Rechnung" level={3} className="min-w-0">
      <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[12rem_minmax(0,1fr)_auto_minmax(0,8rem)] items-center">
        <Label htmlFor={id('department')}>Bereich</Label>
        <TextInput id={id('department')} className="col-span-3" readOnly value={invoice.names.departmentName} />

        <Label htmlFor={id('branch')}>Sparte</Label>
        <TextInput id={id('branch')} className="col-span-3" readOnly value={invoice.names.branchName} />

        <Label htmlFor={id('responsibleUserId')} required>
          Sachbearbeiter
        </Label>
        <Field error={fieldError('responsibleUserId')} wide>
          <Select
            id={id('responsibleUserId')}
            aria-required="true"
            invalid={fieldError('responsibleUserId') !== undefined}
            value={draft.responsibleUserId ?? ''}
            onChange={(event) => onChange({ responsibleUserId: event.target.value === '' ? null : event.target.value })}
          >
            <option value="">(bitte wählen)</option>
            {clerks.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </Select>
        </Field>

        <Label htmlFor={id('number')}>Rechnungs-Nr.</Label>
        <div className="col-span-3 flex items-center gap-2">
          <TextInput id={id('number')} className="w-40" readOnly value={numberText} placeholder={invoice.number === null ? 'beim Abschliessen' : undefined} />
          {invoice.header.sourceInvoiceId !== null && invoice.names.sourceInvoiceNumber !== null && (
            <span className="truncate text-xs text-ink-subtle">Gutschrift zu Rechnung {invoice.names.sourceInvoiceNumber}</span>
          )}
        </div>

        <Label htmlFor={id('status')}>Rechnungsstatus</Label>
        <TextInput id={id('status')} className="col-span-3" readOnly value={statusText} />

        <Label htmlFor={id('dossier')} required className="whitespace-normal">
          Gutschrifts-Dossier/-Kostenstelle
        </Label>
        <Field error={fieldError('dossierId')} wide>
          <DossierChoice
            inputId={id('dossier')}
            label="Gutschrifts-Dossier"
            dossierId={draft.dossierId}
            number={draft.dossierNumber}
            name={draft.dossierName}
            disabled={disabled}
            required
            onPick={(choice) => onChange({ dossierId: choice?.id ?? null, dossierNumber: choice?.number ?? null, dossierName: choice?.name ?? '' })}
            onOpen={onOpenDossier}
          />
        </Field>

        <Label htmlFor={id('targetDossier')} required={isInternalCustomer} className="whitespace-normal">
          Belastungs-Dossier/-Kostenstelle
        </Label>
        <Field error={fieldError('targetDossierId')} hint={!isInternalCustomer && !disabled ? 'Nur bei internem Kunden (R-72).' : undefined} wide>
          <DossierChoice
            inputId={id('targetDossier')}
            label="Belastungs-Dossier"
            dossierId={draft.targetDossierId}
            number={draft.targetDossierNumber}
            name=""
            // R-72: Pflicht und änderbar nur bei internem Kunden.
            disabled={disabled || !isInternalCustomer}
            required={false}
            onPick={(choice) => onChange({ targetDossierId: choice?.id ?? null, targetDossierNumber: choice?.number ?? null })}
            onOpen={onOpenDossier}
          />
        </Field>

        <Label htmlFor={id('invoiceDate')}>Rechnungsdatum</Label>
        <TextInput id={id('invoiceDate')} readOnly value={invoice.invoiceDate === '' ? '' : formatDate(invoice.invoiceDate)} title="Das Rechnungsdatum setzt der Server beim Abschliessen (R-75, R-77)." />
        <Label htmlFor={id('discountPercent')}>Gesamtrabatt (%)</Label>
        <Field error={fieldError('discountPercent')}>
          <NumberInput
            id={id('discountPercent')}
            invalid={fieldError('discountPercent') !== undefined}
            value={draft.discountPercent}
            onChange={(event) => {
              // R-39: Gesamtrabatt von ≠ 0 auf 0 – der Server setzt dann den Rabatt jeder berechtigten Position auf 0.
              const before = decimalOr0(draft.discountPercent)
              const after = decimalOr0(event.target.value)
              onChange({ discountPercent: event.target.value }, before !== 0 && after === 0 ? { previousDiscount: before } : undefined)
            }}
          />
        </Field>

        <Label htmlFor={id('periodEndDate')}>Periodendatum</Label>
        <Field error={fieldError('periodEndDate')}>
          <TextInput id={id('periodEndDate')} type="date" value={draft.periodEndDate ?? ''} onChange={(event) => onChange({ periodEndDate: event.target.value === '' ? null : event.target.value })} />
        </Field>
        {discountCell(0)}

        <Label htmlFor={id('valueDate')}>Valutadatum</Label>
        <Field error={fieldError('valueDate')}>
          <TextInput
            id={id('valueDate')}
            type="date"
            // R-77: änderbar nur mit «Valutadatum (Rechnung) mutierbar» der Firma oder des Benutzers – auch
            // im Vorschlag (Original xsInvoiceManager.cs:195-199, :371-377); der Server meldet das Recht.
            readOnly={!invoice.canEditValueDate}
            title={invoice.canEditValueDate ? undefined : 'Das Valutadatum ist für diesen Benutzer nicht änderbar (R-77).'}
            value={draft.valueDate ?? ''}
            onChange={(event) => onChange({ valueDate: event.target.value === '' ? null : event.target.value })}
          />
        </Field>
        {discountCell(1)}

        {draft.discount4Percent !== 0 && (
          <>
            <span />
            <span />
            {discountCell(2)}
          </>
        )}

        <Label htmlFor={id('bankId')} required>
          Bank
        </Label>
        <Field error={fieldError('bankId')} wide>
          <Select
            id={id('bankId')}
            aria-required="true"
            invalid={fieldError('bankId') !== undefined}
            value={draft.bankId ?? ''}
            onChange={(event) => onChange({ bankId: event.target.value === '' ? null : event.target.value })}
          >
            <option value="">(bitte wählen)</option>
            {!bankKnown && draft.bankId !== null && <option value={draft.bankId}>(nicht in der Liste)</option>}
            {banks.map((bank) => (
              <option key={bank.id} value={bank.id}>
                {bank.label || bank.name}
              </option>
            ))}
          </Select>
        </Field>

        <Label htmlFor={id('kind')} required>
          Rechnungsart
        </Label>
        <Field error={fieldError('kind')} wide>
          <Select id={id('kind')} aria-required="true" value={String(draft.kind)} onChange={(event) => onChange({ kind: Number(event.target.value) === invoiceKinds.creditNote ? invoiceKinds.creditNote : invoiceKinds.invoice })}>
            {kindChoices.map((choice) => (
              <option key={choice.value} value={String(choice.value)}>
                {choice.label}
              </option>
            ))}
          </Select>
        </Field>

        <Label htmlFor={id('paymentTermNumber')} required>
          Zahlungskondition
        </Label>
        <Field error={fieldError('paymentTermNumber')} wide>
          <Select
            id={id('paymentTermNumber')}
            aria-required="true"
            invalid={fieldError('paymentTermNumber') !== undefined}
            value={String(draft.paymentTermNumber)}
            onChange={(event) => onChange({ paymentTermNumber: Number(event.target.value) })}
          >
            <option value="0">(bitte wählen)</option>
            {termChoices.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </Select>
        </Field>

        <Label htmlFor={id('currencyId')} required>
          Währung
        </Label>
        <Field error={fieldError('currencyId')}>
          <Select
            id={id('currencyId')}
            aria-required="true"
            invalid={fieldError('currencyId') !== undefined}
            value={draft.currencyId ?? ''}
            onChange={(event) => onChange({ currencyId: event.target.value === '' ? null : event.target.value })}
          >
            <option value="">(bitte wählen)</option>
            {!currencyKnown && draft.currencyId !== null && <option value={draft.currencyId}>{invoice.names.currencyIsoCode || '(nicht in der Liste)'}</option>}
            {currencies.map((currency) => (
              <option key={currency.id} value={currency.id}>
                {currency.label || currency.isoCode}
              </option>
            ))}
          </Select>
        </Field>
        <Label htmlFor={id('rate')}>Kurs</Label>
        <NumberInput id={id('rate')} readOnly value={formatRate(exchangeRate)} title="Kurs der Rechnung (R-45); der Server bestimmt ihn." />

        <Label htmlFor={id('vatCodeId')} required>
          MwSt.
        </Label>
        <Field error={fieldError('vatCodeId')} hint={!disabled ? 'Vorgabe für neue Positionen (R-40).' : undefined} wide>
          <Select
            id={id('vatCodeId')}
            aria-required="true"
            invalid={fieldError('vatCodeId') !== undefined}
            value={draft.vatCodeId ?? ''}
            onChange={(event) => onChange({ vatCodeId: event.target.value === '' ? null : event.target.value })}
          >
            <option value="">(bitte wählen)</option>
            {!vatKnown && draft.vatCodeId !== null && <option value={draft.vatCodeId}>(nicht in der Liste)</option>}
            {vatOptions.map((option) => (
              <option key={option.vatCodeId} value={option.vatCodeId}>
                {vatOptionLabel(option)}
              </option>
            ))}
          </Select>
        </Field>

        <span />
        <div className="col-span-3">
          {/* Original `chxIsExport`: im Nachbau noch ohne Feld auf dem Server (Reg. C-068, Entwurf F-27); bleibt an seinem Ort. */}
          <Checkbox fieldHeight checked={false} disabled title="Wird vom Server noch nicht geführt (Reg. C-068).">
            Rechnungspositionen Mengen/Stunden wie Auftrag
          </Checkbox>
        </div>

        <Label htmlFor={id('paymentSlipKind')}>QR oder Bank (leer)</Label>
        <Field error={fieldError('paymentSlipKind')} wide>
          <Select
            id={id('paymentSlipKind')}
            className="max-w-64"
            value={String(draft.paymentSlipKind)}
            onChange={(event) => {
              const value = Number(event.target.value)
              onChange({ paymentSlipKind: value === paymentSlipKinds.qr ? paymentSlipKinds.qr : value === paymentSlipKinds.legacyEsr ? paymentSlipKinds.legacyEsr : paymentSlipKinds.none })
            }}
          >
            {slipChoices.map((kind) => (
              <option key={kind} value={String(kind)}>
                {slipLabel(slips, kind)}
              </option>
            ))}
          </Select>
        </Field>
      </FormGrid>

      {/* Das Kästchen löst das Abschliessen aus (5.5); es steht ausserhalb der gesperrten Gruppe, damit es bei
          einer definitiven Rechnung lesbar bleibt. */}
      <div className="mt-3 grid grid-cols-[12rem_minmax(0,1fr)] items-start gap-x-3">
        <span />
        <div className="flex flex-col gap-1.5 border-t border-line pt-3">
          <Checkbox
            align="start"
            checked={finalize.checked}
            disabled={finalize.disabled || finalize.busy}
            title={finalize.title}
            onChange={(checked) => {
              if (checked && !finalize.checked) {
                finalize.onFinalize()
              }
            }}
          >
            <span className="font-semibold">
              {finalize.busy ? 'Wird abgeschlossen …' : 'Rechnung wurde definitiv erstellt.'}
              <br />
              Rechnung wird transferiert.
            </span>
          </Checkbox>
          {isFinal && (
            <div className="flex flex-wrap items-center gap-2 text-xs text-ink-muted">
              <Badge tone={ledgerStateTone(invoice.ledgerExportState)}>{ledgerStateLabel(invoice.ledgerExportState)}</Badge>
              {invoice.finalizedAt !== null && <span>definitiv seit {formatDate(invoice.finalizedAt.slice(0, 10))}</span>}
            </div>
          )}
        </div>
      </div>
    </Section>
  )
}

// ---------------------------------------------------------------------------------------------
// Dossier wählen
// ---------------------------------------------------------------------------------------------

export interface DossierPick {
  id: string
  number: number | null
  name: string
}

/**
 * «Gutschrifts-Dossier/-Kostenstelle» und «Belastungs-Dossier/-Kostenstelle»: Nummer und Bezeichnung
 * als Feld, daneben «zum Dossier». Gewählt wird auf dem Server unter den offenen Dossiers (R-71, R-79);
 * mit `onlyOpen={false}` (Suche «nach Daten suchen») unter allen. Ohne `onOpen` fehlt «zum Dossier».
 */
export function DossierChoice(props: {
  inputId: string
  label: string
  dossierId: string | null
  number: number | null
  name: string
  disabled: boolean
  required: boolean
  onlyOpen?: boolean
  onPick: (choice: DossierPick | null) => void
  onOpen?: (dossierId: string) => void
}) {
  const onlyOpen = props.onlyOpen ?? true
  const [searching, setSearching] = useState(false)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const search = useMemo(() => ({ search: term, onlyOpen, pageSize: 20 }), [term, onlyOpen])
  const { data, isFetching, error } = useQuery({
    queryKey: ['project', 'dossiers', 'options', search] as const,
    queryFn: () => dossierApi.options(search),
    enabled: searching && term !== '',
  })
  const shown = props.dossierId === null ? '' : [formatDossierNumber(props.number), props.name].filter((part) => part !== '').join(' · ') || '(Dossier ohne Nummer)'

  return (
    <div className="min-w-0">
      <div className="flex items-center gap-2">
        <TextInput id={props.inputId} readOnly aria-required={props.required ? 'true' : undefined} value={shown} className="min-w-0 flex-1" />
        {!props.disabled && (
          <Button size="sm" onClick={() => setSearching((current) => !current)} aria-expanded={searching} title={`${props.label} wählen`}>
            Wählen
          </Button>
        )}
        {!props.disabled && !props.required && props.dossierId !== null && (
          <LinkButton onClick={() => props.onPick(null)} title={`${props.label} entfernen`}>
            Entfernen
          </LinkButton>
        )}
        {props.dossierId !== null && props.onOpen !== undefined && (
          <LinkButton onClick={() => props.dossierId !== null && props.onOpen?.(props.dossierId)} title="Dossier in der Maske «Dossier» öffnen">
            zum Dossier
          </LinkButton>
        )}
      </div>
      {searching && !props.disabled && (
        <div className="mt-2">
          <div className="flex gap-2">
            <SearchInput
              type="search"
              aria-label={`${props.label} suchen`}
              placeholder="Dossier-Nr. oder Bezeichnung"
              autoFocus
              value={text}
              onChange={(event) => setText(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === 'Enter') {
                  event.preventDefault()
                  setTerm(text.trim())
                }
              }}
            />
            <Button disabled={text.trim() === ''} onClick={() => setTerm(text.trim())}>
              Suchen
            </Button>
          </div>
          {term !== '' && (
            <ResultList>
              {isFetching && <ResultMessage>Sucht …</ResultMessage>}
              {error && <ResultMessage tone="error">{(error as Error).message}</ResultMessage>}
              {!isFetching && !error && (data?.items.length ?? 0) === 0 && <ResultMessage>{onlyOpen ? 'Kein offenes Dossier gefunden.' : 'Kein Dossier gefunden.'}</ResultMessage>}
              {(data?.items ?? []).map((option) => (
                <ResultItem
                  key={option.id}
                  detail={option.customerName}
                  onClick={() => {
                    props.onPick({ id: option.id, number: option.number, name: option.name1 })
                    setSearching(false)
                    setText('')
                    setTerm('')
                  }}
                >
                  {[formatDossierNumber(option.number), option.name1].filter((part) => part !== '').join(' · ') || '(ohne Bezeichnung)'}
                </ResultItem>
              ))}
            </ResultList>
          )}
          {onlyOpen && <FieldHint>Nur offene, aktive Dossiers (R-71).</FieldHint>}
        </div>
      )}
    </div>
  )
}
