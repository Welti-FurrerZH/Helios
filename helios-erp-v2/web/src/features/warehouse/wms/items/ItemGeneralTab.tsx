import { useQuery } from '@tanstack/react-query'
import type { JSX, ReactNode } from 'react'
import { Checkbox, Field, FieldHint, FormGrid, Label, NumberInput, SectionTitle, Select, Textarea, TextInput } from '../../../../components/ui'
import { typeLookupQueryKey, typesApi } from '../../../systemadmin/types/typesApi'
import { catalogApi, manufacturerLabel, wmsCategoriesQueryKey, wmsGroupsQueryKey, wmsManufacturersQueryKey } from '../catalog/catalogApi'
import { formatWmsQuantity } from '../shared/wmsFormat'
import type { ItemDraft } from './itemDraft'
import { ItemPicturesPanel } from './ItemPicturesPanel'
import { unitTypeKey, type WmsItem, wmsItemLimits } from './wmsItemApi'

// Reiter «Allgemein» der Maske «Kundenartikel» (Original `WCTX/Item:486-708`; Entwurf 2.3, 2.12):
// links 40 % «Artikel» in der Reihenfolge des Originals (Lagerkunde, Bezeichnung, Artikelnr., 1. bis 4.
// Artikelnr., Hersteller, Gruppe, Kategorie, mit Serien-Nr., mit Asset-Nr., Aktiv, darunter Beschreibung;
// `Item.resolved.xml:517-550`), rechts oben «weitere Angaben» und «Mengen» nebeneinander, rechts unten
// «Bilder». Unsichtbare Felder des Originals (überschreibbar, Lieferant, Modell, Mitarbeiter Funktion,
// Fahrzeugtyp, Lagerbox, «drucken auf Materialschein») entfallen; Gewicht und Höchstbestand führt
// Teil 1, die Maske zeigt sie nicht (wie das Original) und gibt sie unverändert zurück. Gesperrte Mengen:
// Lagermenge und Reservierte Menge (WR-M12); Gesamt- und Kundenmenge liefert Teil 1 nicht (offen), eine
// «verfügbare Menge» hat das Original nicht. Arbeitsstand und Prüfung in `itemDraft.ts`.

export interface ItemGeneralTabProps {
  clientId: string
  /** Anzeige des Lagerkunden des Artikels (nach dem Anlegen nicht änderbar, WR-M10). */
  clientLabel: string
  /** Der geladene Artikel; `null` bei einem neuen. */
  item: WmsItem | null
  draft: ItemDraft
  onChange: (patch: Partial<ItemDraft>) => void
  fieldError: (property: string) => string | undefined
  /** Felder gesperrt (nichts gewählt, nur lesen, Speichern läuft). */
  disabled: boolean
  canEdit: boolean
  /** Neuer Stand nach dem Hinzufügen oder Löschen eines Bilds. */
  onItemChanged: (item: WmsItem) => void
  /** Platzhalter, solange kein Artikel gewählt ist. */
  emptyMessage?: ReactNode
}

function NumberField(props: { id: string; label: string; value: string; error?: string; locked?: boolean; onChange?: (value: string) => void }) {
  return (
    <>
      <Label htmlFor={props.id} className="whitespace-normal">
        {props.label}
      </Label>
      <Field error={props.error}>
        <NumberInput
          id={props.id}
          className="w-24"
          readOnly={props.locked}
          tabIndex={props.locked ? -1 : undefined}
          invalid={props.error !== undefined}
          value={props.value}
          onChange={(event) => props.onChange?.(event.target.value)}
        />
      </Field>
    </>
  )
}

