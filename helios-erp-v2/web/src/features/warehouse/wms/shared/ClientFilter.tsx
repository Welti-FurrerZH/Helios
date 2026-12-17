import { useQuery } from '@tanstack/react-query'
import { type JSX, useId, useMemo } from 'react'
import { FieldHint, Label, Select } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { wmsClientApi, wmsClientLimits, wmsClientListQueryKey } from '../clients/wmsClientApi'
import { wmsClientLabel } from './wmsFormat'

// Zeile «Lagerkunde» der WMS-Masken (Original: «Mandant Filter», z. B. `WCTX/Item:481-482`,
// `WCTX/ItemGroup:165-166`): Auswahl eines Lagerkunden im Sichtbereich des Benutzers. Ohne `options`
// liest der Baustein die Lagerkunden selbst (Recht `warehouse.wms.clients.view` oder eines, das die
// Route zulässt); die Handbuchung im Lager gibt ihre eigene Liste mit (Entwurf 8.5). Die Masken Kundenartikel,
// Gruppe, Kategorie und Preismodell brauchen dazu `warehouse.wms.clients.view` neben ihrem eigenen Recht; fehlt es,
// sagt der Baustein das, statt nur «verboten» zu melden.

export interface ClientFilterProps {
  value: string | null
  onChange: (id: string | null) => void
  /** Erster Eintrag ohne Lagerkunde (`null`). */
  allowAll?: boolean
  /** Text des leeren Eintrags; Vorgabe «alle». */
  allLabel?: string
  /** Beschriftung links; Vorgabe «Lagerkunde». */
  label?: string
  /** Gegebene Einträge statt der eigenen Abfrage. */
  options?: { id: string; label: string }[]
  disabled?: boolean
}

const listSearch = { pageSize: wmsClientLimits.pageSize } as const

export function ClientFilter({ value, onChange, allowAll = false, allLabel = 'alle', label = 'Lagerkunde', options, disabled = false }: ClientFilterProps): JSX.Element {
  const id = useId()
  const own = useQuery({
    queryKey: wmsClientListQueryKey(listSearch),
    queryFn: () => wmsClientApi.list(listSearch),
    enabled: options === undefined,
    staleTime: 60_000,
  })
  const entries = useMemo(
    () =>
      options ??
      (own.data?.items ?? [])
        .filter((client) => !client.isDeleted)
        .map((client) => ({ id: client.id, label: `${wmsClientLabel(client)}${client.isActive ? '' : ' (inaktiv)'}` })),
    [options, own.data],
  )
  const listed = value === null || entries.some((entry) => entry.id === value)
  const loading = options === undefined && own.isLoading

  return (
    <div className="flex min-w-0 items-center gap-3">
      <Label htmlFor={id}>{label}</Label>
      <Select
        id={id}
        className="w-72"
        disabled={disabled || loading}
        value={value ?? ''}
        onChange={(event) => onChange(event.target.value === '' ? null : event.target.value)}
      >
        {(allowAll || value === null) && <option value="">{allowAll ? allLabel : loading ? 'Lädt …' : '(bitte wählen)'}</option>}
        {!listed && value !== null && <option value={value}>(nicht in der Liste)</option>}
        {entries.map((entry) => (
          <option key={entry.id} value={entry.id}>
            {entry.label}
          </option>
        ))}
      </Select>
      {own.error && (
        <FieldHint tone="error" className="m-0">
          {own.error instanceof ApiError && own.error.status === 403
            ? 'Für die Auswahl der Lagerkunden fehlt das Leserecht der Maske «Lagerkunde».'
            : (own.error as Error).message}
        </FieldHint>
      )}
      {own.data !== undefined && own.data.totalCount > own.data.items.length && (
        <FieldHint tone="warning" className="m-0">
          Es werden nur die ersten {own.data.items.length} Lagerkunden angeboten.
        </FieldHint>
      )}
    </div>
  )
}
