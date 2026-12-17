import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ScreenProps } from '../../../../app/screenProps'
import {
  Banner,
  BannerAction,
  Bar,
  Button,
  Field,
  Label,
  ListMessage,
  Screen,
  ScreenTitle,
  SectionTitle,
  TextInput,
  Toolbar,
  ToolbarButton,
  ToolbarSeparator,
  ToolbarStatus,
} from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { useAuth } from '../../../auth/authContext'
import { ClientFilter } from '../shared/ClientFilter'
import { useLastClient } from '../shared/useLastClient'
import { DistanceDialog, type DistanceValue } from './DistanceDialog'
import { NameDialog } from './NameDialog'
import { PriceGrid } from './PriceGrid'
import { priceModelApi, priceModelLimits, priceModelQueryKey, type WmsPriceModel } from './priceModelApi'
import {
  buildPriceModelInput,
  type DistanceDraft,
  emptyPriceModelDraft,
  newPartKey,
  type PriceCell,
  type PriceModelDraft,
  priceModelDraftOf,
  type StepDraft,
  withGroup,
  withoutDistance,
  withoutStep,
} from './priceModelDraft'
import { StepAssignmentGrid } from './StepAssignmentGrid'
import { StepTotalsGrid } from './StepTotalsGrid'

// Maske «Artikel-Preismodell» (Schlüssel `ItemPriceModel`; Original `WCTX/ItemPriceModel`,
// `CTW/xsItemPriceModel.cs`; Entwurf 2.5, 4.4, WR-M25 bis WR-M29). Kopfzeile Lagerkunde · Preismodell ·
// «Neues Preismodell», «Neuer Schritt», «Neue Distanz»; darunter drei Raster übereinander (Preise 50 %,
// Schritte je Auftragstyp 30 %, Summe 20 %). Ein Lagerkunde hat ein Preismodell (Teil 1); gespeichert
// wird es als Ganzes mit «Speichern» (Ctrl+S), nicht Zelle für Zelle wie im Original. Rechte
// `warehouse.wms.pricemodels.*`; der Server prüft sie.

interface Editing {
  key: string
  version: number | null
  original: PriceModelDraft
  draft: PriceModelDraft
}

type DialogState =
  | { kind: 'none' }
  | { kind: 'newModel' }
  | { kind: 'newStep' }
  | { kind: 'editStep'; step: StepDraft }
  | { kind: 'newDistance' }
  | { kind: 'editDistance'; distance: DistanceDraft }

const sameDraft = (a: PriceModelDraft, b: PriceModelDraft) => JSON.stringify(a) === JSON.stringify(b)
const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))
const discardQuestion = 'Die Änderungen sind noch nicht gespeichert. Verwerfen?'

