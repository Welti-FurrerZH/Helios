import { Badge, Field, FormGrid, Label, ListMessage, NumberInput, Pager, ScrollArea, Textarea, TextInput } from '../../../../components/ui'
import { formatQuantity, storageLimits } from '../shared/storageFormat'
import type { GoodField, GoodView } from './goodsApi'

// Reiter «Position» der Maske «Güter» (Original Reiter `Position`; Entwurf Kundenlager 2.7, 5.8): das
// gewählte Gut als Formular – links die Felder in der Reihenfolge des Originals (Nr., Etiketten-Nr.,
// Beschreibung, Menge, Menge (Rücknahme), Saldo, Eigentümer, Ersteinlagerung, Nettogewicht), rechts
// «Bemerkungen» über die ganze Höhe. Die Eingaben sind dieselben wie in der Liste und werden mit
// «Speichern» der Werkzeugleiste gespeichert. Die Felder für Zoll und Fine Art entfallen (W-KL-02, W-KL-03).

interface ActionsProps {
  /** Stelle des gewählten Guts auf der Seite (ab 0); -1 ohne Wahl. */
  index: number
  /** Güter auf der Seite. */
  count: number
  onStep: (index: number) => void
}

/** Blättern durch die Güter der Seite; steht in der Zeile der Reiter. */
export function GoodPositionActions({ index, count, onStep }: ActionsProps) {
  return (
    <Pager
      page={index + 1}
      totalPages={count}
      label={count === 0 ? 'Kein Gut' : index < 0 ? `${count} ${count === 1 ? 'Gut' : 'Güter'}` : `Gut ${index + 1} von ${count}`}
      busy={count === 0}
      onPrevious={() => onStep(Math.max(0, index - 1))}
      onNext={() => onStep(Math.min(count - 1, index + 1))}
    />
  )
}

interface Props {
  view: GoodView | null
  /** Ein Kunde ist gewählt. */
  loaded: boolean
  loading: boolean
  canEdit: boolean
  busy: boolean
  onChange: (id: string, field: GoodField, text: string) => void
}

export function GoodPositionTab({ view, loaded, loading, canEdit, busy, onChange }: Props) {
  if (view === null) {
    return (
      <ScrollArea>
        {loading ? (
          <ListMessage dense loading>
            Lädt …
          </ListMessage>
        ) : (
          <ListMessage dense>{loaded ? 'Bitte im Reiter «Liste» ein Gut wählen.' : 'Bitte oben einen Kunden wählen.'}</ListMessage>
        )}
      </ScrollArea>
    )
  }

  const { good, values, errors } = view
  const set = (field: GoodField) => (text: string) => onChange(good.id, field, text)
  const quantityHint = good.canChangeQuantity ? undefined : `An Lager${good.locationPath === '' ? '' : ` (${good.locationPath})`}: Die Menge lässt sich nicht ändern.`

  return (
    <ScrollArea>
      <div className="flex min-h-full flex-wrap items-stretch gap-x-8 gap-y-4 px-4 py-3">
        <FormGrid as="fieldset" disabled={busy} className="max-w-[40rem] min-w-[22rem] flex-1 content-start grid-cols-[9.5rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
          <Label htmlFor="good-position-number">Nr.</Label>
          <div className="flex min-w-0 items-center gap-2">
            <TextInput id="good-position-number" className="w-32 text-right tabular-nums" readOnly value={String(good.uniqueNumber)} />
            {good.isCrate && <Badge>Kiste</Badge>}
            {good.isStored && <Badge tone="success">an Lager</Badge>}
          </div>
          <Field label="Etiketten-Nr." htmlFor="good-position-label" error={errors.labelNumber}>
            <TextInput
              id="good-position-label"
              inputMode="numeric"
              className="w-32 text-right tabular-nums"
              maxLength={9}
              readOnly={!canEdit}
              invalid={errors.labelNumber !== undefined}
              value={values.labelNumber}
              onChange={(event) => set('labelNumber')(event.target.value)}
            />
          </Field>
          <Field label="Beschreibung" htmlFor="good-position-description" error={errors.description}>
            <TextInput
              id="good-position-description"
              maxLength={storageLimits.description}
              readOnly={!canEdit}
              invalid={errors.description !== undefined}
              value={values.description}
              onChange={(event) => set('description')(event.target.value)}
            />
          </Field>
          <Field label="Menge" htmlFor="good-position-quantity" error={errors.quantity} hint={quantityHint}>
            <NumberInput
              id="good-position-quantity"
              className="w-32"
              readOnly={!canEdit || !good.canChangeQuantity}
              invalid={errors.quantity !== undefined}
              value={good.canChangeQuantity ? values.quantity : formatQuantity(good.quantity)}
              onChange={(event) => set('quantity')(event.target.value)}
            />
          </Field>
          <Label htmlFor="good-position-returned">Menge (Rücknahme)</Label>
          <NumberInput id="good-position-returned" className="w-32" readOnly value={formatQuantity(good.returnedQuantity)} />
          <Label htmlFor="good-position-balance">Saldo</Label>
          <NumberInput id="good-position-balance" className="w-32" readOnly value={formatQuantity(good.balance)} />
          <Field label="Eigentümer" htmlFor="good-position-owner" error={errors.owner}>
            <TextInput
              id="good-position-owner"
              maxLength={storageLimits.owner}
              readOnly={!canEdit}
              invalid={errors.owner !== undefined}
              value={values.owner}
              onChange={(event) => set('owner')(event.target.value)}
            />
          </Field>
          <Field label="Ersteinlagerung" htmlFor="good-position-stored-since" error={errors.storedSince}>
            <TextInput id="good-position-stored-since" type="date" className="w-40" readOnly={!canEdit} value={values.storedSince} onChange={(event) => set('storedSince')(event.target.value)} />
          </Field>
          <Field label="Nettogewicht" htmlFor="good-position-net-weight" error={errors.netWeight}>
            <NumberInput
              id="good-position-net-weight"
              className="w-32"
              readOnly={!canEdit}
              invalid={errors.netWeight !== undefined}
              value={values.netWeight}
              onChange={(event) => set('netWeight')(event.target.value)}
            />
          </Field>
        </FormGrid>
        <div className="flex min-h-48 min-w-[20rem] flex-1 flex-col">
          <Label htmlFor="good-position-remarks" stacked strong>
            Bemerkungen
          </Label>
          <Textarea
            id="good-position-remarks"
            className="min-h-32 flex-1 resize-none"
            maxLength={storageLimits.remarks}
            readOnly={!canEdit}
            disabled={busy}
            invalid={errors.remarks !== undefined}
            value={values.remarks}
            onChange={(event) => set('remarks')(event.target.value)}
          />
        </div>
      </div>
    </ScrollArea>
  )
}
