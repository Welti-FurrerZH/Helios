import { useQuery } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Banner, Button, Dialog, DialogActions, Field, FieldHint, FormGrid, Select, TextInput } from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { departmentsApi } from '../../../systemadmin/departments/departmentsApi'
import { locationOptionsQueryKey, structureApi, type LocationOptionSearch } from '../../structure/structureApi'
import { messageOf, storagePermissions } from '../shared/storageFormat'
import { PdfButtons, PdfResult, usePdfJob } from '../shared/storagePdf'
import { customerStorageQueryKey, occupancyListPath, storageListPath, storageLists, type StorageCapabilities, type StorageListKind } from './customerStorageApi'

// «Drucken» der Maske «Kundenlager» (Original Reportauswahl der Firma 1; Entwurf Kundenlager 5.7): Dialog
// «Liste wählen» mit den vier Listen. 1 und 2 nehmen einen Stichtag (leer: heutiger Stand), 3 druckt
// Journal und Inventar des Auftrags, 12 «Kundenlager Lagerliste» braucht keinen Auftrag und fragt Bereich
// (Vorgabe: der eigene; alle Bereiche nur für Administratoren) und Lager. Der gewählte Bereich filtert
// (A-KL-24). Das PDF öffnet sich in einem neuen Reiter; Drucken ändert nichts.

/** Lagerhäuser (Art 1) für die Wahl «Lager» der Liste 12. */
const warehouseSearch: LocationOptionSearch = { kinds: [1], page: 1, pageSize: 200 }

interface Props {
  capabilities: StorageCapabilities
  /** Geladener Auftrag; ohne ihn steht nur die Liste 12 zur Wahl. */
  order: { orderId: string; number: number } | null
  onClose: () => void
}

export function StoragePrintDialog({ capabilities, order, onClose }: Props) {
  const { hasPermission, session } = useAuth()
  const isAdministrator = hasPermission(storagePermissions.administrator)
  const ownDepartmentId = session?.department?.id ?? ''
  const [kind, setKind] = useState<StorageListKind>(order === null ? 12 : 1)
  const [cutoff, setCutoff] = useState('')
  const [departmentId, setDepartmentId] = useState(ownDepartmentId)
  const [warehouseId, setWarehouseId] = useState('')
  const job = usePdfJob()

  const departments = useQuery({
    queryKey: [...customerStorageQueryKey, 'departments'],
    queryFn: () => departmentsApi.options({}),
    staleTime: 5 * 60_000,
    enabled: kind === 12,
  })
  const warehouses = useQuery({
    queryKey: locationOptionsQueryKey(warehouseSearch),
    queryFn: () => structureApi.options(warehouseSearch),
    staleTime: 60_000,
    enabled: kind === 12,
  })

  const list = storageLists.find((entry) => entry.kind === kind) ?? storageLists[0]
  const needsOrder = kind !== 12
  const problem = needsOrder && order === null ? 'Diese Liste braucht einen geladenen Auftrag.' : null

  const change = (apply: () => void) => {
    apply()
    job.reset()
  }

  /** Muss im Klick laufen, damit der Browser den neuen Reiter zulässt. */
  const print = (event: FormEvent) => {
    event.preventDefault()
    if (job.busy || problem !== null) {
      return
    }
    if (kind === 12) {
      job.start(list.title, occupancyListPath(isAdministrator ? departmentId : '', warehouseId), 'Kundenlager-Lagerliste.pdf')
    } else if (order !== null) {
      job.start(list.title, storageListPath(order.orderId, kind, cutoff), `Kundenlager-${formatOrderNumber(order.number)}.pdf`)
    }
  }

  return (
    <Dialog title="Liste wählen" size="md" onClose={onClose} dismissible={!job.busy}>
      <form onSubmit={print} noValidate className="flex flex-col gap-3.5">
        <FormGrid as="fieldset" disabled={job.busy} className="grid-cols-[7rem_minmax(0,1fr)] items-center gap-x-3 gap-y-1.5">
          <Field label="Liste" htmlFor="storage-print-list">
            <Select id="storage-print-list" autoFocus value={kind} onChange={(event) => change(() => setKind(Number(event.target.value) as StorageListKind))}>
              {storageLists.map((entry) => (
                <option key={entry.kind} value={entry.kind} disabled={entry.kind !== 12 && order === null}>
                  {`${entry.kind} ${entry.title}`}
                </option>
              ))}
            </Select>
          </Field>
          {needsOrder && (
            <Field label="Auftrag">
              <span className="tabular-nums">{order === null ? '–' : formatOrderNumber(order.number)}</span>
            </Field>
          )}
          {(kind === 1 || kind === 2) && (
            <Field label="Stichtag" htmlFor="storage-print-cutoff" hint="Ohne Stichtag: der heutige Stand.">
              <TextInput id="storage-print-cutoff" type="date" className="w-40" value={cutoff} onChange={(event) => change(() => setCutoff(event.target.value))} />
            </Field>
          )}
          {kind === 12 && (
            <>
              <Field label="Bereich" htmlFor="storage-print-department">
                <Select
                  id="storage-print-department"
                  value={departmentId}
                  disabled={!isAdministrator || departments.isLoading}
                  title={isAdministrator ? undefined : 'Den Bereich wählt nur ein Administrator.'}
                  onChange={(event) => change(() => setDepartmentId(event.target.value))}
                >
                  {isAdministrator && <option value="">(alle Bereiche)</option>}
                  {!isAdministrator && departmentId === '' && <option value="">(eigener Bereich)</option>}
                  {(departments.data ?? [])
                    .filter((entry) => !entry.isDeleted || entry.id === departmentId)
                    .map((entry) => (
                      <option key={entry.id} value={entry.id}>
                        {entry.name}
                      </option>
                    ))}
                </Select>
              </Field>
              <Field label="Lager" htmlFor="storage-print-warehouse" error={warehouses.error ? `Die Lager konnten nicht geladen werden: ${messageOf(warehouses.error)}` : undefined}>
                <Select id="storage-print-warehouse" value={warehouseId} disabled={warehouses.isLoading} onChange={(event) => change(() => setWarehouseId(event.target.value))}>
                  <option value="">(alle Lager)</option>
                  {(warehouses.data?.items ?? []).map((entry) => (
                    <option key={entry.id} value={entry.id}>
                      {entry.path}
                    </option>
                  ))}
                </Select>
              </Field>
            </>
          )}
        </FormGrid>

        {problem !== null && (
          <FieldHint tone="error" role="alert" className="mt-0">
            {problem}
          </FieldHint>
        )}
        {!capabilities.printLayout && (
          <Banner tone="warning" role="status" card>
            <p>Der Briefkopf ist nicht angeschlossen: Die Liste wird ohne Briefkopf gedruckt.</p>
          </Banner>
        )}
        <FieldHint className="mt-0">Das PDF öffnet sich in einem neuen Reiter des Browsers.</FieldHint>
        <PdfResult job={job} />

        <DialogActions>
          <PdfButtons job={job} />
          <Button onClick={onClose} disabled={job.busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" icon="print" disabled={job.busy || problem !== null}>
            {job.busy ? 'Erstellt …' : 'Drucken'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
