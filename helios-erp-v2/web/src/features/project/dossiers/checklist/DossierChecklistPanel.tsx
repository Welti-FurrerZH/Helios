import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'
import {
  Badge,
  Banner,
  BannerAction,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  Field,
  ListMessage,
  SectionTitle,
  Select,
  Table,
  TableHead,
  Td,
  Th,
  Tr,
} from '../../../../components/ui'
import type { IconName } from '../../../../components/ui'
import { ApiError } from '../../../../lib/api'
import { type ProjectChecklistTemplate, projectChecklistApi, projectChecklistsQueryKey } from '../../checklists/projectChecklistApi'
import { dossierDetailQueryKey, dossierListQueryKey } from '../dossierApi'
import { type DossierStepRow, dossierAllStepsQueryKey, dossierStepApi, dossierStepsQueryKey, type StepAction, stepActions, useDossierSteps } from './dossierStepApi'

// Bauteil «Checkliste» der Maske «Dossier» (Entwurf 8.4, Paket 6): die Schritte einer Ebene
// – des Dossiers oder des gewählten Auftrags – anzeigen, abhaken und als «nicht benötigt»
// kennzeichnen. Jeder Klick sendet genau einen Befehl mit der Versionsmarke des Schritts und
// lädt die Ebene danach neu. Dazu der Dialog «Dossier-Checkliste» (zuweisen, wechseln).

export interface DossierChecklistPanelProps {
  dossierId: string
  /** `null` = Checkliste des Dossiers. */
  dossierOrderId: string | null
  /** «Dossier-Checkliste» bzw. «Auftrags-Checkliste». */
  title: string
  /**
   * Sparte des Dossiers für die Auswahl der Checkliste (nur Dossier). Gewählt wird im Kopf über das
   * Feld «Checkliste» mit `DossierChecklistDialog`, wie im Original.
   */
  branchId: string | null
  /** Ohne Schreibrecht oder bei inaktivem Dossier: Schritte nur lesen. Aktionen bleiben möglich. */
  readOnly: boolean
  /** Die Maske öffnet die Maske des Bezugsdatensatzes (Offerte, Auftrag …). Ohne Angabe sind die Aktionen gesperrt. */
  onRunAction?: (step: DossierStepRow) => void
  /** Ein Schritt wurde gespeichert. */
  onChanged?: () => void
}

interface MarkJob {
  kind: 'done' | 'notNeeded'
  stepId: string
  version: number
  value: boolean
}

const toApiError = (failure: unknown): ApiError => (failure instanceof ApiError ? failure : new ApiError(0, 'unknown', String(failure), []))

/** Zeitpunkt als «TT.MM.JJJJ HH:MM» in Ortszeit, wie im Original. */
function formatMarkedAt(iso: string | null): string {
  if (iso === null || iso === '') {
    return ''
  }
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return ''
  }
  const two = (value: number) => String(value).padStart(2, '0')
  return `${two(date.getDate())}.${two(date.getMonth() + 1)}.${date.getFullYear()} ${two(date.getHours())}:${two(date.getMinutes())}`
}

