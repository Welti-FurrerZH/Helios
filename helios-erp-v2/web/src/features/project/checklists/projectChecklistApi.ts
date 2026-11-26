import { api } from '../../../lib/api'

/** Punkt einer Projektcheckliste. */
export interface ProjectChecklistStep {
  id: string
  sortOrder: number
  name: string
  /** Auftragsstatus als Nummer eines Werts des Typs 1092; 0 = keiner. */
  orderStatus: number
  /** Anwendung als Nummer; 0 = keine (10 = Offerte, 15 = Auftrag). */
  contextType: number
  /** Referenz als Nummer; 0 = keine (10 = Offerte, 15 = Auftrag). */
  referenceContextType: number
  /**
   * Dokument der Maske «Dokumente» (`textDocumentsApi.options`); `null` = keines. Kann auf ein
   * inzwischen gelöschtes Dokument zeigen: Es fehlt dann in der Auswahlliste.
   */
  textDocumentId: string | null
  /** Dokument als Nummer des Altsystems, nur für migrierte Punkte; bleibt neben `textDocumentId` erhalten. */
  textDocumentLegacyId: number | null
  isUserInput: boolean
  isRequired: boolean
  /** In keiner Maske des Originals sichtbar; wird unverändert zurückgesendet. */
  isMultipleUse: boolean
  legacyId: number | null
}

/** Projektcheckliste mit ihren Punkten. */
export interface ProjectChecklist {
  id: string
  name: string
  /** Bereich; `null` = kein Bereich. */
  departmentId: string | null
  /** Sparte des Bereichs; `null` = keine Sparte. */
  branchId: string | null
  /** Checkliste des Dossiers selbst; sonst eine für Offerte oder Auftrag. */
  isProject: boolean
  /** Aufträge mit dieser Checkliste nehmen an der Serienrechnung teil. */
  isSerialInvoice: boolean
  /** Serienrechnung mit Vorauszahlung. */
  isPreliminaryPayment: boolean
  steps: ProjectChecklistStep[]
  legacyId: number | null
  /** Versionsmarke: muss beim Ändern und Löschen mitgegeben werden. Sie wechselt auch bei Änderungen an Punkten. */
  version: number
}

export interface ProjectChecklistStepInput {
  /** Bestehender Punkt; `null` für einen neuen. Ein nicht genannter Punkt wird gelöscht. */
  id: string | null
  sortOrder: number
  name: string
  orderStatus: number
  contextType: number
  referenceContextType: number
  textDocumentId: string | null
  /** Unverändert zurücksenden; `null`, sobald der Benutzer das Dokument des Punktes ändert. */
  textDocumentLegacyId: number | null
  isUserInput: boolean
  isRequired: boolean
  isMultipleUse: boolean
}

export interface ProjectChecklistInput {
  name: string
  departmentId: string | null
  branchId: string | null
  isProject: boolean
  isSerialInvoice: boolean
  isPreliminaryPayment: boolean
  steps: ProjectChecklistStepInput[]
}

/** Punkt einer Checkliste für das Dossier. */
export interface ProjectChecklistTemplateStep extends ProjectChecklistStep {
  /** Aus der Checkliste entfernt: kein neuer Schritt mehr, bestehende Schritte bleiben damit beschriftet. */
  isDeleted: boolean
}

/** Checkliste für andere Masken (Dossier, Offerte, Auftrag): Kopf und Punkte. */
export interface ProjectChecklistTemplate {
  id: string
  name: string
  departmentId: string | null
  branchId: string | null
  isProject: boolean
  isSerialInvoice: boolean
  isPreliminaryPayment: boolean
  steps: ProjectChecklistTemplateStep[]
  legacyId: number | null
  isDeleted: boolean
}

export interface ProjectChecklistOptionParams {
  /** Nur Checklisten dieses Bereichs und solche ohne Bereich. */
  departmentId?: string
  /** Nur Checklisten dieser Sparte und solche ohne Sparte. */
  branchId?: string
  /** `true` = nur Checklisten des Dossiers selbst, `false` = nur die übrigen; ohne Angabe alle. */
  isProject?: boolean
  /** Auch gelöschte Checklisten und gelöschte Punkte liefern. */
  includeDeleted?: boolean
}

/** Längen wie in der API (`ProjectChecklist`, `ProjectChecklistStep`). */
export const projectChecklistLimits = { name: 255, stepName: 500 } as const

/** Schlüssel des Typs «Auftragsstatus» in der Maske «Typen» (Original: Typ-Gruppe 1092). */
export const orderStatusTypeKey = 1092

/** Bekannte Nummern für Anwendung und Referenz eines Punktes (Original: `xst_ContextTypeMapping`). */
export const checklistContextTypes = { quotation: 10, order: 15 } as const

/** Schlüssel der Liste im Abfrage-Cache. */
export const projectChecklistsQueryKey = ['project', 'checklists'] as const

const base = '/project/checklists'

export const projectChecklistApi = {
  /** Alle Checklisten; verlangt das Leserecht der Maske «Projektcheckliste». */
  list: () => api<ProjectChecklist[]>(base),

  /** Checklisten mit Punkten für andere Masken; verlangt nur eine Anmeldung. */
  options: (params: ProjectChecklistOptionParams = {}) => {
    const query = new URLSearchParams()
    if (params.departmentId !== undefined) {
      query.set('departmentId', params.departmentId)
    }
    if (params.branchId !== undefined) {
      query.set('branchId', params.branchId)
    }
    if (params.isProject !== undefined) {
      query.set('isProject', String(params.isProject))
    }
    if (params.includeDeleted === true) {
      query.set('includeDeleted', 'true')
    }
    const suffix = query.toString()
    return api<ProjectChecklistTemplate[]>(suffix === '' ? `${base}/options` : `${base}/options?${suffix}`)
  },

  /**
   * Eine Checkliste als Vorlage für das Dossier: alle Punkte, auch gelöschte (gekennzeichnet);
   * liefert auch eine gelöschte Checkliste. Verlangt nur eine Anmeldung.
   */
  template: (id: string) => api<ProjectChecklistTemplate>(`${base}/options/${id}`),

  create: (input: ProjectChecklistInput) => api<ProjectChecklist>(base, { method: 'POST', body: input }),

  update: (id: string, version: number, input: ProjectChecklistInput) =>
    api<ProjectChecklist>(`${base}/${id}`, { method: 'PUT', body: { version, ...input } }),

  remove: (id: string, version: number) => api<void>(`${base}/${id}?version=${version}`, { method: 'DELETE' }),
}