export function ItemGeneralTab({ clientId, clientLabel, item, draft, onChange, fieldError, disabled, canEdit, onItemChanged }: ItemGeneralTabProps): JSX.Element {
  const groups = useQuery({ queryKey: wmsGroupsQueryKey(clientId), queryFn: () => catalogApi.groups(clientId), staleTime: 60_000 })
  const categories = useQuery({ queryKey: wmsCategoriesQueryKey(clientId), queryFn: () => catalogApi.categories(clientId), staleTime: 60_000 })
  const manufacturers = useQuery({ queryKey: wmsManufacturersQueryKey(clientId), queryFn: () => catalogApi.manufacturers(clientId), staleTime: 60_000 })
  const units = useQuery({ queryKey: typeLookupQueryKey(unitTypeKey), queryFn: () => typesApi.lookup(unitTypeKey), staleTime: 5 * 60_000 })

  const groupList = [...(groups.data ?? [])].sort((a, b) => a.name.de.localeCompare(b.name.de, 'de-CH'))
  const categoryList = [...(categories.data ?? [])].sort((a, b) => a.name.de.localeCompare(b.name.de, 'de-CH'))
  const manufacturerList = [...(manufacturers.data ?? [])].sort((a, b) => manufacturerLabel(a).localeCompare(manufacturerLabel(b), 'de-CH'))
  const serialLocked = item?.serialFlagLocked === true

  return (
    <div className="flex min-h-0 flex-1">
      {/* ---- links: «Artikel» ---- */}
      <section aria-labelledby="wms-item-article" className="w-[40%] min-w-[24rem] shrink-0 overflow-auto border-r border-line px-4 py-3">
        <SectionTitle id="wms-item-article">Artikel</SectionTitle>
        <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[auto_minmax(0,1fr)] gap-x-3 gap-y-1.5">
          <Label htmlFor="wms-item-client" required>
            Lagerkunde
          </Label>
          <Field
            error={fieldError('ClientId')}
            hint={item !== null ? 'nach dem Anlegen nicht änderbar; ein falsch zugeordneter Artikel wird gelöscht und neu angelegt' : undefined}
          >
            <TextInput id="wms-item-client" readOnly tabIndex={-1} value={clientLabel} />
          </Field>
          <Label htmlFor="wms-item-name" required>
            Bezeichnung
          </Label>
          <Field error={fieldError('Name')}>
            <TextInput
              id="wms-item-name"
              aria-required="true"
              maxLength={wmsItemLimits.name}
              invalid={fieldError('Name') !== undefined}
              value={draft.name}
              onChange={(event) => onChange({ name: event.target.value })}
            />
          </Field>
          <Label htmlFor="wms-item-number" required>
            Artikelnr.
          </Label>
          <Field error={fieldError('Number')}>
            <TextInput
              id="wms-item-number"
              aria-required="true"
              maxLength={wmsItemLimits.number}
              invalid={fieldError('Number') !== undefined}
              value={draft.number}
              onChange={(event) => onChange({ number: event.target.value })}
            />
          </Field>
          {(['number1', 'number2', 'number3', 'number4'] as const).map((field, index) => (
            <NumberRow key={field} index={index + 1} value={draft[field]} onChange={(value) => onChange({ [field]: value })} />
          ))}
          <Label htmlFor="wms-item-manufacturer">Hersteller</Label>
          <Select id="wms-item-manufacturer" value={draft.manufacturerId} onChange={(event) => onChange({ manufacturerId: event.target.value })}>
            <option value="">(keiner)</option>
            {draft.manufacturerId !== '' && !manufacturerList.some((entry) => entry.id === draft.manufacturerId) && (
              <option value={draft.manufacturerId}>(anderer Hersteller)</option>
            )}
            {manufacturerList.map((entry) => (
              <option key={entry.id} value={entry.id}>
                {manufacturerLabel(entry)}
              </option>
            ))}
          </Select>
          <Label htmlFor="wms-item-group" required>
            Gruppe
          </Label>
          <Field error={fieldError('GroupId')}>
            <Select
              id="wms-item-group"
              aria-required="true"
              invalid={fieldError('GroupId') !== undefined}
              value={draft.groupId}
              onChange={(event) => onChange({ groupId: event.target.value })}
            >
              <option value="">(bitte wählen)</option>
              {draft.groupId !== '' && !groupList.some((entry) => entry.id === draft.groupId) && <option value={draft.groupId}>(andere Gruppe)</option>}
              {groupList.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name.de}
                </option>
              ))}
            </Select>
          </Field>
          <Label htmlFor="wms-item-category">Kategorie</Label>
          <Field error={fieldError('CategoryId')}>
            <Select id="wms-item-category" value={draft.categoryId} onChange={(event) => onChange({ categoryId: event.target.value })}>
              <option value="">(keine)</option>
              {draft.categoryId !== '' && !categoryList.some((entry) => entry.id === draft.categoryId) && (
                <option value={draft.categoryId}>(andere Kategorie)</option>
              )}
              {categoryList.map((entry) => (
                <option key={entry.id} value={entry.id}>
                  {entry.name.de}
                </option>
              ))}
            </Select>
          </Field>
          <span />
          <Field error={fieldError('HasSerialNumbers')} hint={serialLocked ? 'gesperrt: der Artikel hat Seriennummern oder Bestand' : undefined}>
            <Checkbox
              label="mit Serien-Nr. Ja/Nein"
              fieldHeight
              disabled={serialLocked}
              checked={draft.hasSerialNumbers}
              onChange={(checked) => onChange({ hasSerialNumbers: checked })}
            />
          </Field>
          <span />
          <Checkbox label="mit Asset-Nr." fieldHeight checked={draft.hasAssetNumber} onChange={(checked) => onChange({ hasAssetNumber: checked })} />
          <span />
          <Checkbox label="Aktiv" fieldHeight checked={draft.isActive} onChange={(checked) => onChange({ isActive: checked })} />
          <Label htmlFor="wms-item-description" stacked className="col-span-2 mt-1">
            Beschreibung
          </Label>
          <Textarea
            id="wms-item-description"
            className="col-span-2"
            rows={4}
            maxLength={wmsItemLimits.longText}
            value={draft.description}
            onChange={(event) => onChange({ description: event.target.value })}
          />
        </FormGrid>
      </section>

      {/* ---- rechts: «weitere Angaben», «Mengen», «Bilder» ---- */}
      <div className="flex min-w-0 flex-1 flex-col">
        <div className="grid max-h-[62%] shrink-0 grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-x-6 overflow-auto border-b border-line px-4 py-3">
          <section aria-labelledby="wms-item-more">
            <SectionTitle id="wms-item-more">weitere Angaben</SectionTitle>
            <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[auto_minmax(0,1fr)] gap-x-3 gap-y-1.5">
              <Label htmlFor="wms-item-color">Farbe</Label>
              <TextInput id="wms-item-color" maxLength={wmsItemLimits.shortText} value={draft.color} onChange={(event) => onChange({ color: event.target.value })} />
              <Label htmlFor="wms-item-material">Material</Label>
              <TextInput id="wms-item-material" maxLength={wmsItemLimits.shortText} value={draft.material} onChange={(event) => onChange({ material: event.target.value })} />
              <Label htmlFor="wms-item-owner">Besitzer</Label>
              <TextInput id="wms-item-owner" maxLength={wmsItemLimits.shortText} value={draft.owner} onChange={(event) => onChange({ owner: event.target.value })} />
              <NumberField id="wms-item-price" label="Preis" value={draft.price} error={fieldError('Price')} onChange={(value) => onChange({ price: value })} />
              <span />
              <Checkbox label="FIFO Artikel" fieldHeight checked={draft.isFifo} onChange={(checked) => onChange({ isFifo: checked })} />
              <span />
              <Checkbox label="Artikel mit Chargen-Nr." fieldHeight checked={draft.isLot} onChange={(checked) => onChange({ isLot: checked })} />
            </FormGrid>
          </section>
          <section aria-labelledby="wms-item-quantities">
            <SectionTitle id="wms-item-quantities">Mengen</SectionTitle>
            <FormGrid as="fieldset" disabled={disabled} className="grid-cols-[auto_minmax(0,1fr)] gap-x-3 gap-y-1.5">
              <Label htmlFor="wms-item-unit">Mengeneinheit</Label>
              <Select id="wms-item-unit" className="w-40" value={draft.unitNumber} onChange={(event) => onChange({ unitNumber: event.target.value })}>
                <option value="">(keine)</option>
                {draft.unitNumber !== '' && !(units.data ?? []).some((entry) => String(entry.number) === draft.unitNumber) && (
                  <option value={draft.unitNumber}>Einheit {draft.unitNumber}</option>
                )}
                {(units.data ?? []).map((entry) => (
                  <option key={entry.id} value={String(entry.number)}>
                    {entry.name}
                  </option>
                ))}
              </Select>
              <NumberField id="wms-item-stock" label="Lagermenge" locked value={item === null ? '' : formatWmsQuantity(item.inStock)} />
              <NumberField id="wms-item-reserved" label="Reservierte Menge" locked value={item === null ? '' : formatWmsQuantity(item.reserved)} />
              <NumberField id="wms-item-volume" label="Volumen (m³)" value={draft.volume} error={fieldError('Volume')} onChange={(value) => onChange({ volume: value })} />
              <NumberField id="wms-item-min" label="Mindestmenge" value={draft.minQuantity} error={fieldError('MinQuantity')} onChange={(value) => onChange({ minQuantity: value })} />
              <NumberField
                id="wms-item-pallet"
                label="Menge auf Palette"
                value={draft.quantityOnPallet}
                error={fieldError('QuantityOnPallet')}
                onChange={(value) => onChange({ quantityOnPallet: value })}
              />
              <NumberField id="wms-item-box" label="Menge in Box" value={draft.quantityInBox} error={fieldError('QuantityPerBox')} onChange={(value) => onChange({ quantityInBox: value })} />
              <NumberField id="wms-item-length" label="Länge" value={draft.length} error={fieldError('Length')} onChange={(value) => onChange({ length: value })} />
              <NumberField id="wms-item-width" label="Breite" value={draft.width} error={fieldError('Width')} onChange={(value) => onChange({ width: value })} />
              <NumberField id="wms-item-height" label="Höhe" value={draft.height} error={fieldError('Height')} onChange={(value) => onChange({ height: value })} />
            </FormGrid>
            {fieldError('Input') !== undefined && <FieldHint tone="error">{fieldError('Input')}</FieldHint>}
          </section>
        </div>
        <ItemPicturesPanel item={item} canEdit={canEdit && !disabled} onItemChanged={onItemChanged} />
      </div>
    </div>
  )
}

function NumberRow({ index, value, onChange }: { index: number; value: string; onChange: (value: string) => void }) {
  const id = `wms-item-number${index}`
  return (
    <>
      <Label htmlFor={id}>{index}. Artikelnr.</Label>
      <TextInput id={id} maxLength={wmsItemLimits.number} value={value} onChange={(event) => onChange(event.target.value)} />
    </>
  )
}
