import { useQuery } from '@tanstack/react-query'
import { useMemo, useRef, useState } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FormGrid, Label, NumberInput, ResultItem, ResultList, ResultMessage, SearchInput, Select, TextInput } from '../../../components/ui'
import { formatOrderNumber } from '../../../lib/orderNumber'
import { itemApi, type ItemLanguage, type ItemOption, itemOptionsQueryKey } from '../../item/items/itemApi'
import { itemPriceApi } from '../../item/prices/itemPriceApi'
import type { TypeValueItem } from '../../systemadmin/types/typesApi'
import { decimalOr0, decimalText, kindOfItem, parseDecimal } from './invoiceDrafts'
import { lineKindLabel, useVatOptions, vatOptionLabel } from './invoiceOptions'
import { invoiceLimits, type InvoiceLineInput, lineOrigins } from './invoiceTypes'

// Dialog «Neue Rechnungsposition erstellen» (Original `dlgInvoiceDetail`, XI:689-720, R-27):
// «Auftr.-Nr.» (der gewählten Position), «Artikel»*, «Typ» (aus der Artikelgruppe), «Preis» (Vorgabe:
// Preis der Artikelliste), «Rabatt», «MwSt.»* (Vorgabe: Code des Kopfs, R-40) mit Satz und
// «überschreibbarer Text» (nur bei überschreibbarem Artikel). Menge und Stunden/Periode stehen auf 0,
// bis der Benutzer sie in der Liste eingibt. Hilfsartikel stehen nicht zur Wahl (R-28).

/** Auftrag, Etappe und Dokument der gewählten Position (R-27). */
export interface LineContext {
  orderId: string | null
  orderNumber: number
  orderReference: string
  orderTaskId: string | null
  documentNumber: number
  serviceDate: string | null
}

interface Props {
  context: LineContext
  /** MwSt.-Code des Kopfs. */
  vatCodeId: string | null
  vatDate: string
  language: string
  /** Für die Preisabfrage (R-23): Preisliste des Kunden, sonst die des Bereichs; Kurs der Rechnung. */
  priceListId: string | null
  fallbackPriceListId: string | null
  exchangeRate: number
  itemGroupTypes: readonly TypeValueItem[]
  onClose: () => void
  onAdd: (line: InvoiceLineInput) => void
}

const languages: readonly ItemLanguage[] = ['de', 'fr', 'it', 'en']

