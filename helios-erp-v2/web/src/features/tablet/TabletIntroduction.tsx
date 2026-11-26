import { useMutation, useQueryClient } from '@tanstack/react-query'
import { type ReactNode, useId, useState } from 'react'
import { Badge, Banner, Button, Checkbox, Label, MainPane, NumberInput, Section, Table, TableHead, Td, Th, Tr } from '../../components/ui'
import { type LegacyKeyMaxima, reportLabels, type ReportValue, tabletApi, tabletFileKinds, tabletQueryPrefix, type TabletSettings, toApiError } from './tabletApi'

// Reiter «Einführung» (nur mit «tablet.transfer.admin»; Entwurf XOR 5.6, 7.2, 7.3): Ordner mit Pfad und
// Erreichbarkeit, die Angaben der Einführung, «Zähler der Schlüssel einrichten» (XR-16) mit den höchsten
// alten Schlüsseln aus dem Altsystem und die Vergleichsläufe V1 bis V4. Die Ergebnisse stammen aus den
// Paketen X3 und X4; die Maske zeigt sie als Bericht mit deutschen Feldnamen (Felder und Listen).

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)
const isScalar = (value: unknown): boolean => value === null || ['string', 'number', 'boolean'].includes(typeof value)
const scalarText = (value: unknown): string => (value === null || value === undefined ? '' : typeof value === 'boolean' ? (value ? 'ja' : 'nein') : String(value))
const labelOf = (key: string): string => reportLabels[key] ?? key
const maxReportRows = 200

/** Ein Ergebnis als Bericht: Felder als Zeilen, Listen als Tabelle (höchstens 200 Zeilen je Liste). */
function ReportView({ value }: { value: ReportValue }): ReactNode {
  if (isScalar(value)) {
    return <p className="text-sm text-ink">{scalarText(value)}</p>
  }
  if (Array.isArray(value)) {
    return <ReportTable rows={value} />
  }
  if (!isRecord(value)) {
    return null
  }
  const entries = Object.entries(value).filter(([key]) => key !== 'runId')
  const scalars = entries.filter(([, entry]) => isScalar(entry))
  const nested = entries.filter(([, entry]) => !isScalar(entry))
  return (
    <div className="space-y-2">
      {scalars.length > 0 && (
        <dl className="grid grid-cols-[minmax(10rem,auto)_1fr] gap-x-3 gap-y-0.5 text-xs">
          {scalars.map(([key, entry]) => (
            <div key={key} className="contents">
              <dt className="text-ink-muted">{labelOf(key)}</dt>
              <dd className="min-w-0 break-words tabular-nums text-ink">{scalarText(entry)}</dd>
            </div>
          ))}
        </dl>
      )}
      {nested.map(([key, entry]) => (
        <div key={key}>
          <p className="text-xs font-semibold text-ink-muted">
            {labelOf(key)}
            {Array.isArray(entry) ? ` (${entry.length})` : ''}
          </p>
          {Array.isArray(entry) ? <ReportTable rows={entry} /> : <ReportView value={entry} />}
        </div>
      ))}
    </div>
  )
}

function ReportTable({ rows }: { rows: readonly unknown[] }) {
  if (rows.length === 0) {
    return <p className="text-xs text-ink-subtle">(keine)</p>
  }
  const shown = rows.slice(0, maxReportRows)
  const columns = [...new Set(shown.flatMap((row) => (isRecord(row) ? Object.keys(row) : ['value'])))]
  return (
    <div className="max-h-72 overflow-auto rounded-card border border-line">
      <Table dense singleLine>
        <TableHead>
          <tr>
            {columns.map((column) => (
              <Th key={column}>{column === 'value' ? 'Wert' : labelOf(column)}</Th>
            ))}
          </tr>
        </TableHead>
        <tbody>
          {shown.map((row, index) => (
            <Tr key={index} plain>
              {columns.map((column) => {
                const cell = isRecord(row) ? row[column] : column === 'value' ? row : undefined
                return <Td key={column}>{isScalar(cell) || cell === undefined ? scalarText(cell) : JSON.stringify(cell)}</Td>
              })}
            </Tr>
          ))}
        </tbody>
      </Table>
      {rows.length > maxReportRows && <p className="px-4 py-1 text-xs text-ink-subtle">… und {rows.length - maxReportRows} weitere</p>}
    </div>
  )
}

