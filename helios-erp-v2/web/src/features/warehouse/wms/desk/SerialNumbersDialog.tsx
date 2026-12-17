import { useQuery } from '@tanstack/react-query'
import { type JSX, useId, useMemo, useState } from 'react'
import {
  Banner,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  FieldHint,
  Label,
  ListMessage,
  SearchInput,
  Table,
  TableHead,
  Td,
  Textarea,
  Th,
  Tr,
} from '../../../../components/ui'
import type { BookingMode } from '../../bookings/bookingsApi'
import { serialStateText } from '../shared/wmsFormat'
import { type DeskPlace, duplicatesIn, itemLabel, overOpenText, serialKey, splitSerialText, uniqueSerials } from './deskBookingRules'
import { deskLimits, type WmsDeskItem, type WmsDeskSerialCheck, wmsDeskApi, wmsDeskSerialsQueryKey } from './wmsDeskApi'

// Dialog «Seriennummern» zur Zeile der Erfassung oder einer Zeile der Liste (Entwurf Teil 2 2.12,
// WR-M77). Einlagern: Nummern tippen, einfügen oder scannen; doppelte Nummern sind markiert und zählen
// einmal (P-07); «Prüfen» ruft die Vorprüfung des Servers, mit einem Fehler lässt sich nicht übernehmen.
// Aus- und Umlagern: die Nummern des Artikels an der
// Quelle anhaken; eine gescannte Nummer aus einem anderen Fach zeigt die Meldung des Servers.

export interface SerialNumbersDialogProps {
  mode: BookingMode
  clientId: string
  item: WmsDeskItem
  /** Quelle der Zeile (aus- und umlagern); einlagern ohne. */
  source: DeskPlace | null
  /** Die Zeile gehört zu einer Etappe («aus Auftrag übernehmen»). */
  forTask: boolean
  /** «neue Seriennummern erfassen» ist gesetzt (nur einlagern ohne Etappe). */
  registerNew: boolean
  /** Die schon gewählten Nummern. */
  value: string[]
  /** Höchstens so viele Nummern (offene Menge mit Etappe); `null` ohne Grenze. */
  maxCount: number | null
  /** Übernimmt die Nummern; eine Meldung zurück heisst abgelehnt (der Dialog bleibt mit ihr offen). */
  onApply: (numbers: string[], checks: WmsDeskSerialCheck[]) => string | null
  onClose: () => void
}

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

const isError = (check: WmsDeskSerialCheck) => check.rule !== null && !check.isWarning

export function SerialNumbersDialog(props: SerialNumbersDialogProps): JSX.Element {
  const title = `Seriennummern – ${itemLabel(props.item)}`
  if (!props.item.hasSerialNumbers) {
    return (
      <Dialog title={title} size="md" onClose={props.onClose}>
        <p>Mengenartikel: ohne Seriennummern. Die Menge wird in der Erfassung getippt.</p>
        <DialogActions>
          <Button onClick={props.onClose}>Schliessen</Button>
        </DialogActions>
      </Dialog>
    )
  }
  return props.mode === 1 ? <StoreSerials {...props} title={title} /> : <SourceSerials {...props} title={title} />
}

// ---------------------------------------------------------------------------------------------
// Einlagern: Eingabe und Vorprüfung
// ---------------------------------------------------------------------------------------------

