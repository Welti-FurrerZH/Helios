import { api } from '../../../../lib/api'

// WMS-Zusätze der Maske «Lager» (Entwurf Teil 2 2.8, 4.8 WR-M70 bis WR-M74, 5.7). Gebaut ist nach dem
// Grundsatz C-097 nur, was XS:Lager nutzt: «Auftrag schliessen» im Dialog «aus Auftrag übernehmen»
// (`WCTX/Warehouse:735`, `usp_WARE_CloseOrderTask`) und die Lagerplatz-Etiketten (Auswahl 6 im
// Druckdialog des Lagers, `RPW/dlgWarehouseSelectPrintlist_2.cs:94-95`; Druck über
// `shared/wmsPrintApi.ts`). Server: `WmsOrdersController` (Paket WA), `WmsPrintController` (Paket OD).

/** Rechte (Zusatzrecht der Maske «Lager» `.wmsclosetask` aus «Ändern»; Etiketten mit «Anzeigen»). */
export const wmsStructurePermissions = {
  closeTask: 'warehouse.stock.wmsclosetask',
  binLabels: 'warehouse.stock.view',
} as const

/**
 * Rückfrage vor «Auftrag schliessen» (WR-M74): nennt die offenen Positionen (auch 0) und was der Server dazu tut
 * (`CloseWmsTaskHandler`: Kundenartikel-Zeilen auf «abgeschlossen», Sperre des Scanners frei).
 */
export function closeTaskQuestion(openPositions: number): string {
  return `${openPositions} offene Position${openPositions === 1 ? '' : 'en'} dieser Etappe abschliessen? Die Kundenartikel-Zeilen der Etappe werden abgeschlossen, eine Sperre am Scanner wird aufgehoben.`
}

export const wmsStructureApi = {
  /**
   * «Auftrag schliessen» (WR-M74): setzt die Positionen der Gruppenarten 1 und 3 mit Status unter 30 auf
   * 30, die Kundenartikel-Zeilen der Etappe auf «abgeschlossen» und löst eine Sperre des Scanners.
   * `dryRun` zählt nur die Positionen für die Rückfrage; Ergebnis ist die Anzahl.
   */
  closeTask: (taskId: string, dryRun: boolean) =>
    api<number>(`/warehouse/wms/tasks/${taskId}/close?dryRun=${dryRun ? 'true' : 'false'}`, { method: 'POST' }),
}
