import { useState } from 'react'
import {
  Badge,
  Button,
  CellButton,
  Checkbox,
  Dialog,
  DialogActions,
  Label,
  ListMessage,
  NumberInput,
  ScrollArea,
  SearchInput,
  Table,
  TableHead,
  Td,
  Th,
  Tr,
} from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { LocationPicker, type LocationChoice } from '../shared/LocationPicker'
import { formatInstantDate, formatQuantity, goodCaption, labelText } from '../shared/storageFormat'

// Reiter «Güter» der Maske «Kundenlager» (Original `dgrGoods` mit `GoodsStrip`; Entwurf Kundenlager 2.7,
// 5.4 bis 5.6). Leiste in der Reihenfolge des Originals: «Auswahl», «Speichern», «Buchung», Schnellsuche,
// «Lagerort» mit Auswahl und «Übernehmen», «Teilauslagerung». In der Zeile änderbar sind der Lagerort (Klick
// auf die Zelle) und das Nettogewicht (in der gewählten Zeile); gespeichert wird erst mit «Speichern».
// Häkchen markieren mehrere Zeilen für «Übernehmen» und «Teilauslagerung»; ohne Häkchen gilt die gewählte
// Zeile. Beide treffen nur Zeilen, die die Schnellsuche zeigt (`goodsTargets.ts`). Die Spalten für Zoll und
// Fine Art entfallen (W-KL-02, W-KL-03); «Status» ist das Kennzeichen «an Lager» / «neu» (W-KL-10).

/** Zeile der Gütertabelle: Gut des Auftrags oder aus der «Auswahl», mit den Eingaben der Maske. */
export interface GoodRow {
  id: string
  uniqueNumber: number
  labelNumber: number | null
  quantity: number
  /** Rücknahme und Saldo; `null` bei einem Gut aus der «Auswahl» (noch nicht eingelagert). */
  returnedQuantity: number | null
  balance: number | null
  owner: string
  description: string
  remarks: string
  storedSince: string | null
  createdBy: string
  createdAt: string | null
  modifiedBy: string | null
  modifiedAt: string | null
  version: number
  /** Lagermiete-Zeile, an der das Gut hängt. */
  rentAccountLineId: string | null
  /** Aus der «Auswahl», noch nicht eingelagert. */
  isNew: boolean
  /** Laut Server an Lager (mit Lagerort). */
  isStored: boolean
  /** Lagerort der Zeile: der geänderte, sonst der gespeicherte. */
  location: LocationChoice | null
  locationChanged: boolean
  /** Nettogewicht, wie es im Feld steht. */
  netWeightText: string
  /** Gelesenes Nettogewicht; `null`, wenn die Eingabe keine Zahl ist. */
  netWeight: number | null
  netWeightChanged: boolean
}

/** Die Zeile geht mit «Speichern» an den Server. */
export const isChangedRow = (row: GoodRow): boolean => row.isNew || row.locationChanged || row.netWeightChanged

const noRight = 'Verlangt das Recht «Kundenlager ändern».'

interface ActionsProps {
  canEdit: boolean
  busy: boolean
  /** Ein Auftrag ist geladen. */
  loaded: boolean
  changedCount: number
  /** Gewählte Zeile, sofern die Schnellsuche sie zeigt. */
  current: GoodRow | null
  /** Sichtbare Zeilen, auf die «Übernehmen» wirkt (angehakte, sonst die gewählte). */
  targetCount: number
  /** Davon an Lager und ohne offene Änderung: Ziel der «Teilauslagerung». */
  storedTargetCount: number
  search: string
  onSearch: (text: string) => void
  barLocation: LocationChoice | null
  onBarLocation: (location: LocationChoice | null) => void
  onSelect: () => void
  onSave: () => void
  onBook: () => void
  onApply: () => void
  onPartialRemoval: () => void
}

