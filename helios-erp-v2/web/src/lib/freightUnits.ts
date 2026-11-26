// Frachteinheiten des Verkehrsträgers (Geschäftskern-Vertrag 5, V-07; Offerte-Entwurf 4.8,
// Auftrag-Entwurf 4.10). Offerte und Auftrag rechnen beim Verlassen eines Felds die anderen Felder
// mit diesen Funktionen nach; der Server rechnet nicht nach. Reine Funktionen ohne Zustand.
//
// Original, in beiden Masken gleich (Pfade relativ zu `XS Analyzer/`):
// QM = decompiled/XS2.Controller/XS2/Controller/Forms/xsQuotationManager.cs, OM = …/xsOrderManager.cs
// - m³ eingegeben (`VolumeM3_Validated`): cu.ft. = m³ / 0.0283; Gewicht (cu.ft.) = cu.ft. × 6.5,
//   gerechnet aus dem ungerundeten cu.ft. (QM:1622-1623, OM:2676-2677).
// - cu.ft. eingegeben (`VolumeCUFT_Validated`): m³ = cu.ft. × 0.0283; Gewicht (cu.ft.) =
//   cu.ft. × 6.5 (QM:1692-1693, OM:2746-2747).
// - kg eingegeben (`WeightKG_Validated`): lbs = kg / 0.4536 (QM:1802).
// - lbs eingegeben (`WeightLBS_Validated`): kg = lbs × 0.4536 (QM:1841).
// Volumengewicht der Luftfracht (m³ × 167) und «Gewicht m³» schreibt das Original nur, wenn es die
// Spalten gibt (`QM:1632-1648`); in `tblQuotationCarrier` fehlen sie (Offerte-Entwurf 2.5). Entfallen.
//
// Rundung: cu.ft. und Gewichte auf ganze Zahlen, m³ auf eine Stelle. Abweichungen vom Original:
// - m³ rundet das Original auf ganze Zahlen (QM:1700; OM:2754 zeigt eine Stelle, rundet aber vorher
//   auf null Stellen). Hier eine Stelle (Vertrag N-8, W-28).
// - Das Original rundet mit `decimal.Round`, also bei genau ,5 zur geraden Ziffer (6.5 → 6). Hier
//   kaufmännisch, wie überall im Nachbau (Vertrag RK-1, Reg. B-007): 6.5 → 7. Sichtbar wird das beim
//   Gewicht aus ganzen cu.ft. 1, 5, 9, 13, …: Es ist um 1 grösser als im Original.

/** m³ je cu.ft. (QM:1622, :1692). */
const M3_PER_CUFT = 0.0283
/** Gewicht (cu.ft.) je cu.ft. (QM:1623, :1693). */
const WEIGHT_PER_CUFT = 6.5
/** kg je lbs (QM:1802, :1841). */
const KG_PER_LBS = 0.4536

/**
 * Rundet kaufmännisch auf `digits` Stellen (bei genau ,5 von der Null weg: 2.5 → 3, −2.5 → −3).
 * Das Zwischenergebnis wird vorher auf 15 gültige Ziffern gebracht, damit Darstellungsfehler der
 * Gleitkommazahl die Mitte nicht verschieben (500 × 0.0283 ergibt sonst 14.149999… statt 14.15).
 * Nicht endliche Eingaben ergeben `NaN`.
 */
function roundHalfAwayFromZero(value: number, digits: number): number {
  if (!Number.isFinite(value)) {
    return Number.NaN
  }
  const factor = 10 ** digits
  const scaled = Number((Math.abs(value) * factor).toPrecision(15))
  const rounded = Math.round(scaled) / factor
  return value < 0 && rounded !== 0 ? -rounded : rounded
}

/** cu.ft. aus m³, ganzzahlig (QM:1622). */
export function m3ToCuft(m3: number): number {
  return roundHalfAwayFromZero(m3 / M3_PER_CUFT, 0)
}

/** m³ aus cu.ft., auf eine Stelle (QM:1692; Original: ganzzahlig). */
export function cuftToM3(cuft: number): number {
  return roundHalfAwayFromZero(cuft * M3_PER_CUFT, 1)
}

/**
 * Gewicht (cu.ft.) aus cu.ft., ganzzahlig (QM:1693). Wurde m³ eingegeben, `m3ToWeightCuft` nehmen,
 * nicht `cuftToWeightCuft(m3ToCuft(m3))`: Das Original rechnet mit dem ungerundeten cu.ft.
 */
export function cuftToWeightCuft(cuft: number): number {
  return roundHalfAwayFromZero(cuft * WEIGHT_PER_CUFT, 0)
}

/** Gewicht (cu.ft.) aus m³, ganzzahlig, über das ungerundete cu.ft. (QM:1622-1623). */
export function m3ToWeightCuft(m3: number): number {
  return roundHalfAwayFromZero((m3 / M3_PER_CUFT) * WEIGHT_PER_CUFT, 0)
}

/** lbs aus kg, ganzzahlig (QM:1802). */
export function kgToLbs(kg: number): number {
  return roundHalfAwayFromZero(kg / KG_PER_LBS, 0)
}

/** kg aus lbs, ganzzahlig (QM:1841). */
export function lbsToKg(lbs: number): number {
  return roundHalfAwayFromZero(lbs * KG_PER_LBS, 0)
}
