import { useQuery } from '@tanstack/react-query'
import { useId } from 'react'
import { useAuth } from '../../../auth/authContext'
import { Bar, Button, FieldHint, Label, Select, TextInput } from '../../../../components/ui'
import { todayIso } from '../../../../lib/format'
import { distanceLabel, priceModelApi, priceModelQueryKey } from '../pricing/priceModelApi'
import { ClientFilter } from '../shared/ClientFilter'
import { reportClientOptions } from './reportFormat'
import { orderNumberMaxLength } from './reportSelections'
import { reportErrorText, wmsReportClientsQueryKey, wmsReportFilterFields, wmsReportsApi, wmsSerialOrderFilters, type WmsReportDefinition } from './wmsReportsApi'

// Filterzeile der gewählten Auswertung: nur ihre Felder (Definition vom Server, `WmsReportDefinitionDto.Filters`),
// dazu «Anzeigen» und «Excel» (Entwurf 2.12, 5.9). Die Prüfung (WR-M80) macht der Server; die Maske prüft
// vorab nur, was sich ohne ihn sagen lässt (Seite `WmsReportsPage`).

/** Eingaben der Filterzeile, wie der Benutzer sie sieht (Daten als «JJJJ-MM-TT», Auftrags-Nr. als Text). */
export interface ReportFilterForm {
  clientId: string | null
  date: string
  from: string
  to: string
  orderNumber: string
  serialOrder: number
  distanceId: string | null
}

export interface ReportFilterBarProps {
  definition: WmsReportDefinition
  form: ReportFilterForm
  onChange: (form: ReportFilterForm) => void
  onShow: () => void
  onExcel: () => void
  busy: boolean
  exporting: boolean
}

const has = (definition: WmsReportDefinition, field: number) => definition.filters.includes(field)

const noClients: { id: string; label: string }[] = []

export function ReportFilterBar({ definition, form, onChange, onShow, onExcel, busy, exporting }: ReportFilterBarProps) {
  const id = useId()
  const { hasPermission } = useAuth()
  const today = todayIso()
  const set = <K extends keyof ReportFilterForm>(key: K, value: ReportFilterForm[K]) => onChange({ ...form, [key]: value })

  const withClient = has(definition, wmsReportFilterFields.client)
  const withAll = has(definition, wmsReportFilterFields.allClients)
  const withDistance = has(definition, wmsReportFilterFields.distance)
  // Lagerkunden über die Route der Listen (Recht `warehouse.wms.reports.view` allein, Sichtbereich wie die Listen;
  // Nachprüfung W6, Punkt 3, im Abgleich W6 behoben): kein Leserecht der Maske «Lagerkunde» nötig.
  const clientsQuery = useQuery({ queryKey: wmsReportClientsQueryKey, queryFn: wmsReportsApi.clients, enabled: withClient, staleTime: 60_000 })
  const clientOptions = clientsQuery.data === undefined ? noClients : reportClientOptions(clientsQuery.data)

  // Distanzen des Preismodells (L01); ohne Recht auf das Preismodell gilt die Vorgabe des Lagerkunden.
  const canReadDistances = withDistance && form.clientId !== null && hasPermission('warehouse.wms.pricemodels.view')
  const priceModel = useQuery({
    queryKey: priceModelQueryKey(form.clientId ?? '-'),
    queryFn: () => priceModelApi.get(form.clientId ?? ''),
    enabled: canReadDistances,
    staleTime: 60_000,
  })
  const distances = canReadDistances ? (priceModel.data?.distances ?? []) : []

  return (
    <Bar
      as="form"
      noValidate
      aria-label={`Filter ${definition.code}`}
      className="flex-wrap gap-x-4 gap-y-2"
      onSubmit={(event) => {
        // Enter in einem Feld zeigt die Auswertung wie «Anzeigen».
        event.preventDefault()
        if (!busy) {
          onShow()
        }
      }}
    >
      {withClient && (
        <ClientFilter
          value={form.clientId}
          onChange={(clientId) => onChange({ ...form, clientId, distanceId: null })}
          allowAll={withAll}
          allLabel="alle"
          options={clientOptions}
          disabled={busy || clientsQuery.isLoading}
        />
      )}
      {withClient && clientsQuery.error && (
        <FieldHint tone="error" className="m-0">
          Die Lagerkunden konnten nicht geladen werden: {reportErrorText(clientsQuery.error)}
        </FieldHint>
      )}
      {has(definition, wmsReportFilterFields.date) && (
        <div className="flex items-center gap-2">
          <Label htmlFor={`${id}-date`}>Stichtag</Label>
          <TextInput id={`${id}-date`} type="date" className="w-40" max={today} value={form.date} disabled={busy} onChange={(event) => set('date', event.target.value)} />
        </div>
      )}
      {has(definition, wmsReportFilterFields.period) && (
        <div className="flex items-center gap-2">
          <Label htmlFor={`${id}-from`}>von</Label>
          <TextInput id={`${id}-from`} type="date" className="w-40" value={form.from} disabled={busy} onChange={(event) => set('from', event.target.value)} />
          <Label htmlFor={`${id}-to`}>bis</Label>
          <TextInput id={`${id}-to`} type="date" className="w-40" value={form.to} disabled={busy} onChange={(event) => set('to', event.target.value)} />
        </div>
      )}
      {has(definition, wmsReportFilterFields.orderNumber) && (
        <div className="flex items-center gap-2">
          <Label htmlFor={`${id}-order`}>Auftrags-Nr.</Label>
          <TextInput
            id={`${id}-order`}
            className="w-28"
            placeholder="300-00001"
            maxLength={orderNumberMaxLength}
            value={form.orderNumber}
            disabled={busy}
            onChange={(event) => set('orderNumber', event.target.value)}
          />
        </div>
      )}
      {has(definition, wmsReportFilterFields.serialOrderFilter) && (
        <div className="flex items-center gap-2">
          <Label htmlFor={`${id}-serial`}>Anzeige</Label>
          <Select id={`${id}-serial`} className="w-40" value={form.serialOrder} disabled={busy} onChange={(event) => set('serialOrder', Number(event.target.value))}>
            <option value={wmsSerialOrderFilters.all}>alle</option>
            <option value={wmsSerialOrderFilters.withOrder}>mit Auftrag</option>
            <option value={wmsSerialOrderFilters.withoutOrder}>ohne Auftrag</option>
          </Select>
        </div>
      )}
      {withDistance && (
        <div className="flex items-center gap-2">
          <Label htmlFor={`${id}-distance`}>Distanz</Label>
          <Select
            id={`${id}-distance`}
            className="w-56"
            value={form.distanceId ?? ''}
            disabled={busy || distances.length === 0}
            onChange={(event) => set('distanceId', event.target.value === '' ? null : event.target.value)}
          >
            <option value="">Vorgabe des Lagerkunden</option>
            {distances.map((distance) => (
              <option key={distance.id} value={distance.id}>
                {distanceLabel(distance)}
              </option>
            ))}
          </Select>
        </div>
      )}
      <div className="ml-auto flex items-center gap-2">
        <Button type="submit" variant="primary" icon="search" disabled={busy}>
          Anzeigen
        </Button>
        <Button icon="download" disabled={busy || exporting} onClick={onExcel}>
          {exporting ? 'Excel …' : 'Excel'}
        </Button>
      </div>
    </Bar>
  )
}
