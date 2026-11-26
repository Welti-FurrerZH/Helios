import { useQuery } from '@tanstack/react-query'
import { api } from '../../../../lib/api'
import { dossiersQueryKey } from '../dossierApi'

// Schritte der Dossier- und der Auftrags-Checkliste (docs/geschaeft/dossier-entwurf.md 8.3,
// Paket 2: `ListDossierSteps`, `AssignDossierChecklist`, `SetDossierStepDone`,
// `SetDossierStepNotNeeded`). Schreibende Aufrufe senden die Versionsmarke als `version`.

/** Was die Aktion eines Schritts tut (`ChecklistStepActionKind`, R-18). */
export const stepActions = {
  none: 0,
  openDossier: 1,
  openQuotation: 2,
  openOrder: 3,
  openInvoice: 4,
  createDocument: 5,
  printWorkingPaper: 6,
  createDocumentForTask: 7,
  unsupported: 8,
} as const
export type StepAction = (typeof stepActions)[keyof typeof stepActions]

const actionNames: Partial<Record<string, StepAction>> = {
  none: stepActions.none,
  opendossier: stepActions.openDossier,
  openquotation: stepActions.openQuotation,
  openorder: stepActions.openOrder,
  openinvoice: stepActions.openInvoice,
  createdocument: stepActions.createDocument,
  printworkingpaper: stepActions.printWorkingPaper,
  createdocumentfortask: stepActions.createDocumentForTask,
  unsupported: stepActions.unsupported,
}

const knownActions: readonly number[] = Object.values(stepActions)

/** Aktion aus der Antwort der API, als Zahl oder – falls der Server Namen sendet – als Name. */
export function actionOf(value: unknown): StepAction {
  if (typeof value === 'number') {
    return knownActions.includes(value) ? (value as StepAction) : stepActions.unsupported
  }
  if (typeof value === 'string') {
    return actionNames[value.toLowerCase()] ?? stepActions.unsupported
  }
  return stepActions.none
}

/** Ein Schritt, wie die Checkliste ihn zeigt (`DossierStepDto`), schon ausgewertet (Entscheidungstabelle 4.2). */
export interface DossierStepRow {
  id: string
  checklistStepId: string
  sortOrder: number
  /** Bezeichnung des Punktes der Checkliste (wirkt sofort in allen Dossiers, R-14). */
  name: string
  /** «Zwingend»: steht mit `*` vor der Bezeichnung und gehört zur Kette. */
  isRequired: boolean
  isUserInput: boolean
  isDone: boolean
  /** «n.b.» (nicht benötigt). */
  isNotNeeded: boolean
  /** «erledigt» darf gesetzt werden; sonst ist der Schritt gesperrt und grau. */
  canSetDone: boolean
  isActionEnabled: boolean
  /** «Anwendung» des Punktes (0, 1, 10, 15, 35, 1000, 1001, 1002). */
  contextType: number
  /** «Referenz» des Punktes (0, 10, 15). */
  referenceContextType: number
  action: StepAction
  /** Bezugsdatensatz (R-17): Offerte des Dossiers bzw. Auftrag der Checkliste. */
  referenceId: string | null
  /** Spalte «Nr.»: Nummer des Bezugsdatensatzes. */
  referenceNumber: string | null
  textDocumentId: string | null
  /** Wer zuletzt abgehakt hat; gezeigt, sobald erledigt oder nicht benötigt. */
  markedBy: string | null
  /** Zeitpunkt (ISO 8601). */
  markedAt: string | null
  /** Der Punkt ist aus der Checkliste entfernt; der Schritt bleibt bestehen (R-14). */
  isChecklistStepDeleted: boolean
  /** Versionsmarke des Schritts: gilt für den angeklickten Schritt. */
  version: number
}

/** Checkliste einer Ebene (`DossierChecklistDto`): des Dossiers oder eines Auftrags. */
export interface DossierChecklist {
  dossierId: string
  /** `null` = Checkliste des Dossiers. */
  dossierOrderId: string | null
  checklistId: string | null
  checklistName: string
  isChecklistDeleted: boolean
  /** Der Server erlaubt keine Änderung (z. B. inaktives Dossier). */
  isReadOnly: boolean
  steps: DossierStepRow[]
}

/** Schlüssel der Schritte einer Ebene; beginnt mit dem Schlüssel der Dossiers. */
export const dossierStepsQueryKey = (dossierId: string, dossierOrderId: string | null) =>
  [...dossiersQueryKey, 'steps', dossierId, dossierOrderId ?? 'dossier'] as const

/** Alle Schritte eines Dossiers (beider Ebenen), zum Verwerfen. */
export const dossierAllStepsQueryKey = (dossierId: string) => [...dossiersQueryKey, 'steps', dossierId] as const

const base = '/project/dossiers'

export const dossierStepApi = {
  /** Die ausgewerteten Schritte einer Ebene, in ihrer Reihenfolge. */
  list: async (dossierId: string, dossierOrderId: string | null): Promise<DossierChecklist> => {
    const suffix = dossierOrderId === null ? '' : `?dossierOrderId=${encodeURIComponent(dossierOrderId)}`
    const result = await api<DossierChecklist>(`${base}/${dossierId}/steps${suffix}`)
    return { ...result, steps: result.steps.map((step) => ({ ...step, action: actionOf(step.action) })) }
  },

  /**
   * Dossier-Checkliste zuweisen oder wechseln (`null` = keine): Die bisherigen Schritte des Dossiers
   * werden gelöscht, je Punkt entsteht ein neuer (R-12, R-13). `version` ist die des Dossiers.
   */
  assignChecklist: (dossierId: string, version: number, checklistId: string | null) =>
    api<void>(`${base}/${dossierId}/checklist`, { method: 'PUT', body: { version, checklistId } }),

  /** «erledigt» setzen oder zurücknehmen; zurückgenommen werden auch die folgenden zwingenden Schritte. */
  setDone: (dossierId: string, stepId: string, version: number, value: boolean) =>
    api<void>(`${base}/${dossierId}/steps/${stepId}/done`, { method: 'PUT', body: { version, value } }),

  /** «nicht benötigt» setzen oder zurücknehmen. */
  setNotNeeded: (dossierId: string, stepId: string, version: number, value: boolean) =>
    api<void>(`${base}/${dossierId}/steps/${stepId}/not-needed`, { method: 'PUT', body: { version, value } }),
}

/** Die Schritte einer Ebene; Checkliste und Kopf der Maske teilen sich dieselbe Abfrage. */
export function useDossierSteps(dossierId: string | null, dossierOrderId: string | null) {
  return useQuery({
    queryKey: dossierStepsQueryKey(dossierId ?? '', dossierOrderId),
    queryFn: () => dossierStepApi.list(dossierId ?? '', dossierOrderId),
    enabled: dossierId !== null && dossierId !== '',
  })
}