const reachability = (reachable: boolean | null, configured: boolean) =>
  !configured ? <Badge>nicht eingestellt</Badge> : reachable === null ? <Badge>nicht geprüft</Badge> : reachable ? <Badge tone="success">erreichbar</Badge> : <Badge tone="danger">nicht erreichbar</Badge>

type CompareKey = 'orders' | 'users' | 'vehicles' | 'items' | 'inbound'

const compareRuns: readonly { key: CompareKey; label: string; fileKind: number | null }[] = [
  { key: 'orders', label: 'Aufträge vergleichen', fileKind: tabletFileKinds.order },
  { key: 'users', label: 'Mitarbeiter vergleichen', fileKind: tabletFileKinds.users },
  { key: 'vehicles', label: 'Fahrzeuge vergleichen', fileKind: tabletFileKinds.vehicles },
  { key: 'items', label: 'Artikel vergleichen', fileKind: tabletFileKinds.items },
  { key: 'inbound', label: 'Rückdateien vergleichen', fileKind: null },
]

const maximaFields: readonly { key: keyof LegacyKeyMaxima; label: string }[] = [
  { key: 'maxVehicle', label: 'Fahrzeug' },
  { key: 'maxAgencyVehicle', label: 'Agenturfahrzeug' },
  { key: 'maxItem', label: 'Artikel' },
  { key: 'maxNumericItemNumber', label: 'Artikel-Nr. (numerisch)' },
  { key: 'maxAssignment', label: 'Zuteilung' },
]

type MaximaDraft = Record<keyof LegacyKeyMaxima, string>

const emptyMaxima: MaximaDraft = { maxVehicle: '', maxAgencyVehicle: '', maxItem: '', maxNumericItemNumber: '', maxAssignment: '' }
const wholeNumber = /^\d{1,9}$/

/** Die eingegebenen Höchstwerte; `null`, wenn keiner eingegeben ist; `'invalid'` bei einer ungültigen Zahl. */
function maximaOf(draft: MaximaDraft): LegacyKeyMaxima | null | 'invalid' {
  const values = Object.values(draft).map((value) => value.trim())
  if (values.every((value) => value === '')) {
    return null
  }
  if (values.some((value) => value !== '' && !wholeNumber.test(value))) {
    return 'invalid'
  }
  const number = (value: string) => (value.trim() === '' ? 0 : Number(value.trim()))
  return {
    maxVehicle: number(draft.maxVehicle),
    maxAgencyVehicle: number(draft.maxAgencyVehicle),
    maxItem: number(draft.maxItem),
    maxNumericItemNumber: number(draft.maxNumericItemNumber),
    maxAssignment: number(draft.maxAssignment),
  }
}

