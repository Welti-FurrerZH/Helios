// Tests der reinen Logik der Maske «Lager-Auswertungen» (Paket OW): Schreibweise der Zellen, Lesen der Filterzeile,
// Vorgaben. Sie laufen mit dem Testläufer von Node, ohne zusätzliches Paket; Node liest die TypeScript-Dateien direkt
// (Typen werden entfernt). Aufruf im Ordner `web/`:
//
//   node --import ./src/features/warehouse/wms/reports/tests/register.mjs --test "src/features/warehouse/wms/reports/tests/*.test.mjs"
//
// Diese Datei ergänzt beim Laden die Endung `.ts`, die der Quelltext (wie für Vite üblich) weglässt. Geprüft werden
// nur `.ts`-Module; Masken (`.tsx`) kann Node nicht laden (Muster: `customer-storage/tests/register.mjs`).
import { existsSync } from 'node:fs'
import { registerHooks } from 'node:module'
import { fileURLToPath } from 'node:url'

registerHooks({
  resolve(specifier, context, nextResolve) {
    const relative = specifier.startsWith('./') || specifier.startsWith('../')
    if (relative && context.parentURL !== undefined && !/\.[cm]?[jt]sx?$/.test(specifier)) {
      const url = new URL(`${specifier}.ts`, context.parentURL)
      if (existsSync(fileURLToPath(url))) {
        return nextResolve(url.href, context)
      }
    }
    return nextResolve(specifier, context)
  },
})
