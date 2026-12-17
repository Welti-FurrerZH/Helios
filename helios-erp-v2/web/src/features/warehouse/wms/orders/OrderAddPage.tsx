import { useMutation, useQuery } from '@tanstack/react-query'
import { type FormEvent, type JSX, useEffect, useId, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Button,
  Chip,
  Field,
  FieldHint,
  Fieldset,
  FormGrid,
  Label,
  Panel,
  ResultItem,
  ResultList,
  ResultMessage,
  Screen,
  ScreenTitle,
  SearchInput,
  Select,
  TextInput,
  Toolbar,
} from '../../../../components/ui'
import { formatOrderNumber } from '../../../../lib/orderNumber'
import { useAuth } from '../../../auth/authContext'
import { projectChecklistApi, projectChecklistsQueryKey } from '../../../project/checklists/projectChecklistApi'
import { type DossierOption, dossiersQueryKey, dossierStates, formatDossierNumber, stateOf } from '../../../project/dossiers/dossierApi'
import { useOfferDepartments } from '../../../quotation/offers/OfferHeaderForm'
import { wmsClientApi, wmsClientLimits, wmsClientListQueryKey, wmsClientQueryKey } from '../clients/wmsClientApi'
import { wmsClientLabel } from '../shared/wmsFormat'
import { orderAddApi, orderAddDossierSearch, orderAddPermissions, searchOrderAddDossiers, type WmsOrderCreated } from './orderAddApi'
import { type DossierChoice, hasMoreDossiers, offeredDossiers, orderArea } from './wmsOrderRules'

// Maske «Auftrag Schnellerfassung» (Entwurf Teil 2 2.6, 3.5, 4.5, 5.5; Original `WCTX/OrderAdd`, 600 × 480,
// `WCTX/Dispo:153`; Ablauf `CTW/xsOrderAddManager.cs:75-98`). Zwei Blöcke wie im Original: «Auftrag»
// (früher «XS:Dispo»: Bereich/Sparte, Kunde, Dossier, Checkliste) und «Lager» (früher «XS:Lager»:
// Lagerkunde, Sparte); Knopf «Auftrag erstellen» rechts unten. Berichtigt (A-WM-04, FW-11): eine
// Speicherung statt zwei ohne Transaktion, kein zweites WMS-Dossier und keine zweite Checkliste, der
// angemeldete Benutzer statt fester Benutzer. Nach dem Erfolg öffnet die Maske das Dossier (wie das
// Original) und nennt die Auftragsnummer mit Sprung in «Auftrag» (WR-M35).

const clientListSearch = { pageSize: wmsClientLimits.pageSize } as const

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : 'Der Aufruf ist gescheitert.')

/** Warum in diesem Dossier kein Auftrag entsteht (wie «Neu» im Auftrag); `null` = wählbar. */
function dossierLock(dossier: DossierOption): string | null {
  const state = stateOf(dossier.state)
  if (dossier.isDeleted) {
    return 'Das Dossier ist gelöscht.'
  }
  if (!dossier.isActive || state === dossierStates.inactive) {
    return 'Das Dossier ist nicht aktiv.'
  }
  if (state === dossierStates.closed) {
    return 'Das Dossier ist abgeschlossen.'
  }
  return null
}

