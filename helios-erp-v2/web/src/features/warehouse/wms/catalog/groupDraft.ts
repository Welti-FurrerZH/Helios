import { parseWmsInteger } from '../shared/wmsFormat'
import { clientItemGroupType, emptyWmsTexts, type WmsItemGroup, type WmsNamedEntryInput } from './catalogApi'

// Arbeitsstand und Prüfung der Maske «Kundenartikel-Gruppe» (Entwurf 2.4, 4.3; WR-M21). Reine Funktionen ohne
// React, geprüft mit `catalog/tests/groupDraft.test.mjs`.

export interface GroupDraft {
  typeNumber: string
  number: string
  sortOrder: string
  isOrderable: boolean
  isAccessories: boolean
  name: string
}

export type GroupFieldErrors = Partial<Record<'TypeNumber' | 'Number' | 'SortOrder' | 'Name', string>>

/**
 * Eine neue Gruppe: Typ der Kundenartikel-Gruppen, **bestellbar** wie im Original (`usp_WEBAPI_ITEM_SaveItemGroup.sql:121`,
 * `IsOrderable = 1`) und in Teil 1 (`WmsItemCatalog`: fehlt das Kennzeichen, gilt bestellbar). Sonst fehlte eine hier
 * angelegte Gruppe im Bestellkatalog des Kundenportals, bis jemand das Häkchen setzt.
 */
export const emptyGroupDraft = (): GroupDraft => ({
  typeNumber: String(clientItemGroupType),
  number: '',
  sortOrder: '',
  isOrderable: true,
  isAccessories: false,
  name: '',
})

export const groupDraftOf = (group: WmsItemGroup): GroupDraft => ({
  typeNumber: group.typeNumber > 0 ? String(group.typeNumber) : '',
  number: group.number,
  sortOrder: group.sortOrder === 0 ? '' : String(group.sortOrder),
  isOrderable: group.isOrderable,
  isAccessories: group.isAccessories,
  name: group.name.de,
})

/**
 * Prüft die Gruppe (Typ Pflicht, Sortierung ganzzahlig, Beschreibung Pflicht; WR-M21) und baut die Eingabe. Nur die
 * deutsche Bezeichnung wird in der Maske gepflegt; die übrigen Sprachen von `current` bleiben.
 */
export function buildGroupInput(draft: GroupDraft, current: WmsItemGroup | null): { errors: GroupFieldErrors; input: WmsNamedEntryInput | null } {
  const errors: GroupFieldErrors = {}
  const typeNumber = parseWmsInteger(draft.typeNumber)
  if (typeNumber === null || typeNumber === undefined || typeNumber <= 0) {
    errors.TypeNumber = 'Bitte einen Typ wählen.'
  }
  const sortOrder = parseWmsInteger(draft.sortOrder)
  if (sortOrder === undefined) {
    errors.SortOrder = 'Die Sortierung ist eine ganze Zahl.'
  }
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Beschreibung eingeben.'
  }
  if (Object.keys(errors).length > 0 || typeNumber === null || typeNumber === undefined || sortOrder === undefined) {
    return { errors, input: null }
  }
  return {
    errors,
    input: {
      number: draft.number.trim(),
      sortOrder: sortOrder ?? 0,
      name: { ...(current?.name ?? emptyWmsTexts()), de: draft.name.trim() },
      typeNumber,
      isAccessories: draft.isAccessories,
      isOrderable: draft.isOrderable,
    },
  }
}