export function InvoiceLineDialog(props: Props) {
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [item, setItem] = useState<ItemOption | null>(null)
  const [price, setPrice] = useState('0.00')
  const [discount, setDiscount] = useState('0.00')
  const [vatCodeId, setVatCodeId] = useState(props.vatCodeId ?? '')
  const [overwrite, setOverwrite] = useState('')
  const [problem, setProblem] = useState<string | null>(null)
  const [pricing, setPricing] = useState(false)
  const vatOptions = useVatOptions(props.vatDate)
  const language = (languages as readonly string[]).includes(props.language) ? (props.language as ItemLanguage) : 'de'
  const filter = useMemo(() => ({ search: term, pageSize: 20, language }), [term, language])
  const { data, isFetching, error } = useQuery({ queryKey: itemOptionsQueryKey(filter), queryFn: () => itemApi.options(filter), enabled: term !== '' })
  const kind = item === null ? null : kindOfItem(item.groupTypeNumber, item.isWarehouseRent)
  const rate = vatOptions.find((option) => option.vatCodeId === vatCodeId)?.percentage ?? null

  // Laufnummer der Preisabfrage: Nur die Antwort zur zuletzt gewählten Artikelwahl gilt; eine
  // spätere Antwort zu einem früher gewählten Artikel setzt weder den Preis noch gibt sie «Ok» frei.
  const pickSeq = useRef(0)

  const changeItem = () => {
    pickSeq.current += 1
    setItem(null)
    setPricing(false)
  }

  const pick = async (option: ItemOption) => {
    pickSeq.current += 1
    const seq = pickSeq.current
    setItem(option)
    setText('')
    setTerm('')
    setOverwrite(option.isOverwritable ? option.name : '')
    setProblem(null)
    setPricing(true)
    let unitPrice = 0
    try {
      // Vorgabe «Preis der Artikelliste» (R-27) am Stichtag der Position.
      const quote = await itemPriceApi.lookup({
        itemId: option.id,
        date: props.context.serviceDate ?? props.vatDate,
        priceListId: props.priceListId ?? undefined,
        fallbackPriceListId: props.fallbackPriceListId ?? undefined,
        exchangeRate: props.exchangeRate,
      })
      unitPrice = quote.hasPrice ? quote.unitPrice : 0
    } catch {
      // Ohne Preis bleibt 0; der Benutzer gibt ihn ein.
      unitPrice = 0
    }
    if (seq !== pickSeq.current) {
      return
    }
    setPrice(decimalText(unitPrice))
    setPricing(false)
  }

  const submit = () => {
    if (item === null) {
      setProblem('Bitte den Artikel wählen.')
      return
    }
    if (vatCodeId === '') {
      setProblem('Bitte den MwSt.-Code wählen.')
      return
    }
    const priceValue = parseDecimal(price)
    if (priceValue === null || priceValue < 0) {
      setProblem('Der Preis muss eine Zahl ab 0 sein.')
      return
    }
    const name = item.isOverwritable && overwrite.trim() !== '' ? overwrite.trim() : item.name
    props.onAdd({
      id: null,
      origin: lineOrigins.manual,
      orderId: props.context.orderId,
      orderNumber: props.context.orderNumber,
      orderReference: props.context.orderReference,
      orderTaskId: props.context.orderTaskId,
      documentNumber: props.context.documentNumber,
      orderPositionId: null,
      itemId: item.id,
      itemNumber: item.number,
      itemName: name,
      unitNumber: item.unitNumber,
      isOverwritable: item.isOverwritable,
      isDiscountAllowed: item.isDiscountAllowed,
      isFlatPrice: item.isFlatPrice,
      kind,
      textBlock: '',
      ledgerAccountId: item.ledgerAccountDomesticId,
      ledgerAccountNumber: '',
      quantity: 0,
      factor: 0,
      unitPrice: priceValue,
      unitPriceForeign: 0,
      isForeignPriceLeading: false,
      discountPercent: decimalOr0(discount),
      vatCodeId,
      serviceDate: props.context.serviceDate,
      dateFrom: null,
      dateTo: null,
      isFinalInvoice: false,
      hasReturns: false,
      periods: [],
    })
  }

  return (
    <Dialog title="Neue Rechnungsposition erstellen" onClose={props.onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          submit()
        }}
      >
        {problem && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{problem}</p>
          </Banner>
        )}
        <FormGrid className="grid-cols-[9rem_minmax(0,1fr)] items-center">
          <Label htmlFor="invoice-line-new-order">Auftr.-Nr.</Label>
          <TextInput id="invoice-line-new-order" readOnly className="w-32" value={formatOrderNumber(props.context.orderNumber)} />

          <Label htmlFor="invoice-line-new-item" required>
            Artikel
          </Label>
          <div className="min-w-0">
            {item !== null && (
              <div className="mb-1.5 flex items-center gap-2">
                <TextInput readOnly aria-label="Gewählter Artikel" className="min-w-0 flex-1" value={`${item.number} ${item.name}`} />
                <Button size="sm" onClick={changeItem}>
                  Ändern
                </Button>
              </div>
            )}
            {item === null && (
              <>
                <div className="flex gap-2">
                  <SearchInput
                    id="invoice-line-new-item"
                    type="search"
                    autoFocus
                    aria-required="true"
                    placeholder="Artikel-Nr. oder Bezeichnung"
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
                    {!isFetching && !error && (data?.items.length ?? 0) === 0 && <ResultMessage>Kein Artikel gefunden.</ResultMessage>}
                    {(data?.items ?? []).map((option) => (
                      <ResultItem key={option.id} detail={option.number} onClick={() => void pick(option)}>
                        {option.name || '(ohne Bezeichnung)'}
                      </ResultItem>
                    ))}
                  </ResultList>
                )}
              </>
            )}
          </div>

          <Label htmlFor="invoice-line-new-kind">Typ</Label>
          <TextInput id="invoice-line-new-kind" readOnly value={lineKindLabel(props.itemGroupTypes, kind)} />

          <Label htmlFor="invoice-line-new-price">Preis</Label>
          <NumberInput id="invoice-line-new-price" className="w-36" value={pricing ? '' : price} placeholder={pricing ? 'Lädt …' : undefined} onChange={(event) => setPrice(event.target.value)} />

          <Label htmlFor="invoice-line-new-discount">Rabatt</Label>
          <NumberInput id="invoice-line-new-discount" className="w-36" value={discount} onChange={(event) => setDiscount(event.target.value)} />

          <Label htmlFor="invoice-line-new-vat" required>
            MwSt.
          </Label>
          <div className="flex items-center gap-2">
            <Select id="invoice-line-new-vat" aria-required="true" className="min-w-0 flex-1" value={vatCodeId} onChange={(event) => setVatCodeId(event.target.value)}>
              <option value="">(bitte wählen)</option>
              {vatOptions.map((option) => (
                <option key={option.vatCodeId} value={option.vatCodeId}>
                  {vatOptionLabel(option)}
                </option>
              ))}
            </Select>
            <NumberInput aria-label="Satz in Prozent" readOnly className="w-20" value={rate === null ? '' : rate.toFixed(2)} />
          </div>

          <Label htmlFor="invoice-line-new-text">überschreibbarer Text</Label>
          <Field hint={item !== null && !item.isOverwritable ? 'Der Artikel ist nicht überschreibbar.' : undefined}>
            <TextInput
              id="invoice-line-new-text"
              disabled={item === null || !item.isOverwritable}
              maxLength={invoiceLimits.itemName}
              value={overwrite}
              onChange={(event) => setOverwrite(event.target.value)}
            />
          </Field>
        </FormGrid>
        <DialogActions>
          <Button onClick={props.onClose}>Abbrechen</Button>
          <Button type="submit" variant="primary" disabled={pricing}>
            Ok
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