function StoreSerials({ clientId, item, forTask, registerNew, value, maxCount, onApply, onClose, title }: SerialNumbersDialogProps & { title: string }) {
  const inputId = useId()
  const [text, setText] = useState(() => value.join('\n'))
  const [checks, setChecks] = useState<WmsDeskSerialCheck[] | null>(null)
  const [checkedFor, setCheckedFor] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  // Doppelte Nummern sind markiert und werden je einmal übernommen (P-07, WR-M77).
  const entered = useMemo(() => splitSerialText(text), [text])
  const duplicates = useMemo(() => duplicatesIn(entered), [entered])
  const numbers = useMemo(() => uniqueSerials(entered), [entered])
  const signature = numbers.join('\n')
  const current = checks !== null && checkedFor === signature ? checks : null

  /** Was die Maske selbst ablehnt, bevor der Server gefragt wird. */
  const localProblem = (): string | null => {
    if (numbers.length > deskLimits.maxSerials) {
      return "Eine Buchung hat höchstens 2'000 Seriennummern."
    }
    if (maxCount !== null && numbers.length > maxCount) {
      return overOpenText(itemLabel(item), numbers.length, maxCount)
    }
    return null
  }

  const runCheck = async (): Promise<WmsDeskSerialCheck[] | null> => {
    const problem = localProblem()
    if (problem !== null) {
      setFailure(problem)
      return null
    }
    if (numbers.length === 0) {
      setChecks([])
      setCheckedFor(signature)
      return []
    }
    setBusy(true)
    setFailure(null)
    try {
      const result = await wmsDeskApi.checkSerials({
        clientId,
        itemId: item.itemId,
        mode: 1,
        sourceLocationId: null,
        forTask,
        registerNewSerials: registerNew && !forTask,
        numbers,
      })
      setChecks(result)
      setCheckedFor(signature)
      return result
    } catch (error) {
      setFailure(messageOf(error))
      return null
    } finally {
      setBusy(false)
    }
  }

  const apply = async () => {
    const result = current ?? (await runCheck())
    if (result === null) {
      return
    }
    const errors = result.filter(isError)
    if (errors.length > 0) {
      setFailure(`${errors.length} Nummer${errors.length === 1 ? '' : 'n'} mit Fehler; so lässt sich nicht übernehmen.`)
      return
    }
    setFailure(onApply(numbers, result))
  }

  const errorCount = current?.filter(isError).length ?? 0
  return (
    <Dialog title={title} size="lg" dismissible={!busy} onClose={onClose}>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor={inputId} stacked>
          Seriennummern (eine je Zeile; Tabulator, Strichpunkt und Komma trennen auch)
        </Label>
        <Textarea
          id={inputId}
          rows={6}
          autoFocus
          className="font-mono"
          value={text}
          disabled={busy}
          onChange={(event) => {
            setText(event.target.value)
            setFailure(null)
          }}
        />
        <div className="flex items-center gap-3 text-xs text-ink-subtle">
          <span>{`${numbers.length} Nummer${numbers.length === 1 ? '' : 'n'}`}</span>
          {maxCount !== null && <span>{`offen: ${maxCount}`}</span>}
          {duplicates.size > 0 && (
            <span className="min-w-0 truncate text-warning-text" title={[...duplicates].join(', ')}>
              {`${duplicates.size} doppelt, je einmal übernommen: ${[...duplicates].slice(0, 5).join(', ')}${duplicates.size > 5 ? ' …' : ''}`}
            </span>
          )}
          <Button size="sm" className="ml-auto" icon="search" disabled={busy || numbers.length === 0} onClick={() => void runCheck()}>
            Prüfen
          </Button>
        </div>
      </div>
      {failure !== null && <Banner tone="error">{failure}</Banner>}
      <div className="h-56 overflow-auto rounded-control border border-line">
        <Table singleLine dense>
          <TableHead>
            <tr>
              <Th className="w-44">Nummer</Th>
              <Th className="w-28">Zustand</Th>
              <Th className="w-32">Fach</Th>
              <Th>Meldung</Th>
            </tr>
          </TableHead>
          <tbody>
            {(current ?? []).map((check, index) => {
              const unknownNew = !check.isKnown && !isError(check)
              const message = check.message ?? (unknownNew ? 'wird neu erfasst' : '')
              return (
                <Tr key={`${check.number}-${index}`} tone={isError(check) ? 'invalid' : check.isWarning ? 'changed' : undefined}>
                  <Td mono>{check.number}</Td>
                  <Td>{check.state === null ? (check.isKnown ? '' : 'unbekannt') : serialStateText(check.state)}</Td>
                  <Td>{check.locationCode ?? ''}</Td>
                  <Td title={message}>{message}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
        {current === null && <ListMessage dense>{busy ? 'Prüft …' : '«Prüfen» zeigt je Nummer Zustand, Fach und Meldung.'}</ListMessage>}
      </div>
      {current !== null && errorCount > 0 && <FieldHint tone="error">{`${errorCount} Nummer${errorCount === 1 ? '' : 'n'} mit Fehler.`}</FieldHint>}
      <DialogActions>
        <Button variant="ghost" disabled={busy} onClick={onClose}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={busy || (current !== null && errorCount > 0)} onClick={() => void apply()}>
          Übernehmen
        </Button>
      </DialogActions>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// Aus- und Umlagern: Nummern an der Quelle anhaken
// ---------------------------------------------------------------------------------------------

function SourceSerials({ mode, clientId, item, source, forTask, value, maxCount, onApply, onClose, title }: SerialNumbersDialogProps & { title: string }) {
  const [chosen, setChosen] = useState<ReadonlySet<string>>(() => new Set(value.map(serialKey)))
  const [search, setSearch] = useState('')
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const serials = useQuery({
    queryKey: wmsDeskSerialsQueryKey(item.itemId, source?.id ?? ''),
    queryFn: () => wmsDeskApi.serials(item.itemId, source?.id ?? ''),
    enabled: source !== null,
  })
  const all = serials.data ?? []
  const filter = serialKey(search)
  const shown = filter === '' ? all : all.filter((serial) => serialKey(serial.number).includes(filter))

  const toggle = (key: string, on?: boolean) =>
    setChosen((current) => {
      const next = new Set(current)
      if (on ?? !next.has(key)) {
        next.add(key)
      } else {
        next.delete(key)
      }
      return next
    })

  /** Eingabetaste im Suchfeld: eine vollständige Nummer hakt ihre Zeile an; sonst die Meldung des Servers. */
  const scan = async () => {
    const number = search.trim()
    if (number === '' || source === null) {
      return
    }
    const hit = all.find((serial) => serialKey(serial.number) === serialKey(number))
    if (hit !== undefined) {
      toggle(serialKey(hit.number), true)
      setSearch('')
      setNotice(null)
      return
    }
    setBusy(true)
    try {
      const [check] = await wmsDeskApi.checkSerials({
        clientId,
        itemId: item.itemId,
        mode,
        sourceLocationId: source.id,
        forTask,
        registerNewSerials: false,
        numbers: [number],
      })
      setNotice(check?.message ?? `${number} liegt nicht in ${source.label}.`)
    } catch (error) {
      setNotice(messageOf(error))
    } finally {
      setBusy(false)
    }
  }

  const picked = all.filter((serial) => chosen.has(serialKey(serial.number))).map((serial) => serial.number)
  const apply = () => {
    if (picked.length > deskLimits.maxSerials) {
      setNotice("Eine Buchung hat höchstens 2'000 Seriennummern.")
      return
    }
    if (maxCount !== null && picked.length > maxCount) {
      setNotice(overOpenText(itemLabel(item), picked.length, maxCount))
      return
    }
    setNotice(onApply(picked, []))
  }

  return (
    <Dialog title={title} size="md" dismissible={!busy} onClose={onClose}>
      {source === null ? (
        <Banner tone="info">Zuerst die Quelle wählen; zur Wahl stehen die Seriennummern des Artikels an der Quelle.</Banner>
      ) : (
        <>
          <div className="flex items-center gap-2">
            <SearchInput
              aria-label="Seriennummer suchen oder scannen"
              placeholder="Suchen oder scannen, Eingabetaste hakt an"
              autoFocus
              value={search}
              disabled={busy}
              onChange={(event) => {
                setSearch(event.target.value)
                setNotice(null)
              }}
              onKeyDown={(event) => {
                if (event.key === 'Enter') {
                  event.preventDefault()
                  void scan()
                }
              }}
            />
            <Button size="sm" disabled={shown.length === 0} onClick={() => setChosen((current) => new Set([...current, ...shown.map((serial) => serialKey(serial.number))]))}>
              alle
            </Button>
            <Button size="sm" disabled={chosen.size === 0} onClick={() => setChosen(new Set())}>
              keine
            </Button>
          </div>
          <p className="text-xs text-ink-subtle" title={source.label}>
            {`Quelle: ${source.label}`}
          </p>
          {notice !== null && <Banner tone="warning">{notice}</Banner>}
          {serials.error && <Banner tone="error">{messageOf(serials.error)}</Banner>}
          <div className="h-64 overflow-auto rounded-control border border-line">
            <Table singleLine dense>
              <TableHead>
                <tr>
                  <Th className="w-8">
                    <span className="sr-only">Gewählt</span>
                  </Th>
                  <Th>Nummer</Th>
                  <Th className="w-32">Zustand</Th>
                </tr>
              </TableHead>
              <tbody>
                {shown.map((serial) => {
                  const key = serialKey(serial.number)
                  return (
                    <Tr key={serial.serialId} selected={chosen.has(key)} onClick={() => toggle(key)}>
                      <Td>
                        <Checkbox
                          aria-label={`${serial.number} wählen`}
                          checked={chosen.has(key)}
                          onClick={(event) => event.stopPropagation()}
                          onChange={() => toggle(key)}
                        />
                      </Td>
                      <Td mono>{serial.number}</Td>
                      <Td>{serial.stateText || serialStateText(serial.state)}</Td>
                    </Tr>
                  )
                })}
              </tbody>
            </Table>
            {shown.length === 0 && (
              <ListMessage dense loading={serials.isLoading}>
                {serials.isLoading ? 'Lädt …' : all.length === 0 ? 'Keine Seriennummer des Artikels an dieser Quelle.' : 'Keine Nummer passt zur Suche.'}
              </ListMessage>
            )}
          </div>
          <p className="text-xs text-ink-subtle">
            {`${picked.length} von ${all.length} gewählt${maxCount !== null ? ` · offen: ${maxCount}` : ''}`}
          </p>
        </>
      )}
      <DialogActions>
        <Button variant="ghost" disabled={busy} onClick={onClose}>
          Abbrechen
        </Button>
        <Button variant="primary" disabled={busy || source === null || serials.isLoading} onClick={apply}>
          Übernehmen
        </Button>
      </DialogActions>
    </Dialog>
  )
}