export function IntroductionTab({ settings }: { settings: TabletSettings | undefined }) {
  const baseId = useId()
  const queryClient = useQueryClient()
  const [maxima, setMaxima] = useState<MaximaDraft>(emptyMaxima)
  const [includeValues, setIncludeValues] = useState(false)
  const parsed = maximaOf(maxima)

  const keys = useMutation({
    mutationFn: (value: LegacyKeyMaxima | null) => tabletApi.initializeKeys(value),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })
  const compare = useMutation({
    mutationFn: (entry: (typeof compareRuns)[number]) => (entry.fileKind === null ? tabletApi.compareInbound() : tabletApi.compareOutbound(entry.fileKind, includeValues)),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: tabletQueryPrefix }),
  })
  const busy = keys.isPending || compare.isPending

  return (
    <MainPane scroll padded>
      <div className="grid max-w-6xl gap-x-8 gap-y-4 xl:grid-cols-2">
        <Section title="Ordner">
          <Table dense singleLine>
            <TableHead sticky={false}>
              <tr>
                <Th className="w-44">Ordner</Th>
                <Th>Pfad</Th>
                <Th className="w-36">Zustand</Th>
              </tr>
            </TableHead>
            <tbody>
              {(settings?.folders ?? []).map((folder) => (
                <Tr key={folder.folder} plain>
                  <Td>{folder.label}</Td>
                  <Td mono small>
                    {folder.path ?? ''}
                  </Td>
                  <Td>{reachability(folder.reachable, folder.configured)}</Td>
                </Tr>
              ))}
            </tbody>
          </Table>
        </Section>

        <Section title="Angaben">
          <dl className="grid grid-cols-[minmax(10rem,auto)_1fr] gap-x-3 gap-y-0.5 text-xs">
            <dt className="text-ink-muted">Erste Zahl im Dateinamen</dt>
            <dd className="tabular-nums text-ink">{settings?.companyFileKey ?? '–'}</dd>
            <dt className="text-ink-muted">Firma im Portal (comp_id)</dt>
            <dd className="tabular-nums text-ink">{settings?.portalCompanyId ?? '–'}</dd>
            <dt className="text-ink-muted">Dienstkonto der Ablage</dt>
            <dd className="text-ink">{settings?.hasShareAccount === true ? 'gesetzt (Geheimnisspeicher)' : 'Konto des Dienstes'}</dd>
            <dt className="text-ink-muted">Dokumentdienst</dt>
            <dd className="min-w-0 break-all text-ink">{settings?.documentBaseUrl ?? '(ohne Zusätze)'}</dd>
            <dt className="text-ink-muted">Inhalt der Hindateien</dt>
            <dd className="text-ink">{settings === undefined ? '' : `${settings.keepContentDays} Tage gespeichert`}</dd>
            <dt className="text-ink-muted">Versuche je Rückdatei</dt>
            <dd className="tabular-nums text-ink">{settings?.maxInboundAttempts ?? ''}</dd>
            <dt className="text-ink-muted">Automatisch schliessen</dt>
            <dd className="text-ink">{settings === undefined ? '' : `nach ${settings.autoCloseAfterMonths} Monaten`}</dd>
            <dt className="text-ink-muted">Nach der Rückmeldung</dt>
            <dd className="text-ink">{settings === undefined ? '' : settings.raiseStatusOnReturn ? 'Etappe wird «rückgemeldet»' : 'Etappe bleibt «disponiert»'}</dd>
          </dl>
        </Section>

        <Section title="Schlüssel" hint="Einmal bei der Einführung, nach der letzten Übernahme der Altdaten (XR-16): die höchsten alten Schlüssel aus dem Altsystem.">
          <div className="grid grid-cols-[minmax(10rem,auto)_8rem] items-center gap-x-3 gap-y-1.5">
            {maximaFields.map((field) => (
              <div key={field.key} className="contents">
                <Label htmlFor={`${baseId}-${field.key}`}>{field.label}</Label>
                <NumberInput
                  id={`${baseId}-${field.key}`}
                  inputMode="numeric"
                  maxLength={9}
                  disabled={busy}
                  value={maxima[field.key]}
                  invalid={maxima[field.key].trim() !== '' && !wholeNumber.test(maxima[field.key].trim())}
                  onChange={(event) => setMaxima((current) => ({ ...current, [field.key]: event.target.value }))}
                />
              </div>
            ))}
          </div>
          <Button className="mt-2" disabled={busy || parsed === 'invalid'} onClick={() => parsed !== 'invalid' && keys.mutate(parsed)}>
            {keys.isPending ? 'Richtet ein …' : 'Zähler der Schlüssel einrichten'}
          </Button>
          {keys.isError && (
            <Banner tone="error" role="alert" card className="mt-2">
              <p className="font-medium">{toApiError(keys.error).message}</p>
            </Banner>
          )}
          {keys.isSuccess && (
            <div className="mt-2">
              <ReportView value={keys.data} />
            </div>
          )}
        </Section>

        <Section title="Vergleich mit dem Original" hint="Liest die abgelegten Dateien aus dem Vergleichsordner; geschrieben und verbucht wird nichts.">
          <div className="flex flex-wrap items-center gap-2">
            {compareRuns.map((entry) => (
              <Button key={entry.key} size="sm" disabled={busy} onClick={() => compare.mutate(entry)}>
                {compare.isPending && compare.variables?.key === entry.key ? 'Vergleicht …' : entry.label}
              </Button>
            ))}
          </div>
          <div className="mt-2">
            <Checkbox checked={includeValues} disabled={busy} onChange={(checked) => setIncludeValues(checked)} hint="Nur zur Anzeige hier; Werte gehen nie in einen Bericht.">
              Hindateien mit Beispielwerten
            </Checkbox>
          </div>
          {compare.isError && (
            <Banner tone="error" role="alert" card className="mt-2">
              <p className="font-medium">{toApiError(compare.error).message}</p>
            </Banner>
          )}
          {compare.isSuccess && (
            <div className="mt-2">
              <p className="mb-1 text-xs font-semibold text-ink">{compare.variables.label}</p>
              <ReportView value={compare.data} />
            </div>
          )}
        </Section>
      </div>
    </MainPane>
  )
}
