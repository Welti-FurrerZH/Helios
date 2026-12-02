// Gemeinsame Typen der Maske «Lager» (Entwurf «Lager» 8.5): die Seite (Paket LS) gibt den gewählten
// und den gezogenen Knoten an den Reiter «Artikel-Lagerung» (Paket LB) weiter.

/** Art eines Lagerorts: 1 Lagerhaus, 2 Stockwerk, 3 Gestell, 4 Fach, 5 Container, 6 Liftvan. */
export type LocationKind = 1 | 2 | 3 | 4 | 5 | 6

/**
 * Ein Knoten des Baums oder eine Zeile der Inhaltsliste: ein Ort, ein Bestand oder eine Belegung.
 * `path` ist der Pfad des Orts nach R-L10 (bei Bestand und Belegung der Pfad ihres Orts).
 */
export interface WarehouseNodeRef {
  kind: LocationKind | 'stock' | 'occupancy'
  locationId: string
  itemId?: string
  quantity?: number
  path: string
}

/**
 * Ein auf den Reiter «Artikel-Lagerung» gezogener Knoten. Zusätzlich zu `WarehouseNodeRef` der Wert
 * des Attributs `data-warehouse-drop` am Element unter dem Zeiger (z. B. «item», «target», «list»),
 * damit der Reiter weiss, worauf der Knoten fiel; `null`, wenn dort keines steht. Jeder Wurf ist ein
 * neues Objekt, auch für denselben Knoten.
 */
export interface WarehouseDrop extends WarehouseNodeRef {
  dropTarget: string | null
}

/** Attribut, mit dem der Reiter «Artikel-Lagerung» seine Ablageflächen kennzeichnet. */
export const warehouseDropAttribute = 'data-warehouse-drop'

/** Die Arten in der Reihenfolge des Menüs «Neu» im Original. */
export const locationKinds: readonly LocationKind[] = [1, 2, 3, 4, 5, 6]

/** Name der Art im Menü «Neu» und in den Dialogen (wie das Original). */
export const locationKindNames: Record<LocationKind, string> = {
  1: 'Lagerhaus',
  2: 'Stockwerk',
  3: 'Gestell',
  4: 'Fach',
  5: 'Container',
  6: 'Palettenplatz/Liftvan',
}

/** R-L01: welche Art unter welcher stehen darf (wie `LocationRules.CanContain` auf dem Server). */
export function canContain(parent: LocationKind, child: LocationKind): boolean {
  switch (parent) {
    case 1:
      return child === 2
    case 2:
      return child === 3
    case 3:
      return child === 4
    case 4:
      return child === 5 || child === 6
    case 5:
      return child === 6
    default:
      return false
  }
}

/** Container und Liftvan: lassen sich ein- und auschecken. */
export const isMovableKind = (kind: LocationKind): boolean => kind === 5 || kind === 6

/** Fach, Container, Liftvan: tragen Bestand und Freigaben. */
export const isStockKind = (kind: LocationKind): boolean => kind >= 4
