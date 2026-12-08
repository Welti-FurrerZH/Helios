import { Badge, Button, CellButton, Checkbox, ListMessage, NumberInput, Pager, ScrollArea, SearchInput, Table, TableHead, Td, TextInput, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatQuantity, goodCaption, storageLimits } from '../shared/storageFormat'
import type { GoodField, GoodView } from './goodsApi'

// Reiter «Liste» der Maske «Güter» (Original `dgrGoods` mit `GoodsStrip`; Entwurf Kundenlager 2.7, 5.8): die
// Güter des Kunden als Eingabetabelle, auf dem Server gesucht und geblättert. Leiste in der Reihenfolge des
// Originals: Blättern, Suchen, «Güter zu neuem Kunden transferieren». Änderbar sind Etiketten-Nr., Menge
// (nur solange das Gut nicht an Lager ist, A-KL-08), Eigentümer, Nettogewicht, Beschreibung, Bemerkungen
// und Ersteinlagerung; gespeichert wird mit «Speichern». Die Spalten für Zoll und Fine Art sowie
// «Zollpapiere» mit «Übernehmen» entfallen (W-KL-02, W-KL-03). Tabelle mit Feldern in den Zellen: feste
// Spaltenaufteilung, «Beschreibung» erhält den Platz; Texte ohne Feld kürzen sich selbst.

interface ActionsProps {
  /** Ein Kunde ist gewählt. */
  loaded: boolean
  page: number
  totalPages: number
  totalCount: number | null
  fetching: boolean
  onPage: (page: number) => void
  search: string
  onSearch: (text: string) => void
  /** Die Liste enthält nicht gespeicherte Eingaben: Blättern und Suchen sind gesperrt, damit nichts verloren geht. */
  lockedByChanges: boolean
  /** Angehakte Güter (ohne Häkchen: das gewählte). */
  targetCount: number
  canTransfer: boolean
  transferTitle: string
  onTransfer: () => void
}

/** Schaltflächen des Reiters «Liste»; stehen in der Zeile der Reiter. */
export function GoodsListActions({
  loaded,
  page,
  totalPages,
  totalCount,
  fetching,
  onPage,
  search,
  onSearch,
  lockedByChanges,
  targetCount,
  canTransfer,
  transferTitle,
  onTransfer,
}: ActionsProps) {
  const lockTitle = 'Zuerst speichern – oder die Änderungen mit «Aktualisieren» verwerfen.'
  return (
    <>
      <span title={lockedByChanges ? lockTitle : undefined}>
        <Pager
          page={page}
          totalPages={totalPages}
          busy={fetching || !loaded || lockedByChanges}
          onPrevious={() => onPage(Math.max(1, page - 1))}
          onNext={() => onPage(Math.min(totalPages, page + 1))}
        />
      </span>
      {totalCount !== null && (
        <span className="text-xs text-ink-muted tabular-nums" role="status">
          {`${totalCount} ${totalCount === 1 ? 'Gut' : 'Güter'}`}
        </span>
      )}
      <SearchInput
        type="search"
        aria-label="Güter suchen"
        placeholder="Suchen"
        title={lockedByChanges ? lockTitle : 'Sucht in Etiketten-Nr., Nr., Beschreibung und Eigentümer'}
        className="w-56"
        maxLength={storageLimits.searchText}
        value={search}
        disabled={!loaded || lockedByChanges}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Button size="sm" onClick={onTransfer} disabled={!canTransfer || targetCount === 0} title={transferTitle}>
        Güter zu neuem Kunden transferieren
      </Button>
    </>
  )
}

interface Props {
  rows: readonly GoodView[]
  /** Soeben angelegte Güter: stehen oben und tragen das Kennzeichen «neu». */
  newIds: ReadonlySet<string>
  /** Ein Kunde ist gewählt. */
  loaded: boolean
  loading: boolean
  errorText: string | null
  searching: boolean
  canEdit: boolean
  busy: boolean
  currentId: string | null
  marked: ReadonlySet<string>
  onCurrent: (id: string) => void
  onToggle: (id: string, on: boolean) => void
  onToggleAll: (on: boolean) => void
  onChange: (id: string, field: GoodField, text: string) => void
  /** Öffnet das Gut im Reiter «Position» (mehrzeilige Bemerkungen). */
  onOpenPosition: (id: string) => void
}

/** Zeilenumbrüche der Bemerkungen für die einzeilige Anzeige. */
const onOneLine = (text: string) => text.replace(/\s*\n\s*/g, ' · ')

