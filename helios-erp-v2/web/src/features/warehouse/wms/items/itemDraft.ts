import { emptyWmsTexts } from '../catalog/catalogApi'
import { decimalInputText, formatWmsQuantity, parseWmsDecimal, parseWmsInteger } from '../shared/wmsFormat'
import { type WmsItem, type WmsItemInput, wmsItemLimits } from './wmsItemApi'

// Arbeitsstand des Reiters «Allgemein» der Maske «Kundenartikel» und seine Prüfung (Entwurf 4.2, 5.2; WR-M10
// bis WR-M13). Reine Funktionen ohne React, geprüft mit `items/tests/itemDraft.test.mjs`.

export interface ItemDraft {
  name: string
  number: string
  number1: string
  number2: string
  number3: string
  number4: string
  manufacturerId: string
  groupId: string
  categoryId: string
  hasSerialNumbers: boolean
  description: string
  isActive: boolean
  hasAssetNumber: boolean
  color: string
  material: string
  owner: string
  price: string
  isFifo: boolean
  isLot: boolean
  unitNumber: string
  volume: string
  minQuantity: string
  quantityOnPallet: string
  quantityInBox: string
  length: string
  width: string
  height: string
}

export function emptyItemDraft(): ItemDraft {
  return {
    name: '',
    number: '',
    number1: '',
    number2: '',
    number3: '',
    number4: '',
    manufacturerId: '',
    groupId: '',
    categoryId: '',
    hasSerialNumbers: false,
    description: '',
    isActive: true,
    hasAssetNumber: false,
    color: '',
    material: '',
    owner: '',
    price: '',
    isFifo: false,
    isLot: false,
    unitNumber: '',
    volume: '',
    minQuantity: '',
    quantityOnPallet: '',
    quantityInBox: '',
    length: '',
    width: '',
    height: '',
  }
}

export function itemDraftOf(item: WmsItem): ItemDraft {
  return {
    name: item.name.de,
    number: item.number,
    number1: item.number1,
    number2: item.number2,
    number3: item.number3,
    number4: item.number4,
    manufacturerId: item.manufacturerId ?? '',
    groupId: item.groupId ?? '',
    categoryId: item.categoryId ?? '',
    hasSerialNumbers: item.hasSerialNumbers,
    description: item.description.de,
    isActive: item.isActive,
    hasAssetNumber: item.hasAssetNumber,
    color: item.color,
    material: item.material,
    owner: item.owner,
    price: decimalInputText(item.price),
    isFifo: item.isFifo,
    isLot: item.isLot,
    unitNumber: item.unitNumber > 0 ? String(item.unitNumber) : '',
    volume: decimalInputText(item.volume),
    minQuantity: decimalInputText(item.minQuantity),
    quantityOnPallet: decimalInputText(item.quantityOnPallet),
    quantityInBox: decimalInputText(item.quantityInBox),
    length: decimalInputText(item.length),
    width: decimalInputText(item.width),
    height: decimalInputText(item.height),
  }
}

export type ItemFieldErrors = Partial<Record<string, string>>

/** Feld des Formulars, das nach einer gescheiterten Prüfung den Fokus erhält. */
export const itemInputIdOf: Record<string, string> = {
  Name: 'wms-item-name',
  Number: 'wms-item-number',
  GroupId: 'wms-item-group',
  Price: 'wms-item-price',
  Volume: 'wms-item-volume',
  MinQuantity: 'wms-item-min',
  QuantityOnPallet: 'wms-item-pallet',
  QuantityPerBox: 'wms-item-box',
  Length: 'wms-item-length',
  Width: 'wms-item-width',
  Height: 'wms-item-height',
}

