import { Button, Icon, ListMessage, ScrollArea, SearchInput, Table, TableHead, Td, Th, Tr } from '../../../../components/ui'
import { formatDate } from '../../../../lib/format'
import { formatInstantDate, formatQuantity, matchesTerm } from '../shared/storageFormat'
import type { StorageRentLine } from './customerStorageApi'

// Reiter «Artikel» der Maske «Kundenlager» (Original `dgrRentAccountDetail` mit `ItemStrip`; Entwurf
// Kundenlager 2.7, 5.2, 5.3): die Lagermiete-Zeilen des Auftrags. Die gewählte Zeile ist das Ziel der
// Einlagerung («Speichern» im Reiter «Güter»). Leiste in der Reihenfolge des Originals: «Buchung»,
// Schnellsuche, «Konto schliessen», «Konto öffnen». Die drei Schaltflächen gelten für die gewählte Zeile nur,
// solange die Schnellsuche sie zeigt – eine ausgeblendete Zeile wird nicht gebucht, geschlossen oder geöffnet.

interface ActionsProps {
  canEdit: boolean
  busy: boolean
  /** Gewählte Zeile, sofern die Schnellsuche sie zeigt. */
  line: StorageRentLine | null
  loaded: boolean
  search: string
  onSearch: (text: string) => void
  onBook: () => void
  onClose: () => void
  onOpen: () => void
}

const noRight = 'Verlangt das Recht «Kundenlager ändern».'

/** Zeigt die Schnellsuche des Reiters diese Zeile? */
export const rentLineMatches = (search: string, line: StorageRentLine): boolean => matchesTerm(search, [line.itemNumber, line.itemName, line.createdBy, line.modifiedBy])

/** Schaltflächen des Reiters «Artikel»; stehen in der Zeile der Reiter. */
export function RentLinesActions({ canEdit, busy, line, loaded, search, onSearch, onBook, onClose, onOpen }: ActionsProps) {
  return (
    <>
      <Button
        size="sm"
        onClick={onBook}
        disabled={!canEdit || busy || line === null || line.isClosed}
        title={!canEdit ? noRight : line === null ? 'Bitte zuerst eine Zeile wählen.' : line.isClosed ? 'Gebucht wird nur auf eine offene Zeile.' : 'Einlagerung oder Auslagerung auf die gewählte Zeile buchen'}
      >
        Buchung
      </Button>
      <SearchInput
        type="search"
        aria-label="Artikel durchsuchen"
        placeholder="Suchen"
        className="w-40"
        value={search}
        disabled={!loaded}
        onChange={(event) => onSearch(event.target.value)}
      />
      <Button
        size="sm"
        onClick={onClose}
        disabled={!canEdit || busy || line === null || line.isClosed}
        title={!canEdit ? noRight : line === null ? 'Bitte zuerst eine Zeile wählen.' : 'Geschlossen wird nur eine offene Zeile.'}
      >
        Konto schliessen
      </Button>
      <Button
        size="sm"
        onClick={onOpen}
        disabled={!canEdit || busy || line === null || !line.isClosed}
        title={!canEdit ? noRight : line === null ? 'Bitte zuerst eine Zeile wählen.' : 'Geöffnet wird nur eine geschlossene Zeile.'}
      >
        Konto öffnen
      </Button>
    </>
  )
}

interface Props {
  lines: readonly StorageRentLine[]
  /** Ein Auftrag ist geladen. */
  loaded: boolean
  loading: boolean
  selectedId: string | null
  search: string
  onSelect: (lineId: string) => void
}

export function RentLinesTab({ lines, loaded, loading, selectedId, search, onSelect }: Props) {
  const visible = lines.filter((line) => rentLineMatches(search, line))
  return (
    <ScrollArea>
      <Table dense singleLine className="min-w-[72rem]">
        <TableHead>
          <tr>
            <Th className="w-24">Artikelnr.</Th>
            <Th>Artikel</Th>
            <Th numeric className="w-20">
              Menge
            </Th>
            <Th numeric className="w-40">
              Menge (Rücknahme)
            </Th>
            <Th numeric className="w-20">
              Saldo
            </Th>
            <Th className="w-28">Datum (Valuta)</Th>
            <Th className="w-28">CRE</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-28">MOD</Th>
            <Th className="w-24">Datum</Th>
            <Th className="w-24">geschlossen</Th>
          </tr>
        </TableHead>
        <tbody>
          {visible.map((line) => (
            <Tr key={line.id} selected={line.id === selectedId} muted={line.isClosed} focusable onClick={() => onSelect(line.id)}>
              <Td>{line.itemNumber}</Td>
              <Td>{line.itemName}</Td>
              <Td numeric>{formatQuantity(line.quantity)}</Td>
              <Td numeric>{formatQuantity(line.returnedQuantity)}</Td>
              <Td numeric>{formatQuantity(line.balance)}</Td>
              <Td className="tabular-nums">{line.enteredOn === null ? '' : formatDate(line.enteredOn)}</Td>
              <Td>{line.createdBy}</Td>
              <Td className="tabular-nums">{formatInstantDate(line.createdAt)}</Td>
              <Td>{line.modifiedBy ?? ''}</Td>
              <Td className="tabular-nums">{formatInstantDate(line.modifiedAt)}</Td>
              <Td>{line.isClosed && <Icon name="check" size={14} title="geschlossen" />}</Td>
            </Tr>
          ))}
        </tbody>
      </Table>
      {loading && (
        <ListMessage dense loading>
          Lädt …
        </ListMessage>
      )}
      {loaded && !loading && visible.length === 0 && (
        <ListMessage dense>{lines.length === 0 ? 'Keine Lagermiete-Zeile: Das Lagermiete-Konto des Auftrags ist noch nicht eröffnet.' : 'Keine Zeile passt zur Suche.'}</ListMessage>
      )}
    </ScrollArea>
  )
}
