import { useMutation, useQuery } from '@tanstack/react-query'
import { useId, useMemo, useState } from 'react'
import {
  Banner,
  BannerAction,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  Fieldset,
  ResultItem,
  ResultList,
  ResultMessage,
  SearchInput,
  Select,
  TextInput,
} from '../../../../components/ui'
import type { ApiError } from '../../../../lib/api'
import { type ProjectChecklistTemplate, projectChecklistApi, projectChecklistsQueryKey } from '../../checklists/projectChecklistApi'
import { dossierApi, type DossierOption, dossiersQueryKey, dossierStates, formatDossierNumber } from '../dossierApi'
import { type DossierOrderRow, descendantsOf, orderFailure, orderLabel, orderRowKey } from './dossierOrderApi'

// Dialoge der Auftragsliste im Dossier (Entwurf 2.2): Auftrags-Checkliste wählen (für «Hinzufügen»
// und «Checkliste nachtragen», Original `dlgSelectChecklist`), «Auftrag kopieren» (`dlgCopyOrder`)
// und «Transfer» (`dlgTransferOrder`). Jeder Dialog sendet genau einen Befehl; was danach neu zu
// laden und zu wählen ist, erledigt der Aufrufer in `submit`.

const noTemplates: ProjectChecklistTemplate[] = []

/** Auftrags-Checklisten zur Wahl (R-11): ohne «Projekt», nicht gelöscht, Sparte des Dossiers. */
function useOrderChecklists(branchId: string | null) {
  const query = useQuery({
    queryKey: [...projectChecklistsQueryKey, 'options', 'order', branchId ?? ''],
    queryFn: () => projectChecklistApi.options({ branchId: branchId ?? undefined, isProject: false }),
  })
  // Die API liefert auch Checklisten ohne Sparte; gewählt werden darf nur eine der Sparte des Dossiers.
  const choices = (query.data ?? noTemplates).filter((template) => !template.isProject && !template.isDeleted && template.branchId === branchId)
  return { query, choices }
}

function ErrorBanner({ error }: { error: ApiError | null }) {
  if (error === null) {
    return null
  }
  return (
    <Banner tone="error" role="alert" card>
      <p className="font-medium">{error.message}</p>
      {error.details.length > 1 && (
        <ul className="mt-1 list-inside list-disc text-xs">
          {error.details.map((detail) => (
            <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
          ))}
        </ul>
      )}
    </Banner>
  )
}

/** Auswahl der Auftrags-Checkliste (Pflicht); Hinweis, wenn die Sparte keine hat. */
function ChecklistField(props: {
  id: string
  branchId: string | null
  value: string
  disabled: boolean
  onChange: (value: string) => void
  checklists: ReturnType<typeof useOrderChecklists>
  autoFocus?: boolean
}) {
  const { query, choices } = props.checklists
  const hint =
    props.branchId === null ? 'Das Dossier hat keine Sparte.'
    : !query.isLoading && !query.error && choices.length === 0 ? 'Für die Sparte des Dossiers gibt es keine Auftrags-Checkliste.'
    : undefined
  return (
    <>
      {query.error && (
        <Banner tone="error" role="alert" card action={<BannerAction onClick={() => void query.refetch()}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Checklisten konnten nicht geladen werden.</p>
        </Banner>
      )}
      <Field label="Checkliste" htmlFor={props.id} layout="stacked" required hint={hint}>
        <Select
          id={props.id}
          autoFocus={props.autoFocus}
          aria-required="true"
          value={props.value}
          disabled={props.disabled || query.isLoading}
          onChange={(event) => props.onChange(event.target.value)}
        >
          <option value="">{query.isLoading ? 'Lädt …' : '(Checkliste wählen)'}</option>
          {choices.map((template) => (
            <option key={template.id} value={template.id}>
              {template.name}
            </option>
          ))}
        </Select>
      </Field>
    </>
  )
}

// ---------------------------------------------------------------------------------------------
// Auftrags-Checkliste wählen: «Hinzufügen», «Checkliste nachtragen»
// ---------------------------------------------------------------------------------------------

export interface OrderChecklistDialogProps {
  /** «Auftrag hinzufügen» bzw. «Auftrags-Checkliste». */
  title: string
  /** Erläuterung über dem Feld, z. B. welcher Auftrag die Checkliste erhält. */
  intro?: string
  /** Sparte des Dossiers (R-11). */
  branchId: string | null
  onClose: () => void
  /** Sendet den Befehl; der Dialog zeigt «Speichert …» und bei einem Fehler die Meldung. */
  submit: (checklistId: string) => Promise<void>
}

export function OrderChecklistDialog({ title, intro, branchId, onClose, submit }: OrderChecklistDialogProps) {
  const fieldId = useId()
  const checklists = useOrderChecklists(branchId)
  const [choice, setChoice] = useState('')
  const [error, setError] = useState<ApiError | null>(null)
  const run = useMutation({ mutationFn: submit, onError: (failure) => setError(orderFailure(failure)) })
  const busy = run.isPending

  return (
    <Dialog title={title} dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (choice !== '' && !busy) {
            setError(null)
            run.mutate(choice)
          }
        }}
      >
        <ErrorBanner error={error} />
        {intro !== undefined && <p className="text-ink-muted">{intro}</p>}
        <ChecklistField id={fieldId} branchId={branchId} value={choice} disabled={busy} onChange={setChoice} checklists={checklists} autoFocus />
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || choice === ''}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// Auftrag kopieren
// ---------------------------------------------------------------------------------------------