export function DossierChecklistPanel({ dossierId, dossierOrderId, title, readOnly, onRunAction, onChanged }: DossierChecklistPanelProps) {
  const queryClient = useQueryClient()
  const headingId = useId()
  const { data, isLoading, isFetching, error: loadError, refetch } = useDossierSteps(dossierId, dossierOrderId)
  const [error, setError] = useState<ApiError | null>(null)

  const mark = useMutation({
    mutationFn: (job: MarkJob) =>
      job.kind === 'done'
        ? dossierStepApi.setDone(dossierId, job.stepId, job.version, job.value)
        : dossierStepApi.setNotNeeded(dossierId, job.stepId, job.version, job.value),
    // Erst wenn die Ebene neu geladen ist, gilt der Klick als erledigt: Der nächste Klick braucht die
    // neuen Versionsmarken (das Zurücknehmen ändert auch die folgenden zwingenden Schritte).
    onSuccess: async () => {
      setError(null)
      onChanged?.()
      await queryClient.invalidateQueries({ queryKey: dossierStepsQueryKey(dossierId, dossierOrderId) })
    },
    onError: (failure) => setError(toApiError(failure)),
  })

  const isOrderLevel = dossierOrderId !== null
  const steps = data?.steps ?? []
  const locked = readOnly || (data?.isReadOnly ?? false)
  const busy = mark.isPending || isFetching

  const reload = () => {
    setError(null)
    void refetch()
  }

  const send = (job: MarkJob) => {
    if (busy || locked) {
      return
    }
    mark.mutate(job)
  }

  const checklistLabel =
    data === undefined || data.checklistId === null ? undefined
    : data.isChecklistDeleted ? `${data.checklistName} (gelöscht)`
    : data.checklistName

  return (
    // `@container`: Die Checkliste steht in einer der beiden Spalten der Maske (bei 1280 px rund 700 bzw.
    // 580 px breit). In einer schmalen Spalte sind die Nebenspalten knapp, damit «Schritt» den Platz
    // bekommt; ab 56rem Breite (`@4xl`) stehen sie in voller Breite.
    <section aria-labelledby={headingId} className="@container flex min-w-0 flex-col">
      <SectionTitle id={headingId} addon={checklistLabel} className="mb-1 px-4 pt-3">
        {title}
      </SectionTitle>

      {error && (
        <Banner tone="error" role="alert" card className="mx-4 my-2">
          <p className="font-medium">{error.message}</p>
          {error.details.length > 1 && (
            <ul className="mt-1 list-inside list-disc text-xs">
              {error.details.map((detail) => (
                <li key={`${detail.code}-${detail.property ?? ''}-${detail.message}`}>{detail.message}</li>
              ))}
            </ul>
          )}
          {error.isConflict && <BannerAction onClick={reload}>Aktuellen Stand laden</BannerAction>}
        </Banner>
      )}

      {loadError && (
        <Banner tone="error" role="alert" card className="mx-4 my-2" action={<BannerAction onClick={reload}>Erneut laden</BannerAction>}>
          <p className="font-medium">Die Checkliste konnte nicht geladen werden: {(loadError as Error).message}</p>
        </Banner>
      )}

      {data?.isChecklistDeleted && (
        <p className="px-4 pb-1 text-xs text-ink-subtle">Die Checkliste ist inzwischen gelöscht; ihre Schritte bleiben bestehen.</p>
      )}

      {steps.length > 0 && (
        <Table dense singleLine aria-labelledby={headingId}>
          <TableHead sticky={false}>
            <tr>
              <Th className="w-10">
                <span className="sr-only">Erledigt</span>
              </Th>
              <Th className="w-10" title="nicht benötigt">
                n.b.
              </Th>
              <Th>Schritt</Th>
              <Th className="w-24 @4xl:w-44">Aktion</Th>
              {!isOrderLevel && <Th className="w-24 @4xl:w-28">Nr.</Th>}
              <Th className="w-24 @4xl:w-40">Benutzer</Th>
              <Th className="w-34 @4xl:w-36">Datum</Th>
            </tr>
          </TableHead>
          <tbody>
            {steps.map((step) => {
              const marked = step.isDone || step.isNotNeeded
              // Gesperrt: zwingender Schritt, dessen Vorgänger in der Kette nicht erledigt ist. Zurücknehmen bleibt möglich.
              const doneBlocked = !step.isDone && !step.canSetDone
              return (
                <Tr key={step.id} plain muted={!step.isActionEnabled}>
                  <Td>
                    <Checkbox
                      fieldHeight
                      aria-label={`Erledigt: ${step.name}`}
                      title={doneBlocked ? 'Zuerst den vorangehenden zwingenden Schritt erledigen' : undefined}
                      checked={step.isDone}
                      disabled={locked || busy || doneBlocked}
                      onChange={(checked) => send({ kind: 'done', stepId: step.id, version: step.version, value: checked })}
                    />
                  </Td>
                  <Td>
                    <Checkbox
                      fieldHeight
                      aria-label={`Nicht benötigt: ${step.name}`}
                      checked={step.isNotNeeded}
                      disabled={locked || busy}
                      onChange={(checked) => send({ kind: 'notNeeded', stepId: step.id, version: step.version, value: checked })}
                    />
                  </Td>
                  <Td>
                    {step.isRequired && (
                      <>
                        <span aria-hidden="true">*</span>
                        <span className="sr-only">zwingend: </span>
                      </>
                    )}
                    {step.name || <span className="text-ink-subtle">(ohne Bezeichnung)</span>}
                    {step.isChecklistStepDeleted && (
                      <Badge className="ml-2" title="Der Punkt ist aus der Checkliste entfernt; der Schritt bleibt bestehen.">
                        entfernt
                      </Badge>
                    )}
                  </Td>
                  <Td>
                    <StepActionCell step={step} onRun={onRunAction} />
                  </Td>
                  {!isOrderLevel && <Td className="tabular-nums">{step.referenceNumber ?? ''}</Td>}
                  <Td className="text-xs @4xl:text-sm">{marked ? (step.markedBy ?? '') : ''}</Td>
                  <Td className="text-xs tabular-nums @4xl:text-sm">{marked ? formatMarkedAt(step.markedAt) : ''}</Td>
                </Tr>
              )
            })}
          </tbody>
        </Table>
      )}

      {isLoading && (
        <ListMessage loading dense>
          Lädt …
        </ListMessage>
      )}
      {!isLoading && !loadError && data !== undefined && data.checklistId === null && (
        <ListMessage dense>{isOrderLevel ? 'Dieser Auftrag hat keine Checkliste.' : 'Dem Dossier ist keine Checkliste zugewiesen.'}</ListMessage>
      )}
      {!isLoading && !loadError && data !== undefined && data.checklistId !== null && steps.length === 0 && (
        <ListMessage dense>Die Checkliste hat keine Schritte.</ListMessage>
      )}
    </section>
  )
}