export function GoodsListTab({ rows, newIds, loaded, loading, errorText, searching, canEdit, busy, currentId, marked, onCurrent, onToggle, onToggleAll, onChange, onOpenPosition }: Props) {
  const markedHere = rows.filter((row) => marked.has(row.good.id)).length
  const locked = !canEdit || busy

  return (
    <ScrollArea>
      <Table dense className="min-w-[92rem] table-fixed">
        <TableHead>
          <tr>
            <Th className="w-10">
              <Checkbox
                aria-label="Alle Güter dieser Seite anhaken"
                checked={rows.length > 0 && markedHere === rows.length}
                indeterminate={markedHere > 0 && markedHere < rows.length}
                disabled={rows.length === 0}
                onChange={onToggleAll}
              />
            </Th>
            <Th numeric className="w-28">
              Nr.
            </Th>
            <Th numeric className="w-24">
              Etiketten-Nr.
            </Th>
            <Th numeric className="w-24">
              Menge
            </Th>
            <Th numeric className="w-40">
              Menge (Rücknahme)
            </Th>
            <Th numeric className="w-20">
              Saldo
            </Th>
            <Th className="w-40">Eigentümer</Th>
            <Th numeric className="w-24">
              Nettogewicht
            </Th>
            <Th>Beschreibung</Th>
            <Th className="w-60">Bemerkungen</Th>
            <Th className="w-40">Ersteinlagerung</Th>
          </tr>
        </TableHead>
        <tbody>
          {rows.map((row) => {
            const { good, values, changed, errors } = row
            const caption = goodCaption(good)
            const tone = (field: GoodField) => (errors[field] !== undefined ? 'invalid' : changed[field] === true ? 'changed' : undefined)
            const multiLineRemarks = values.remarks.includes('\n')
            const isNew = newIds.has(good.id)
            return (
              <Tr key={good.id} selected={good.id === currentId} tone={row.hasErrors ? 'invalid' : row.isChanged ? 'changed' : undefined} focusable onClick={() => onCurrent(good.id)}>
                <Td>
                  <Checkbox
                    fieldHeight={canEdit}
                    aria-label={`${caption} anhaken`}
                    checked={marked.has(good.id)}
                    onClick={(event) => event.stopPropagation()}
                    onChange={(on) => onToggle(good.id, on)}
                  />
                </Td>
                <Td numeric>
                  <span className="flex items-center justify-end gap-1.5">
                    {isNew && <Badge tone="info">neu</Badge>}
                    <span className="truncate">{good.uniqueNumber}</span>
                  </span>
                </Td>
                {canEdit ? (
                  <Td tone={tone('labelNumber')}>
                    <TextInput
                      aria-label={`Etiketten-Nr. ${caption}`}
                      inputMode="numeric"
                      className="text-right tabular-nums"
                      maxLength={9}
                      disabled={locked}
                      invalid={errors.labelNumber !== undefined}
                      title={errors.labelNumber}
                      value={values.labelNumber}
                      onChange={(event) => onChange(good.id, 'labelNumber', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td numeric>{values.labelNumber}</Td>
                )}
                {canEdit && good.canChangeQuantity ? (
                  <Td tone={tone('quantity')}>
                    <NumberInput
                      aria-label={`Menge ${caption}`}
                      disabled={locked}
                      invalid={errors.quantity !== undefined}
                      title={errors.quantity}
                      value={values.quantity}
                      onChange={(event) => onChange(good.id, 'quantity', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td numeric title={good.canChangeQuantity ? undefined : 'An Lager: Die Menge lässt sich nicht ändern.'}>
                    {formatQuantity(good.quantity)}
                  </Td>
                )}
                <Td numeric>{formatQuantity(good.returnedQuantity)}</Td>
                <Td numeric>{formatQuantity(good.balance)}</Td>
                {canEdit ? (
                  <Td tone={tone('owner')}>
                    <TextInput
                      aria-label={`Eigentümer ${caption}`}
                      maxLength={storageLimits.owner}
                      disabled={locked}
                      value={values.owner}
                      onChange={(event) => onChange(good.id, 'owner', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td>
                    <span className="block truncate">{values.owner}</span>
                  </Td>
                )}
                {canEdit ? (
                  <Td tone={tone('netWeight')}>
                    <NumberInput
                      aria-label={`Nettogewicht ${caption}`}
                      disabled={locked}
                      invalid={errors.netWeight !== undefined}
                      title={errors.netWeight}
                      value={values.netWeight}
                      onChange={(event) => onChange(good.id, 'netWeight', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td numeric>{formatQuantity(good.netWeight)}</Td>
                )}
                {canEdit ? (
                  <Td tone={tone('description')}>
                    <TextInput
                      aria-label={`Beschreibung ${caption}`}
                      maxLength={storageLimits.description}
                      disabled={locked}
                      value={values.description}
                      onChange={(event) => onChange(good.id, 'description', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td>
                    <span className="block truncate">{values.description}</span>
                  </Td>
                )}
                {canEdit && !multiLineRemarks ? (
                  <Td tone={tone('remarks')}>
                    <TextInput
                      aria-label={`Bemerkungen ${caption}`}
                      maxLength={storageLimits.remarks}
                      disabled={locked}
                      value={values.remarks}
                      onChange={(event) => onChange(good.id, 'remarks', event.target.value)}
                    />
                  </Td>
                ) : canEdit ? (
                  <Td flush tone={tone('remarks')}>
                    {/* Mehrzeilige Bemerkungen: ein einzeiliges Feld verlöre die Zeilenumbrüche. */}
                    <CellButton
                      title="Mehrzeilige Bemerkungen – im Reiter «Position» bearbeiten"
                      onClick={(event) => {
                        event.stopPropagation()
                        onOpenPosition(good.id)
                      }}
                    >
                      {onOneLine(values.remarks)}
                    </CellButton>
                  </Td>
                ) : (
                  <Td>
                    <span className="block truncate">{onOneLine(values.remarks)}</span>
                  </Td>
                )}
                {canEdit ? (
                  <Td tone={tone('storedSince')}>
                    <TextInput
                      aria-label={`Ersteinlagerung ${caption}`}
                      type="date"
                      disabled={locked}
                      value={values.storedSince}
                      onChange={(event) => onChange(good.id, 'storedSince', event.target.value)}
                    />
                  </Td>
                ) : (
                  <Td className="tabular-nums">{values.storedSince === '' ? '' : formatDate(values.storedSince)}</Td>
                )}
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
      {errorText !== null && (
        <ListMessage dense role="alert">
          {errorText}
        </ListMessage>
      )}
      {!loaded && <ListMessage dense>Bitte oben einen Kunden wählen.</ListMessage>}
      {loaded && !loading && errorText === null && rows.length === 0 && (
        <ListMessage dense>{searching ? 'Kein Gut passt zur Suche.' : 'Der Kunde hat noch keine Güter. Mit «Neu» Güter anlegen.'}</ListMessage>
      )}
    </ScrollArea>
  )
}