/**
 * Prüft, was sich ohne Server entscheiden lässt, und baut die Eingabe. Pflicht: Bezeichnung, Artikelnr. und Gruppe
 * (Entwurf 5.2); Zahlen ab 0 mit zwei Stellen, Volumen bis 10'000 (WR-M13). `item` ist der geladene Artikel; seine
 * Werte gelten für die Felder, die die Maske nicht zeigt (Gewicht, Höchstbestand, Sprachen ausser Deutsch).
 * Den Höchstbestand pflegen Kundenportal und Übernahme; er geht unverändert zurück. Liegt die Mindestmenge darüber,
 * meldet die Maske das am Feld «Mindestmenge», statt den Höchstbestand zu ändern (Server: 0 = ohne Grenze, sonst
 * mindestens die Mindestmenge, Kern WR-12).
 */
export function buildItemInput(draft: ItemDraft, item: WmsItem | null): { errors: ItemFieldErrors; input: WmsItemInput | null } {
  const errors: ItemFieldErrors = {}
  if (draft.name.trim() === '') {
    errors.Name = 'Bitte eine Bezeichnung eingeben.'
  }
  if (draft.number.trim() === '') {
    errors.Number = 'Bitte eine Artikelnummer eingeben.'
  }
  if (draft.groupId === '') {
    errors.GroupId = 'Bitte eine Gruppe wählen.'
  }
  const decimal = (property: string, text: string, max: number): number => {
    const value = parseWmsDecimal(text, max)
    if (value === null) {
      errors[property] = `Bitte eine Zahl ab 0 mit höchstens zwei Nachkommastellen eingeben (höchstens ${formatWmsQuantity(max)}).`
      return 0
    }
    return value
  }
  const price = decimal('Price', draft.price, wmsItemLimits.maxMoney)
  const volume = decimal('Volume', draft.volume, wmsItemLimits.maxVolume)
  const minQuantity = decimal('MinQuantity', draft.minQuantity, wmsItemLimits.maxQuantity)
  const quantityOnPallet = decimal('QuantityOnPallet', draft.quantityOnPallet, wmsItemLimits.maxQuantity)
  const quantityPerBox = decimal('QuantityPerBox', draft.quantityInBox, wmsItemLimits.maxQuantity)
  const length = decimal('Length', draft.length, wmsItemLimits.maxMeasure)
  const width = decimal('Width', draft.width, wmsItemLimits.maxMeasure)
  const height = decimal('Height', draft.height, wmsItemLimits.maxMeasure)
  const maxQuantity = item?.maxQuantity ?? 0
  if (errors.MinQuantity === undefined && maxQuantity > 0 && minQuantity > maxQuantity) {
    errors.MinQuantity = `Die Mindestmenge darf nicht grösser sein als der Höchstbestand ${formatWmsQuantity(maxQuantity)} (gepflegt im Kundenportal).`
  }
  const unit = parseWmsInteger(draft.unitNumber)
  if (Object.keys(errors).length > 0) {
    return { errors, input: null }
  }
  return {
    errors,
    input: {
      number: draft.number.trim(),
      number1: draft.number1.trim(),
      name: { ...(item?.name ?? emptyWmsTexts()), de: draft.name.trim() },
      description: { ...(item?.description ?? emptyWmsTexts()), de: draft.description },
      groupId: draft.groupId,
      categoryId: draft.categoryId === '' ? null : draft.categoryId,
      manufacturerId: draft.manufacturerId === '' ? null : draft.manufacturerId,
      volume,
      width,
      length,
      height,
      weight: item?.weight ?? 0,
      color: draft.color.trim(),
      material: draft.material.trim(),
      owner: draft.owner.trim(),
      unitNumber: unit === null || unit === undefined || unit < 0 ? 0 : unit,
      isFifo: draft.isFifo,
      isLot: draft.isLot,
      hasSerialNumbers: draft.hasSerialNumbers,
      quantityPerBox,
      minQuantity,
      maxQuantity,
      number2: draft.number2.trim(),
      number3: draft.number3.trim(),
      number4: draft.number4.trim(),
      price,
      quantityOnPallet,
      hasAssetNumber: draft.hasAssetNumber,
      // Lagerbox ist im Original unsichtbar: bleibt, wie sie ist.
      isWarehouseBox: null,
      isActive: draft.isActive,
    },
  }
}