/** Beschriftung der Aktionen; die Druckaktionen folgen (Reg. C-045, Vertrag 2.8). */
const actionLook: Record<StepAction, { label: string; title: string; icon?: IconName; pending?: boolean }> = {
  [stepActions.none]: { label: '', title: '' },
  [stepActions.openDossier]: { label: 'Dossier', title: 'Dossier öffnen' },
  [stepActions.openQuotation]: { label: 'Offerte', title: 'Offerte öffnen' },
  [stepActions.openOrder]: { label: 'Auftrag', title: 'Auftrag öffnen' },
  [stepActions.openInvoice]: { label: 'Rechnung', title: 'Rechnung öffnen' },
  [stepActions.createDocument]: { label: 'Dokument', title: 'Dokument aus Vorlage zum Auftrag erzeugen – folgt', icon: 'document', pending: true },
  [stepActions.printWorkingPaper]: { label: 'Arbeitspapier', title: 'Arbeitspapier zum Auftrag drucken – folgt', icon: 'print', pending: true },
  [stepActions.createDocumentForTask]: { label: 'Dokument', title: 'Dokument aus Vorlage für eine Etappe erzeugen – folgt', icon: 'document', pending: true },
  [stepActions.unsupported]: { label: '', title: '' },
}

function StepActionCell({ step, onRun }: { step: DossierStepRow; onRun: ((step: DossierStepRow) => void) | undefined }) {
  if (step.action === stepActions.none) {
    return null
  }
  if (step.action === stepActions.unsupported) {
    return <span className="text-xs text-ink-subtle">nicht unterstützt</span>
  }
  const look = actionLook[step.action]
  if (look.pending) {
    // In einer schmalen Spalte nur das Sinnbild (der Hinweis nennt die Aktion und «folgt»), ab 56rem wie bisher.
    return (
      <>
        <span className="@4xl:hidden">
          <Button size="sm" icon={look.icon} disabled title={look.title} aria-label={look.title} />
        </span>
        <span className="hidden items-center gap-1.5 @4xl:inline-flex">
          <Button size="sm" icon={look.icon} disabled title={look.title}>
            {look.label}
          </Button>
          <Badge>folgt</Badge>
        </span>
      </>
    )
  }
  const missingReference = step.referenceId === null
  return (
    <Button
      size="sm"
      disabled={!step.isActionEnabled || missingReference || onRun === undefined}
      title={missingReference ? `${look.title}: kein Bezugsdatensatz` : look.title}
      onClick={() => onRun?.(step)}
    >
      {look.label}
    </Button>
  )
}

// ---------------------------------------------------------------------------------------------
// Dialog «Dossier-Checkliste»
// ---------------------------------------------------------------------------------------------

export interface DossierChecklistDialogProps {
  dossierId: string
  /** Versionsmarke des Dossiers, auf der die Wahl beruht. */
  version: number
  /** Sparte des Dossiers: zur Wahl stehen die Checklisten mit «Projekt» dieser Sparte (R-11). */
  branchId: string | null
  /** Bisherige Checkliste; `null` = keine. */
  checklistId: string | null
  onClose: () => void
  /** Die Checkliste wurde zugewiesen; Dossier und Schritte sind neu zu laden. */
  onAssigned: () => void
}