export function ItemPriceModelPage({ active, onDirtyChange }: ScreenProps) {
  const queryClient = useQueryClient()
  const { hasPermission } = useAuth()
  const canEdit = hasPermission('warehouse.wms.pricemodels.edit')
  const [clientId, setClientId] = useLastClient('ItemPriceModel')

  const modelQuery = useQuery({
    queryKey: priceModelQueryKey(clientId ?? ''),
    queryFn: () => priceModelApi.get(clientId ?? ''),
    enabled: clientId !== null,
    retry: false,
  })
  const model: WmsPriceModel | null = clientId !== null && modelQuery.data?.clientId === clientId ? modelQuery.data : null

  const loadedKey = `${clientId ?? '-'}:${model?.modelId ?? 'neu'}`
  const loadedVersion = model?.version ?? null
  const [storedEditing, setEditing] = useState<Editing>({ key: '', version: null, original: emptyPriceModelDraft(), draft: emptyPriceModelDraft() })
  let editing = storedEditing
  if (model !== null && (editing.key !== loadedKey || (editing.version !== loadedVersion && sameDraft(editing.draft, editing.original)))) {
    const fresh = priceModelDraftOf(model)
    editing = { key: loadedKey, version: loadedVersion, original: fresh, draft: fresh }
    setEditing(editing)
  }
  const draft = model !== null && editing.key === loadedKey ? editing.draft : emptyPriceModelDraft()
  const isDirty = model !== null && !sameDraft(editing.draft, editing.original)
  const outdated = model !== null && editing.version !== loadedVersion

  const [selected, setSelected] = useState<PriceCell | null>(null)
  const [dialog, setDialog] = useState<DialogState>({ kind: 'none' })
  const [error, setError] = useState<ApiError | null>(null)
  const [descriptionError, setDescriptionError] = useState<string | undefined>(undefined)
  const [invalidCells, setInvalidCells] = useState(0)

  const categories = useMemo(
    () => [...(model?.categories ?? [])].sort((a, b) => a.name.localeCompare(b.name, 'de-CH') || a.number.localeCompare(b.number)),
    [model],
  )
  const lineTypes = useMemo(() => [...(model?.lineTypes ?? [])].sort((a, b) => a.number - b.number), [model])
  // Ohne gewählte Zelle gilt die erste (Kategorie, Distanz), damit die Raster darunter etwas zeigen.
  const firstCategory = categories[0]
  const firstDistance = draft.distances[0]
  const validSelection =
    selected !== null && categories.some((category) => category.id === selected.categoryId) && draft.distances.some((distance) => distance.key === selected.distanceKey)
  const cell: PriceCell | null = validSelection ? selected : firstCategory !== undefined && firstDistance !== undefined ? { categoryId: firstCategory.id, distanceKey: firstDistance.key } : null

  const update = (change: (current: PriceModelDraft) => PriceModelDraft) => setEditing((current) => ({ ...current, draft: change(current.draft) }))

  const changeClient = (id: string | null) => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    setError(null)
    setDescriptionError(undefined)
    setSelected(null)
    setEditing((current) => ({ ...current, draft: current.original }))
    setClientId(id)
  }

  const save = useMutation({
    mutationFn: (job: { clientId: string; version: number | null; input: ReturnType<typeof buildPriceModelInput>['input'] }) =>
      priceModelApi.save(job.clientId, job.version, job.input),
    onSuccess: (saved) => {
      queryClient.setQueryData(priceModelQueryKey(saved.clientId), saved)
      setError(null)
      setInvalidCells(0)
      setSelected(null)
      const fresh = priceModelDraftOf(saved)
      setEditing({ key: `${saved.clientId}:${saved.modelId ?? 'neu'}`, version: saved.version, original: fresh, draft: fresh })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const busy = save.isPending
  const canSave = isDirty && !busy && canEdit && clientId !== null && draft.exists

  const { mutate: startSave } = save
  const onSave = useCallback(() => {
    if (!canSave || clientId === null) {
      return
    }
    if (editing.draft.description.trim() === '') {
      setDescriptionError('Bitte eine Bezeichnung des Preismodells eingeben.')
      document.getElementById('wms-pricemodel-name')?.focus()
      return
    }
    setDescriptionError(undefined)
    const { input, invalid } = buildPriceModelInput(editing.draft)
    setInvalidCells(invalid.length)
    if (invalid.length > 0) {
      setError(null)
      return
    }
    if (input.prices.length > priceModelLimits.prices) {
      setError(new ApiError(0, 'helios.client.too_many_prices', `Höchstens ${priceModelLimits.prices} Preise je Modell.`, []))
      return
    }
    startSave({ clientId, version: editing.version, input })
  }, [canSave, clientId, editing, startSave])

  const reload = () => {
    setError(null)
    setDescriptionError(undefined)
    setInvalidCells(0)
    setEditing((current) => ({ ...current, key: '' }))
    void modelQuery.refetch()
  }

  const onRefresh = () => {
    if (isDirty && !window.confirm(discardQuestion)) {
      return
    }
    reload()
  }

  useEffect(() => {
    if (!active) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        onSave()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [active, onSave])
  useEffect(() => {
    onDirtyChange?.(isDirty)
  }, [isDirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])
  useEffect(() => {
    if (!isDirty) {
      return
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', onBeforeUnload)
    return () => window.removeEventListener('beforeunload', onBeforeUnload)
  }, [isDirty])

  // ---- Änderungen am Arbeitsstand ----
  const addStep = (name: string, lineTypeNumber: number) =>
    update((current) => ({ ...current, steps: [...current.steps, { key: newPartKey(), id: null, lineTypeNumber, description: name }] }))

  const changeStep = (key: string, name: string, lineTypeNumber: number) =>
    update((current) => ({ ...current, steps: current.steps.map((step) => (step.key === key ? { ...step, description: name, lineTypeNumber } : step)) }))

  const deleteStep = (key: string) => update((current) => withoutStep(current, key))

  const addDistance = (value: DistanceValue) =>
    update((current) => ({ ...current, distances: [...current.distances, { key: newPartKey(), id: null, ...value }] }))

  const changeDistance = (key: string, value: DistanceValue) =>
    update((current) => ({ ...current, distances: current.distances.map((distance) => (distance.key === key ? { ...distance, ...value } : distance)) }))

  const deleteDistance = (key: string) => update((current) => withoutDistance(current, key))

  const toggleGroup = (lineTypeNumber: number, stepKey: string, on: boolean) => update((current) => withGroup(current, lineTypeNumber, stepKey, on))

  const editable = canEdit && !busy && draft.exists
  const noModel = model !== null && !draft.exists

  return (
    <Screen>
      <Toolbar>
        <ScreenTitle>Artikel-Preismodell</ScreenTitle>
        <ToolbarButton icon="save" primary onClick={onSave} disabled={!canSave} title="Speichern (Ctrl+S)">
          {busy ? 'Speichert …' : 'Speichern'}
        </ToolbarButton>
        <ToolbarSeparator />
        <ToolbarButton icon="refresh" onClick={onRefresh} disabled={busy || clientId === null || modelQuery.isFetching}>
          {modelQuery.isFetching ? 'Lädt …' : 'Aktualisieren'}
        </ToolbarButton>
        {!canEdit && <ToolbarStatus icon="lock">Nur Lesen</ToolbarStatus>}
        {isDirty && <ToolbarStatus tone="warning">Nicht gespeicherte Änderungen</ToolbarStatus>}
      </Toolbar>

      <Bar className="flex-wrap gap-y-1">
        <ClientFilter value={clientId} onChange={changeClient} disabled={busy} />
        <div className="flex min-w-0 items-center gap-3">
          <Label htmlFor="wms-pricemodel-name" required={draft.exists}>
            Preismodell
          </Label>
          <Field error={descriptionError}>
            <TextInput
              id="wms-pricemodel-name"
              className="w-64"
              maxLength={priceModelLimits.text}
              placeholder={noModel ? '(noch keines)' : undefined}
              readOnly={!editable}
              invalid={descriptionError !== undefined}
              value={draft.description}
              onChange={(event) => {
                setDescriptionError(undefined)
                update((current) => ({ ...current, description: event.target.value }))
              }}
            />
          </Field>
        </div>
        <Button size="sm" icon="plus" disabled={!noModel || !canEdit || busy} onClick={() => setDialog({ kind: 'newModel' })}>
          Neues Preismodell
        </Button>
        <Button size="sm" icon="plus" disabled={!editable} onClick={() => setDialog({ kind: 'newStep' })}>
          Neuer Schritt
        </Button>
        <Button size="sm" icon="plus" disabled={!editable} onClick={() => setDialog({ kind: 'newDistance' })}>
          Neue Distanz
        </Button>
      </Bar>

      {(error ?? modelQuery.error) && (
        <Banner tone="error" role="alert">
          <p className="font-medium">{(error ?? (modelQuery.error as Error)).message}</p>
          {error?.isConflict && !outdated && <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>}
        </Banner>
      )}
      {outdated && (
        <Banner tone="warning" role="status">
          <p className="font-medium">Das Preismodell wurde inzwischen geändert. Ihre Eingaben beruhen auf dem früheren Stand.</p>
          <BannerAction onClick={reload}>Aktuellen Stand laden (Eingaben verwerfen)</BannerAction>
        </Banner>
      )}
      {invalidCells > 0 && (
        <Banner tone="error" role="alert">
          <p className="font-medium">
            {invalidCells === 1 ? 'Ein Preis ist' : `${invalidCells} Preise sind`} ungültig (rot markiert): erlaubt sind Beträge ab 0 mit höchstens zwei Nachkommastellen; leer heisst kein Preis.
          </p>
        </Banner>
      )}

      {clientId === null ? (
        <ListMessage>Bitte einen Lagerkunden wählen.</ListMessage>
      ) : model === null ? (
        modelQuery.isLoading ? <ListMessage loading>Lädt …</ListMessage> : null
      ) : noModel ? (
        <ListMessage>Dieser Lagerkunde hat noch kein Preismodell. «Neues Preismodell» legt eines an.</ListMessage>
      ) : (
        <div className="flex min-h-0 flex-1 flex-col">
          <section aria-labelledby="wms-price-grid" className="flex min-h-0 basis-1/2 flex-col border-b border-line">
            <SectionTitle id="wms-price-grid" level={3} rule={false} className="mb-0 px-3 pt-2">
              Preise
            </SectionTitle>
            <div className="min-h-0 flex-1 overflow-auto">
              {categories.length === 0 ? (
                <ListMessage dense>Der Lagerkunde hat keine Kategorie; Kategorien pflegt die Maske «Kundenartikel-Kategorie».</ListMessage>
              ) : (
                <PriceGrid
                  categories={categories}
                  distances={draft.distances}
                  steps={draft.steps}
                  lineTypes={lineTypes}
                  prices={draft.prices}
                  defaultDistanceId={model.defaultDistanceId}
                  selected={cell}
                  disabled={!editable}
                  onSelect={setSelected}
                  onPrice={(key, text) => {
                    setInvalidCells(0)
                    update((current) => ({ ...current, prices: { ...current.prices, [key]: text } }))
                  }}
                  onEditDistance={(distance) => setDialog({ kind: 'editDistance', distance })}
                  onEditStep={(step) => setDialog({ kind: 'editStep', step })}
                />
              )}
              {categories.length > 0 && draft.steps.length === 0 && <ListMessage dense>Noch kein Prozessschritt: «Neuer Schritt» legt einen an.</ListMessage>}
            </div>
          </section>
          <section aria-labelledby="wms-price-groups" className="flex min-h-0 basis-[30%] flex-col border-b border-line">
            <SectionTitle id="wms-price-groups" level={3} rule={false} className="mb-0 px-3 pt-2">
              Schritte je Auftragstyp
            </SectionTitle>
            <div className="min-h-0 flex-1 overflow-auto">
              <StepAssignmentGrid
                lineTypes={lineTypes}
                steps={draft.steps}
                groups={draft.groups}
                prices={draft.prices}
                selected={cell}
                disabled={!editable}
                onToggle={toggleGroup}
              />
            </div>
          </section>
          <section aria-labelledby="wms-price-totals" className="flex min-h-0 basis-1/5 flex-col">
            <SectionTitle id="wms-price-totals" level={3} rule={false} className="mb-0 px-3 pt-2">
              Summe
            </SectionTitle>
            <div className="min-h-0 flex-1 overflow-auto">
              <StepTotalsGrid lineTypes={lineTypes} steps={draft.steps} groups={draft.groups} prices={draft.prices} selected={cell} />
            </div>
          </section>
        </div>
      )}

      {dialog.kind === 'newModel' && (
        <NameDialog
          title="Neues Preismodell"
          onClose={() => setDialog({ kind: 'none' })}
          onSubmit={({ name }) => {
            setDialog({ kind: 'none' })
            update((current) => ({ ...current, exists: true, description: name }))
          }}
        />
      )}
      {dialog.kind === 'newStep' && (
        <NameDialog
          title="Neuer Schritt"
          lineTypes={lineTypes}
          onClose={() => setDialog({ kind: 'none' })}
          onSubmit={({ name, lineTypeNumber }) => {
            setDialog({ kind: 'none' })
            addStep(name, lineTypeNumber)
          }}
        />
      )}
      {dialog.kind === 'editStep' && (
        <NameDialog
          title="Schritt ändern"
          initialName={dialog.step.description}
          lineTypes={lineTypes}
          initialLineType={dialog.step.lineTypeNumber}
          onClose={() => setDialog({ kind: 'none' })}
          onDelete={() => {
            if (window.confirm(`Soll der Schritt «${dialog.step.description}» gelöscht werden? Seine Preise und Zuordnungen fallen weg.`)) {
              setDialog({ kind: 'none' })
              deleteStep(dialog.step.key)
            }
          }}
          onSubmit={({ name, lineTypeNumber }) => {
            setDialog({ kind: 'none' })
            changeStep(dialog.step.key, name, lineTypeNumber)
          }}
        />
      )}
      {dialog.kind === 'newDistance' && (
        <DistanceDialog
          title="Neue Distanz"
          others={draft.distances}
          onClose={() => setDialog({ kind: 'none' })}
          onSubmit={(value) => {
            setDialog({ kind: 'none' })
            addDistance(value)
          }}
        />
      )}
      {dialog.kind === 'editDistance' && (
        <DistanceDialog
          title="Distanz ändern"
          initial={dialog.distance}
          others={draft.distances.filter((distance) => distance.key !== dialog.distance.key)}
          onClose={() => setDialog({ kind: 'none' })}
          onDelete={() => {
            if (window.confirm(`Soll die Distanz «${dialog.distance.description}» gelöscht werden? Ihre Preise fallen weg.`)) {
              setDialog({ kind: 'none' })
              deleteDistance(dialog.distance.key)
            }
          }}
          onSubmit={(value) => {
            setDialog({ kind: 'none' })
            changeDistance(dialog.distance.key, value)
          }}
        />
      )}
    </Screen>
  )
}