/** Schaltflächen des Reiters «Güter»; stehen in der Zeile der Reiter. */
export function StoredGoodsActions({
  canEdit,
  busy,
  loaded,
  changedCount,
  current,
  targetCount,
  storedTargetCount,
  search,
  onSearch,
  barLocation,
  onBarLocation,
  onSelect,
  onSave,
  onBook,
  onApply,
  onPartialRemoval,
}: ActionsProps) {
  const locked = !canEdit || busy || !loaded
  return (
    <>
      <Button size="sm" icon="check" onClick={onSelect} disabled={locked} title={!canEdit ? noRight : 'Güter des Kunden wählen, die nicht an Lager sind'}>
        Auswahl
      </Button>
      <Button
        size="sm"
        icon="save"
        variant={changedCount > 0 ? 'primary' : 'secondary'}
        onClick={onSave}
        disabled={locked || changedCount === 0}
        title={!canEdit ? noRight : changedCount === 0 ? 'Keine neue oder geänderte Zeile.' : 'Neue und geänderte Zeilen einlagern bzw. umlagern (Ctrl+S)'}
      >
        Speichern
      </Button>
      <Button
        size="sm"
        onClick={onBook}
        disabled={locked || current === null || current.isNew || !current.isStored}
        title={!canEdit ? noRight : 'Einlagerung oder Auslagerung am gewählten Gut buchen (nur Güter an Lager)'}
      >
        Buchung
      </Button>
      <SearchInput
        type="search"
        aria-label="Güter durchsuchen"
        placeholder="Suchen"
        className="w-36"
        value={search}
        disabled={!loaded}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Label htmlFor="storage-bar-location" className="shrink-0">
        Lagerort
      </Label>
      <LocationPicker inputId="storage-bar-location" label="Lagerort" floating className="w-60" disabled={locked} value={barLocation} onChange={onBarLocation} />
      <Button
        size="sm"
        icon="check"
        onClick={onApply}
        disabled={locked || barLocation === null || targetCount === 0}
        title={!canEdit ? noRight : 'Setzt den Lagerort der angehakten sichtbaren Zeilen (ohne Häkchen: der gewählten Zeile)'}
      >
        Übernehmen
      </Button>
      <Button
        size="sm"
        onClick={onPartialRemoval}
        disabled={locked || storedTargetCount === 0}
        title={!canEdit ? noRight : 'Lagert die angehakten sichtbaren Güter an Lager aus (ohne Häkchen: das gewählte Gut); die Rückfrage nennt sie'}
      >
        Teilauslagerung
      </Button>
    </>
  )
}

interface Props {
  rows: readonly GoodRow[]
  /** Ein Auftrag ist geladen. */
  loaded: boolean
  loading: boolean
  canEdit: boolean
  busy: boolean
  /** Es gibt Güter, aber keines passt zur Schnellsuche. */
  filtered: boolean
  currentId: string | null
  marked: ReadonlySet<string>
  onCurrent: (id: string) => void
  onToggle: (id: string, on: boolean) => void
  onToggleAll: (on: boolean) => void
  /** Setzt den Lagerort einer Zeile; `undefined` stellt den gespeicherten wieder her. */
  onLocation: (id: string, location: LocationChoice | null | undefined) => void
  onNetWeight: (id: string, text: string) => void
  /** Nimmt ein Gut der «Auswahl» wieder aus der Tabelle. */
  onDropNew: (id: string) => void
}