export function OrderAddPage({ onDirtyChange, openScreen }: ScreenProps): JSX.Element {
  const baseId = useId()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission(orderAddPermissions.edit)
  const canListClients = hasPermission(orderAddPermissions.clientsView)
  const { departments } = useOfferDepartments()

  const [clientId, setClientId] = useState<string | null>(null)
  const [clientBranchId, setClientBranchId] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [branchId, setBranchId] = useState('')
  const [dossier, setDossier] = useState<DossierOption | null>(null)
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [checklistId, setChecklistId] = useState('')
  const [missing, setMissing] = useState(false)
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [created, setCreated] = useState<{ result: WmsOrderCreated; opened: boolean } | null>(null)

  // Lagerkunden im Sichtbereich (Route der Lagerkunden, Recht «Lagerkunde – Anzeigen»).
  const clientList = useQuery({ queryKey: wmsClientListQueryKey(clientListSearch), queryFn: () => wmsClientApi.list(clientListSearch), staleTime: 60_000 })
  const clientOptions = (clientList.data?.items ?? []).filter((entry) => !entry.isDeleted && (entry.isActive || entry.id === clientId))
  const client = useQuery({
    queryKey: wmsClientQueryKey(clientId ?? ''),
    queryFn: () => wmsClientApi.get(clientId ?? ''),
    enabled: clientId !== null,
  })
  const chosenClient = clientId !== null && client.data?.id === clientId ? client.data : undefined
  const clientBranches = (chosenClient?.branches ?? []).slice().sort((left, right) => left.number - right.number)

  // Bereich und Sparte: Vorgabe des Lagerkunden (WR-M31); sie grenzen die Dossiers ein.
  useEffect(() => {
    if (chosenClient !== undefined) {
      setDepartmentId(chosenClient.departmentId)
      setBranchId(chosenClient.branchId)
    }
  }, [chosenClient?.id])

  const department = departments.find((entry) => entry.id === departmentId)
  const departmentBranches = (department?.branches ?? []).filter((branch) => !branch.isDeleted || branch.id === branchId)

  /** «Nr. Bereich / Nr. Sparte» für Hinweise. */
  const areaLabel = (areaDepartmentId: string, areaBranchId: string | null) => {
    const found = departments.find((entry) => entry.id === areaDepartmentId)
    const branch = found?.branches.find((entry) => entry.id === areaBranchId)
    return [found && `${found.number} ${found.name}`, branch && `${branch.number} ${branch.name}`].filter(Boolean).join(' / ')
  }

  // Wie das Original (`WCTX/OrderAdd:84-96`) lädt schon die Wahl des Lagerkunden die offenen Dossiers seines Kunden in
  // Bereich und Sparte; der Suchtext grenzt nur weiter ein.
  const customerId = chosenClient?.customerId
  const search = useMemo(
    () => (customerId === undefined ? null : orderAddDossierSearch({ term, customerId, departmentId, branchId })),
    [term, customerId, departmentId, branchId],
  )
  const results = useQuery({
    queryKey: [...dossiersQueryKey, 'options', search],
    queryFn: () => (search === null ? Promise.reject(new Error('Zuerst den Lagerkunden wählen.')) : searchOrderAddDossiers(search)),
    enabled: search !== null,
  })
  // Nur Dossiers des Kunden des Lagerkunden in Bereich und Sparte (WR-M31): die Route grenzt nach Kunden-Id und Sparte
  // ein, die Maske prüft beides noch einmal; den Kunden prüft der Server beim Anlegen (`wms.order.dossier_not_of_customer`).
  const { offered, hidden }: { offered: DossierChoice[]; hidden: number } =
    chosenClient === undefined ? { offered: [], hidden: 0 } : offeredDossiers(results.data?.items ?? [], chosenClient, branchId)
  const moreDossiers = hasMoreDossiers(results.data)

  // Ohne Dossier entsteht das Monatsdossier in Bereich und Sparte des Lagerkunden; Bereich und Sparte der Maske
  // grenzen dann nur die Dossiersuche ein, die Checklisten richten sich nach dem Bereich des Auftrags.
  const area = chosenClient === undefined ? null : orderArea(dossier, chosenClient)
  const filterOnly = area !== null && area.isMonthDossier && (departmentId !== area.departmentId || (branchId || null) !== area.branchId)
  const checklistParams = useMemo(
    () => ({ isProject: false, departmentId: area?.departmentId || undefined, branchId: area?.branchId || undefined }),
    [area?.departmentId, area?.branchId],
  )
  const checklists = useQuery({
    queryKey: [...projectChecklistsQueryKey, 'options', checklistParams],
    queryFn: () => projectChecklistApi.options(checklistParams),
    enabled: chosenClient !== undefined,
  })
  const selectableChecklists = (checklists.data ?? []).filter((checklist) => !checklist.isDeleted && !checklist.isProject)
  const clientChecklist = selectableChecklists.find((checklist) => checklist.id === chosenClient?.orderChecklistId)

  const dirty = created === null && (clientId !== null || dossier !== null || checklistId !== '')
  useEffect(() => {
    onDirtyChange?.(dirty)
  }, [dirty, onDirtyChange])

  const create = useMutation({
    mutationFn: () =>
      orderAddApi.create({
        requestId,
        clientId: clientId ?? '',
        clientBranchId: clientBranchId || null,
        dossierId: dossier?.id ?? null,
        checklistId: checklistId || null,
      }),
    onSuccess: (result) => {
      // Wie das Original: die Maske «Dossier» mit dem Dossier öffnen (`CTW/xsOrderAddManager.cs:75-98`).
      const opened = openScreen?.('Project', { recordId: result.dossierId }) === 'opened'
      setCreated({ result, opened })
      setRequestId(crypto.randomUUID())
      setDossier(null)
      setChecklistId('')
      setText('')
      setTerm('')
      setMissing(false)
    },
  })
  const busy = create.isPending

  const chooseClient = (next: string | null) => {
    setClientId(next)
    setClientBranchId('')
    setDossier(null)
    setChecklistId('')
    setTerm('')
    setCreated(null)
    create.reset()
  }

  const branchMissing = clientBranches.length > 0 && clientBranchId === ''
  const lock = dossier === null ? null : dossierLock(dossier)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (busy || !canEdit) {
      return
    }
    if (clientId === null || branchMissing || departmentId === '' || (departmentBranches.length > 0 && branchId === '')) {
      setMissing(true)
      return
    }
    if (lock !== null) {
      return
    }
    setCreated(null)
    create.mutate()
  }

  const findDossier = () => setTerm(text.trim())

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Auftrag Schnellerfassung</ScreenTitle>
      </Toolbar>
      {!canEdit && <Banner tone="info">Sie dürfen hier keine Aufträge anlegen (Recht «Auftrag Schnellerfassung – Ändern»).</Banner>}
      {canEdit && !canListClients && <Banner tone="info">Die Auswahl der Lagerkunden braucht das Recht «Lagerkunde – Anzeigen».</Banner>}
      {create.error && (
        <Banner tone="error" role="alert">
          {messageOf(create.error)}
        </Banner>
      )}
      {created !== null && (
        <Banner
          tone="success"
          role="status"
          action={
            <BannerAction onClick={() => openScreen?.('Order', { recordId: created.result.orderId })}>
              {`Auftrag ${formatOrderNumber(created.result.orderNumber) || created.result.orderNumber} öffnen`}
            </BannerAction>
          }
        >
          {`Auftrag ${formatOrderNumber(created.result.orderNumber) || created.result.orderNumber} ${created.result.wasCreated ? 'angelegt' : 'war schon angelegt'}.${created.opened ? ' Das Dossier ist geöffnet.' : ''}`}
        </Banner>
      )}
      <Panel as="form" noValidate scroll className="max-h-none flex-1" onSubmit={submit}>
        <div className="flex max-w-[40rem] flex-col gap-3">
          <Fieldset framed legend="Auftrag" disabled={busy || !canEdit}>
            <FormGrid className="grid-cols-[8rem_minmax(0,1fr)]">
              <Label htmlFor={`${baseId}-department`} required>
                Bereich/Sparte
              </Label>
              <Field
                error={missing && (departmentId === '' || (departmentBranches.length > 0 && branchId === '')) ? 'Bitte Bereich und Sparte wählen.' : undefined}
                hint={filterOnly ? 'Grenzt nur die Dossiersuche ein; ohne Dossier gilt der Bereich des Lagerkunden.' : undefined}
              >
                <div className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-2">
                  <Select
                    id={`${baseId}-department`}
                    aria-required
                    value={departmentId}
                    onChange={(event) => {
                      setDepartmentId(event.target.value)
                      setBranchId('')
                      setDossier(null)
                      setChecklistId('')
                    }}
                  >
                    <option value="">(Bereich wählen)</option>
                    {departments
                      .filter((entry) => !entry.isDeleted || entry.id === departmentId)
                      .map((entry) => (
                        <option key={entry.id} value={entry.id}>
                          {`${entry.number} ${entry.name}`}
                        </option>
                      ))}
                  </Select>
                  <Select
                    aria-label="Sparte"
                    aria-required
                    value={branchId}
                    disabled={departmentBranches.length === 0}
                    onChange={(event) => {
                      setBranchId(event.target.value)
                      setDossier(null)
                      setChecklistId('')
                    }}
                  >
                    <option value="">{departmentBranches.length === 0 ? '(keine Sparte)' : '(Sparte wählen)'}</option>
                    {departmentBranches.map((branch) => (
                      <option key={branch.id} value={branch.id}>
                        {`${branch.number} ${branch.name}`}
                      </option>
                    ))}
                  </Select>
                </div>
              </Field>

              <Label htmlFor={`${baseId}-customer`} required>
                Kunde
              </Label>
              <Field hint={chosenClient === undefined ? undefined : 'Kunde des Lagerkunden'}>
                <TextInput id={`${baseId}-customer`} readOnly value={chosenClient?.customerName ?? ''} placeholder="(aus dem Lagerkunden)" />
              </Field>

              <Label htmlFor={`${baseId}-dossier`}>Dossier</Label>
              <Field>
                {dossier === null ? (
                  <div>
                    <div className="flex gap-2">
                      <SearchInput
                        id={`${baseId}-dossier`}
                        placeholder={chosenClient === undefined ? '(zuerst den Lagerkunden wählen)' : 'Dossier-Nr. oder Bezeichnung'}
                        disabled={chosenClient === undefined}
                        value={text}
                        maxLength={100}
                        onChange={(event) => setText(event.target.value)}
                        onKeyDown={(event) => {
                          if (event.key === 'Enter') {
                            event.preventDefault()
                            findDossier()
                          }
                        }}
                      />
                      <Button disabled={chosenClient === undefined || text.trim() === term} onClick={findDossier}>
                        Suchen
                      </Button>
                    </div>
                    {search !== null && chosenClient !== undefined && (
                      <ResultList>
                        {results.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                        {results.error && <ResultMessage tone="error">{messageOf(results.error)}</ResultMessage>}
                        {!results.isFetching && !results.error && offered.length === 0 && (
                          <ResultMessage>{`Kein offenes Dossier von ${chosenClient.customerName} gefunden.`}</ResultMessage>
                        )}
                        {offered.map((option) => (
                          <ResultItem
                            key={option.id}
                            detail={option.customerName}
                            onClick={() => {
                              setDossier(option)
                              setChecklistId('')
                              setText('')
                              setTerm('')
                            }}
                          >
                            {`${formatDossierNumber(option.number)} ${option.name1 || '(ohne Bezeichnung)'}`}
                          </ResultItem>
                        ))}
                        {hidden > 0 && <ResultMessage>{`${hidden} ${hidden === 1 ? 'Dossier' : 'Dossiers'} anderer Sparten ausgeblendet.`}</ResultMessage>}
                        {!results.isFetching && moreDossiers && <ResultMessage>Weitere Treffer – Suche eingrenzen.</ResultMessage>}
                      </ResultList>
                    )}
                    <FieldHint>
                      {area === null ? 'leer = Monatsdossier des Lagerkunden' : `leer = Monatsdossier des Lagerkunden in ${areaLabel(area.departmentId, area.branchId) || 'seinem Bereich'}`}
                    </FieldHint>
                  </div>
                ) : (
                  <div className="py-1">
                    <Chip
                      removeLabel="Anderes Dossier wählen"
                      onRemove={() => {
                        setDossier(null)
                        setChecklistId('')
                      }}
                    >
                      {`${formatDossierNumber(dossier.number)} ${dossier.name1}`}
                    </Chip>
                    {lock !== null && <FieldHint tone="error">{`${lock} Darin entsteht kein Auftrag.`}</FieldHint>}
                  </div>
                )}
              </Field>

              <Label htmlFor={`${baseId}-checklist`}>Checkliste</Label>
              <Field error={checklists.isError ? 'Die Checklisten konnten nicht geladen werden.' : undefined}>
                <Select id={`${baseId}-checklist`} value={checklistId} disabled={chosenClient === undefined} onChange={(event) => setChecklistId(event.target.value)}>
                  <option value="">
                    {chosenClient === undefined
                      ? '(zuerst den Lagerkunden wählen)'
                      : clientChecklist !== undefined
                        ? `(die des Lagerkunden: ${clientChecklist.name})`
                        : '(die des Lagerkunden bzw. der Sparte)'}
                  </option>
                  {selectableChecklists.map((checklist) => (
                    <option key={checklist.id} value={checklist.id}>
                      {checklist.name}
                    </option>
                  ))}
                </Select>
              </Field>
            </FormGrid>
          </Fieldset>

          <Fieldset framed legend="Lager" disabled={busy || !canEdit}>
            <FormGrid className="grid-cols-[8rem_minmax(0,1fr)]">
              <Label htmlFor={`${baseId}-client`} required>
                Lagerkunde
              </Label>
              <Field
                error={
                  missing && clientId === null
                    ? 'Bitte den Lagerkunden wählen.'
                    : clientList.error
                      ? messageOf(clientList.error)
                      : client.error
                        ? messageOf(client.error)
                        : undefined
                }
              >
                <Select
                  id={`${baseId}-client`}
                  aria-required
                  value={clientId ?? ''}
                  disabled={clientList.isLoading}
                  onChange={(event) => chooseClient(event.target.value === '' ? null : event.target.value)}
                >
                  <option value="">{clientList.isLoading ? 'Lädt …' : '(Lagerkunde wählen)'}</option>
                  {clientOptions.map((entry) => (
                    <option key={entry.id} value={entry.id}>
                      {`${wmsClientLabel(entry)}${entry.isActive ? '' : ' (inaktiv)'}`}
                    </option>
                  ))}
                </Select>
              </Field>
              {clientBranches.length > 0 && (
                <>
                  <Label htmlFor={`${baseId}-client-branch`} required>
                    Sparte
                  </Label>
                  <Field error={missing && branchMissing ? 'Bitte die Sparte des Lagerkunden wählen.' : undefined}>
                    <Select id={`${baseId}-client-branch`} aria-required value={clientBranchId} onChange={(event) => setClientBranchId(event.target.value)}>
                      <option value="">(Sparte wählen)</option>
                      {clientBranches.map((branch) => (
                        <option key={branch.id} value={branch.id}>
                          {`${branch.number} ${branch.abbreviation || branch.name}`}
                        </option>
                      ))}
                    </Select>
                  </Field>
                </>
              )}
            </FormGrid>
          </Fieldset>

          <div className="flex justify-end">
            <Button type="submit" variant="primary" disabled={busy || !canEdit || clientId === null || lock !== null}>
              {busy ? 'Erstellt …' : 'Auftrag erstellen'}
            </Button>
          </div>
        </div>
      </Panel>
    </Screen>
  )
}