export interface CopyOrderInput {
  checklistId: string
  asSubOrder: boolean
}

export interface CopyOrderDialogProps {
  /** Der Auftrag, der kopiert wird. */
  source: DossierOrderRow
  branchId: string | null
  onClose: () => void
  submit: (input: CopyOrderInput) => Promise<void>
}

/**
 * «Auftrag kopieren» (R-21): Die Kopie liegt im selben Dossier, im Bereich und in der Sparte des
 * Dossiers (Bereich und Sparte sind im Original unsichtbar, 2.3), wahlweise als Unterauftrag, und
 * erhält die Schritte der gewählten Checkliste.
 */
export function CopyOrderDialog({ source, branchId, onClose, submit }: CopyOrderDialogProps) {
  const fieldId = useId()
  const checklists = useOrderChecklists(branchId)
  const [choice, setChoice] = useState('')
  const [asSubOrder, setAsSubOrder] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const run = useMutation({ mutationFn: submit, onError: (failure) => setError(orderFailure(failure)) })
  const busy = run.isPending

  return (
    <Dialog title="Auftrag kopieren" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (choice !== '' && !busy) {
            setError(null)
            run.mutate({ checklistId: choice, asSubOrder })
          }
        }}
      >
        <ErrorBanner error={error} />
        <p className="text-ink-muted">Auftrag {orderLabel(source)}</p>
        <Checkbox
          checked={asSubOrder}
          disabled={busy}
          hint="Die Kopie steht im Baum unter diesem Auftrag."
          onChange={(checked) => setAsSubOrder(checked)}
        >
          Unterauftrag
        </Checkbox>
        <ChecklistField id={fieldId} branchId={branchId} value={choice} disabled={busy} onChange={setChoice} checklists={checklists} autoFocus />
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || choice === ''}>
            {busy ? 'Kopiert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}

// ---------------------------------------------------------------------------------------------
// Transfer
// ---------------------------------------------------------------------------------------------

export interface TransferOrdersInput {
  /** Die gewählten Aufträge; ihre Unteraufträge verschiebt der Server von selbst mit. */
  orderIds: string[]
  target: DossierOption
}

export interface TransferOrdersDialogProps {
  /** Das Dossier, aus dem die Aufträge kommen; es steht nicht zur Wahl. */
  dossierId: string
  /** Alle Aufträge des Dossiers in der Reihenfolge der Liste. */
  rows: readonly DossierOrderRow[]
  /** Der gewählte Auftrag: vorab angekreuzt. */
  selected: DossierOrderRow | null
  onClose: () => void
  submit: (input: TransferOrdersInput) => Promise<void>
}

/** Ein Dossier steht als Ziel zur Wahl: nicht dieses, nicht gelöscht, aktiv und nicht abgeschlossen (R-23, R-24). */
const isTransferTarget = (option: DossierOption, sourceId: string): boolean =>
  option.id !== sourceId && !option.isDeleted && option.isActive && option.state !== dossierStates.closed && option.state !== dossierStates.inactive

const dossierOptionLabel = (option: DossierOption): string =>
  [formatDossierNumber(option.number) || '(ohne Nummer)', option.name1].filter((part) => part !== '').join(' ')

/**
 * «Transfer» (R-23): Zieldossier wählen – gesucht über `dossiers/options`, nicht aus einer
 * Gesamtliste – und die Aufträge, die wechseln. Im Original wählt man dafür mehrere Zeilen der
 * Liste; hier stehen sie als Kästchen im Dialog, der gewählte Auftrag ist angekreuzt.
 * Unteraufträge eines angekreuzten Auftrags wechseln mit.
 */
export function TransferOrdersDialog({ dossierId, rows, selected, onClose, submit }: TransferOrdersDialogProps) {
  const searchId = useId()
  const [text, setText] = useState('')
  const [term, setTerm] = useState('')
  const [target, setTarget] = useState<DossierOption | null>(null)
  const [checked, setChecked] = useState<ReadonlySet<string>>(() => new Set(selected?.orderId ? [selected.orderId] : []))
  const [error, setError] = useState<ApiError | null>(null)

  const search = useMemo(() => ({ search: term, onlyOpen: true, pageSize: 20 }), [term])
  const options = useQuery({
    queryKey: [...dossiersQueryKey, 'options', 'transfer', search],
    queryFn: () => dossierApi.options(search),
    enabled: term !== '',
  })
  const hits = (options.data?.items ?? []).filter((option) => isTransferTarget(option, dossierId))

  const movable = rows.filter((row) => row.orderId !== null)
  // Was mit einem angekreuzten Auftrag ohnehin wechselt, ist angekreuzt und gesperrt.
  const implied = useMemo(() => {
    const result = new Set<string>()
    for (const id of checked) {
      for (const child of descendantsOf(rows, id)) {
        result.add(child)
      }
    }
    return result
  }, [checked, rows])
  const orderIds = [...checked].filter((id) => !implied.has(id))

  const run = useMutation({ mutationFn: submit, onError: (failure) => setError(orderFailure(failure)) })
  const busy = run.isPending
  const canSubmit = target !== null && orderIds.length > 0 && !busy

  const toggle = (orderId: string, value: boolean) =>
    setChecked((current) => {
      const next = new Set(current)
      if (value) {
        next.add(orderId)
      } else {
        next.delete(orderId)
      }
      return next
    })

  const start = () => setTerm(text.trim())

  return (
    <Dialog title="Transfer" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          if (canSubmit) {
            setError(null)
            run.mutate({ orderIds, target })
          }
        }}
      >
        <ErrorBanner error={error} />

        <Field label="Zieldossier" htmlFor={searchId} layout="stacked" required>
          {target !== null ? (
            <div className="flex min-w-0 items-center gap-2">
              <TextInput id={searchId} readOnly className="min-w-0 flex-1" value={`${dossierOptionLabel(target)}${target.customerName === '' ? '' : ` – ${target.customerName}`}`} />
              <Button variant="ghost" size="sm" icon="close" aria-label="Zieldossier entfernen" title="Anderes Zieldossier wählen" disabled={busy} onClick={() => setTarget(null)} />
            </div>
          ) : (
            <div className="min-w-0">
              <div className="flex gap-2">
                <SearchInput
                  id={searchId}
                  type="search"
                  autoFocus
                  aria-required="true"
                  placeholder="Dossier-Nr. oder Bezeichnung"
                  value={text}
                  disabled={busy}
                  onChange={(event) => setText(event.target.value)}
                  onKeyDown={(event) => {
                    if (event.key === 'Enter') {
                      event.preventDefault()
                      start()
                    }
                  }}
                />
                <Button disabled={busy || text.trim() === ''} onClick={start}>
                  Suchen
                </Button>
              </div>
              {term !== '' && (
                <ResultList>
                  {options.isFetching && <ResultMessage>Sucht …</ResultMessage>}
                  {options.error && <ResultMessage tone="error">{(options.error as Error).message}</ResultMessage>}
                  {!options.isFetching && !options.error && hits.length === 0 && <ResultMessage>Kein offenes Dossier gefunden.</ResultMessage>}
                  {hits.map((hit) => (
                    <ResultItem
                      key={hit.id}
                      detail={hit.customerName}
                      onClick={() => {
                        setTarget(hit)
                        setText('')
                        setTerm('')
                      }}
                    >
                      {dossierOptionLabel(hit)}
                    </ResultItem>
                  ))}
                </ResultList>
              )}
            </div>
          )}
        </Field>

        <Fieldset legend="Aufträge">
          <div className="mt-1 flex max-h-48 flex-col gap-1 overflow-auto">
            {movable.map((row) => {
              const id = row.orderId ?? ''
              const isImplied = implied.has(id)
              return (
                <Checkbox
                  key={orderRowKey(row)}
                  className={row.level >= 2 ? 'ml-12' : row.level === 1 ? 'ml-6' : undefined}
                  checked={isImplied || checked.has(id)}
                  disabled={busy || isImplied}
                  onChange={(value) => toggle(id, value)}
                >
                  {orderLabel(row)}
                  {isImplied && <span className="text-ink-subtle"> – wechselt mit</span>}
                </Checkbox>
              )
            })}
          </div>
          <p className="mt-1.5 text-xs text-ink-subtle">Unteraufträge wechseln mit ihrem Auftrag ins Zieldossier.</p>
        </Fieldset>

        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={!canSubmit}>
            {busy ? 'Überträgt …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