const noTemplates: ProjectChecklistTemplate[] = []

/**
 * Wählt die Checkliste des Dossiers (Original `dlgSelectChecklist`). Ein Wechsel löscht die
 * bisherigen Schritte und legt je Punkt einen neuen an (R-13); sind Schritte schon gekennzeichnet,
 * fragt der Dialog nach (A-Dos-05). Dieselbe Checkliste erneut wählen ändert nichts.
 */
export function DossierChecklistDialog({ dossierId, version, branchId, checklistId, onClose, onAssigned }: DossierChecklistDialogProps) {
  const queryClient = useQueryClient()
  const [choice, setChoice] = useState<string>(checklistId ?? '')
  const [error, setError] = useState<ApiError | null>(null)
  const steps = useDossierSteps(dossierId, null)
  const optionParams = { branchId: branchId ?? undefined, isProject: true } as const
  const templates = useQuery({
    queryKey: [...projectChecklistsQueryKey, 'options', 'dossier', branchId ?? ''],
    queryFn: () => projectChecklistApi.options(optionParams),
  })
  // Die API liefert auch Checklisten ohne Sparte; zugewiesen werden darf nur eine der Sparte des Dossiers.
  const choices = (templates.data ?? noTemplates).filter((template) => template.isProject && !template.isDeleted && template.branchId === branchId)
  const currentListed = checklistId === null || choices.some((template) => template.id === checklistId)
  const currentName = steps.data?.checklistName ?? ''

  const assign = useMutation({
    mutationFn: (next: string | null) => dossierStepApi.assignChecklist(dossierId, version, next),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: dossierDetailQueryKey(dossierId) }),
        queryClient.invalidateQueries({ queryKey: dossierAllStepsQueryKey(dossierId) }),
        queryClient.invalidateQueries({ queryKey: dossierListQueryKey }),
      ])
      onAssigned()
    },
    onError: (failure) => setError(toApiError(failure)),
  })
  const busy = assign.isPending

  const onOk = () => {
    const next = choice === '' ? null : choice
    if (next === checklistId) {
      onClose()
      return
    }
    const markedCount = (steps.data?.steps ?? []).filter((step) => step.isDone || step.isNotNeeded).length
    if (markedCount > 0) {
      const question =
        next === null
          ? `${markedCount} Schritte der bisherigen Checkliste sind bereits gekennzeichnet. Ohne Checkliste werden alle Schritte gelöscht. Trotzdem fortfahren?`
          : `${markedCount} Schritte der bisherigen Checkliste sind bereits gekennzeichnet. Beim Wechsel werden alle bisherigen Schritte gelöscht. Checkliste trotzdem wechseln?`
      if (!window.confirm(question)) {
        return
      }
    }
    setError(null)
    assign.mutate(next)
  }

  return (
    <Dialog title="Dossier-Checkliste" dismissible={!busy} onClose={onClose} size="md">
      <form
        noValidate
        className="flex flex-col gap-3.5"
        onSubmit={(event) => {
          event.preventDefault()
          onOk()
        }}
      >
        {error && (
          <Banner tone="error" role="alert" card>
            <p className="font-medium">{error.message}</p>
          </Banner>
        )}
        {templates.error && (
          <Banner tone="error" role="alert" card action={<BannerAction onClick={() => void templates.refetch()}>Erneut laden</BannerAction>}>
            <p className="font-medium">Die Checklisten konnten nicht geladen werden.</p>
          </Banner>
        )}
        <Field label="Checkliste" htmlFor="dossier-checklist-choice" layout="stacked" hint={branchId === null ? 'Das Dossier hat keine Sparte.' : undefined}>
          <Select id="dossier-checklist-choice" autoFocus value={choice} disabled={busy || templates.isLoading} onChange={(event) => setChoice(event.target.value)}>
            <option value="">(keine Checkliste)</option>
            {!currentListed && checklistId !== null && <option value={checklistId}>{currentName === '' ? '(bisherige Checkliste)' : `${currentName} (nicht mehr wählbar)`}</option>}
            {choices.map((template) => (
              <option key={template.id} value={template.id}>
                {template.name}
              </option>
            ))}
          </Select>
        </Field>
        <DialogActions>
          <Button onClick={onClose} disabled={busy}>
            Abbrechen
          </Button>
          <Button type="submit" variant="primary" disabled={busy || templates.isLoading}>
            {busy ? 'Speichert …' : 'Ok'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  )
}