export function StoredGoodsTab({ rows, loaded, loading, canEdit, busy, filtered, currentId, marked, onCurrent, onToggle, onToggleAll, onLocation, onNetWeight, onDropNew }: Props) {
  const [locationFor, setLocationFor] = useState<GoodRow | null>(null)
  const markedHere = rows.filter((row) => marked.has(row.id)).length

  return (
    <ScrollArea>
      <Table dense singleLine className="min-w-[126rem]">
        <TableHead>
          <tr>
            <Th className="w-9">
              <Checkbox
                aria-label="Alle Güter anhaken"
                checked={rows.length > 0 && markedHere === rows.length}
                indeterminate={markedHere > 0 && markedHere < rows.length}
                disabled={rows.length === 0}
                onChange={onToggleAll}
              />
            </Th>
            <Th numeric className="w-20">
              Nr.
            </Th>
            <Th numeric className="w-24">
              Etiketten-Nr.
            </Th>
            <Th numeric className="w-20">
              Menge
            </Th>
            <Th numeric className="w-40">
              Menge (Rücknahme)
            </Th>
            <Th numeric className="w-20">
              Saldo
            </Th>
            <Th>Lagerort</Th>
            <Th numeric className="w-28">
              Nettogewicht
            </Th>
            <Th className="w-36">Eigentümer</Th>
            <Th>Beschreibung</Th>
            <Th className="w-56">Bemerkungen</Th>
            <Th className="w-28">Ersteinlagerung</Th>
            <Th className="w-28">CRE</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-28">MOD</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-36">Status</Th>
          </tr>
        </TableHead>
        <tbody>
          {rows.map((row) => {
            const isCurrent = row.id === currentId
            const isMarked = marked.has(row.id)
            const caption = goodCaption(row)
            const weightInvalid = row.netWeight === null
            return (
              <Tr key={row.id} selected={isCurrent} tone={weightInvalid ? 'invalid' : isChangedRow(row) ? 'changed' : undefined} focusable onClick={() => onCurrent(row.id)}>
                <Td>
                  <Checkbox aria-label={`${caption} anhaken`} checked={isMarked} onClick={(event) => event.stopPropagation()} onChange={(on) => onToggle(row.id, on)} />
                </Td>
                <Td numeric>{row.uniqueNumber}</Td>
                <Td numeric>{labelText(row.labelNumber)}</Td>
                <Td numeric>{formatQuantity(row.quantity)}</Td>
                <Td numeric>{row.returnedQuantity === null ? '' : formatQuantity(row.returnedQuantity)}</Td>
                <Td numeric>{row.balance === null ? '' : formatQuantity(row.balance)}</Td>
                {canEdit ? (
                  <Td flush tone={row.locationChanged || (row.isNew && row.location !== null) ? 'changed' : undefined}>
                    <CellButton
                      disabled={busy}
                      title={row.location === null ? 'Lagerort wählen' : `${row.location.path} – ändern`}
                      onClick={() => {
                        onCurrent(row.id)
                        setLocationFor(row)
                      }}
                    >
                      {row.location === null ? <span className="text-ink-subtle">(Lagerort wählen)</span> : row.location.path}
                    </CellButton>
                  </Td>
                ) : (
                  <Td>{row.location?.path ?? ''}</Td>
                )}
                {canEdit && isCurrent ? (
                  <Td tone={row.netWeightChanged ? 'changed' : undefined}>
                    <NumberInput
                      aria-label={`Nettogewicht ${caption}`}
                      className="text-right"
                      value={row.netWeightText}
                      invalid={weightInvalid}
                      disabled={busy}
                      title={weightInvalid ? 'Das Nettogewicht ist keine Zahl (höchstens zwei Nachkommastellen).' : undefined}
                      onClick={(event) => event.stopPropagation()}
                      onChange={(event) => onNetWeight(row.id, event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td numeric tone={weightInvalid ? 'invalid' : row.netWeightChanged ? 'changed' : undefined}>
                    {row.netWeight === null ? row.netWeightText : formatQuantity(row.netWeight)}
                  </Td>
                )}
                <Td>{row.owner}</Td>
                <Td>{row.description}</Td>
                <Td>{row.remarks}</Td>
                <Td className="tabular-nums">{row.storedSince === null ? '' : formatDate(row.storedSince)}</Td>
                <Td>{row.createdBy}</Td>
                <Td className="tabular-nums">{formatInstantDate(row.createdAt)}</Td>
                <Td>{row.modifiedBy ?? ''}</Td>
                <Td className="tabular-nums">{formatInstantDate(row.modifiedAt)}</Td>
                <Td>
                  {row.isNew ? (
                    <span className="flex items-center gap-1.5">
                      <Badge tone="warning">neu</Badge>
                      <Button
                        size="sm"
                        variant="ghost"
                        icon="close"
                        aria-label={`${caption} aus der Tabelle nehmen`}
                        title="Aus der Tabelle nehmen (nicht einlagern)"
                        disabled={busy}
                        onClick={(event) => {
                          event.stopPropagation()
                          onDropNew(row.id)
                        }}
                      />
                    </span>
                  ) : row.isStored ? (
                    <Badge tone="success">an Lager</Badge>
                  ) : (
                    <Badge>nicht an Lager</Badge>
                  )}
                </Td>
              </Tr>
            )
          })}
        </tbody>
      </Table>
      {loading && (
        <ListMessage dense loading>
          Lädt …
        </ListMessage>
      )}
      {loaded && !loading && rows.length === 0 && (
        <ListMessage dense>{filtered ? 'Kein Gut passt zur Suche.' : 'Keine Güter. Mit «Auswahl» Güter des Kunden wählen und mit «Speichern» einlagern.'}</ListMessage>
      )}

      {locationFor !== null && (
        <GoodLocationDialog
          row={locationFor}
          onCancel={() => setLocationFor(null)}
          onConfirm={(location) => {
            onLocation(locationFor.id, location)
            setLocationFor(null)
          }}
        />
      )}
    </ScrollArea>
  )
}

interface LocationDialogProps {
  row: GoodRow
  onCancel: () => void
  onConfirm: (location: LocationChoice | undefined) => void
}

/** Lagerort einer Zeile wählen; «Zurücksetzen» stellt den gespeicherten Ort wieder her. */
function GoodLocationDialog({ row, onCancel, onConfirm }: LocationDialogProps) {
  const [choice, setChoice] = useState<LocationChoice | null>(row.location)
  return (
    <Dialog title="Lagerort" size="md" onClose={onCancel}>
      <p className="truncate text-ink-muted" title={goodCaption(row)}>
        {goodCaption(row)}
      </p>
      <LocationPicker label="Lagerort" value={choice} onChange={setChoice} autoFocus />
      <DialogActions>
        {row.locationChanged && !row.isNew && (
          <Button variant="ghost" className="mr-auto" onClick={() => onConfirm(undefined)}>
            Zurücksetzen
          </Button>
        )}
        <Button onClick={onCancel}>Abbrechen</Button>
        <Button variant="primary" disabled={choice === null} onClick={() => choice !== null && onConfirm(choice)}>
          Ok
        </Button>
      </DialogActions>
    </Dialog>
  )
}
