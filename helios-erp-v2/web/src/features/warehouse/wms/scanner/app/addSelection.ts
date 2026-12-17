// Auswahl in «Hinzufügen» (Paket S6; Entwurf «Scanner-App» 5.6, WR-S40): reine Regeln für den Wechsel von
// Lagerkunde und Gruppe und für den Stand nach «Hinzufügen». Ohne React und ohne Netz, damit die Tests sie direkt laden.
//
// Der Server hält Lagerkunde und Artikel der Liste (`PUT drafts/{id}/item`; ohne Artikel nur den Lagerkunden). Die
// Gruppe kennt nur die Seite: Sie grenzt die Artikelliste ein.

export interface AddOption {
  id: string
  label: string
}

/** Was von der Liste des Servers für die Regeln zählt. */
export interface AddDraftState {
  /** Gewählter Artikel der Liste. */
  itemId: string | null
  clientId: string | null
  /** Anzahl Seriennummern in der Liste. */
  lineCount: number
}

/** Folge eines Wechsels von Lagerkunde oder Gruppe. */
export type AddChange =
  /** Dieselbe Wahl: nichts. */
  | 'none'
  /** Nur die Anzeige wechselt (Gruppe ohne gewählten Artikel). */
  | 'show'
  /** Den Lagerkunden ohne Artikel an den Server melden (`PUT drafts/{id}/item` ohne Artikel): Artikel fällt weg. */
  | 'select'
  /** Seriennummern bestehen: erst nach der Rückfrage «Ein Wechsel leert die Liste …», dann wie `select`. */
  | 'confirmSelect'

/**
 * WR-S40, Wechsel des Lagerkunden («Mandant»): Der Server erfährt ihn immer, auch ohne Artikel, damit ein Scan der
 * Artikelnummer danach den Artikel dieses Lagerkunden findet (`AddViewModel.cs:328-341`). Gewählter Artikel und
 * Seriennummern fallen weg wie heute (`AddViewModel.cs:383-398`); neu fragt die App vorher, wenn schon Seriennummern
 * gescannt sind.
 */
export function clientChangeOf(currentId: string | null, nextId: string, draft: AddDraftState | null): AddChange {
  if (currentId === nextId && draft?.clientId === nextId) {
    return 'none'
  }
  return draft && draft.lineCount > 0 ? 'confirmSelect' : 'select'
}

/**
 * WR-S40, Wechsel der Gruppe: Ohne gewählten Artikel wechselt nur die Anzeige. Mit Artikel fällt er weg (der
 * Lagerkunde bleibt, `AddViewModel.cs:383-398` `itemList = null`), mit Seriennummern erst nach der Rückfrage.
 */
export function groupChangeOf(currentId: string | null, nextId: string, draft: AddDraftState | null): AddChange {
  if (currentId === nextId) {
    return 'none'
  }
  if (!draft?.itemId) {
    return 'show'
  }
  return draft.lineCount > 0 ? 'confirmSelect' : 'select'
}

/** Stand der Seite nach «Hinzufügen». */
export interface AddKept {
  client: AddOption | null
  group: AddOption | null
}

/**
 * Nach «Hinzufügen» bleibt wie heute nur der Lagerkunde gewählt; Gruppe und Artikel werden leer
 * (`AddViewModel.cs:227-236`: neue Gruppenliste, `itemList = null`). Die App meldet den Lagerkunden der neuen Liste
 * (`PUT drafts/{id}/item` ohne Artikel), damit das nächste Artikel-Etikett erkannt wird.
 */
export function keptAfterAdd(client: AddOption | null): AddKept {
  return { client, group: null }
}
