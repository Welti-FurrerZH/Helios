// Tests der reinen Logik der Scanner-App (Menü und Rechte, Seitenregister, Sortierung der Aufträge, Mengen,
// Kamera-Formate, Erkennen eines Scans während einer Rückfrage, Version, Auswahl in «Hinzufügen», Felder der
// Anmeldung). Sie laufen mit dem Testläufer von Node, ohne zusätzliches Paket; Node liest die TypeScript-Dateien
// direkt (Typen werden entfernt). Aufruf im Ordner `web/`:
//
//   node --import ./src/features/warehouse/wms/scanner/app/tests/register.mjs --test "src/features/warehouse/wms/scanner/app/tests/*.test.mjs"
//
// Diese Datei ergänzt beim Laden die Endung `.ts` bzw. `.tsx`, die der Quelltext (wie für Vite üblich) weglässt.
// Seiten (`.tsx`) kann Node nicht übersetzen: Für sie lädt der Test einen Platzhalter, der jede benannte Ausfuhr
// (`export function X`, `export const X`) als leere Komponente mit dem Namen `X` liefert. So prüft der Test das
// Seitenregister (`pages.ts`) mit den echten Einträgen, ohne die Seiten zu laden.
import { existsSync, readFileSync } from 'node:fs'
import { registerHooks } from 'node:module'
import { fileURLToPath } from 'node:url'

const exportedName = /^export\s+(?:async\s+)?(?:function|const|class)\s+([A-Za-z_$][\w$]*)/gm

registerHooks({
  resolve(specifier, context, nextResolve) {
    const relative = specifier.startsWith('./') || specifier.startsWith('../')
    if (relative && context.parentURL !== undefined && !/\.[cm]?[jt]sx?$/.test(specifier)) {
      for (const ending of ['.ts', '.tsx']) {
        const url = new URL(`${specifier}${ending}`, context.parentURL)
        if (existsSync(fileURLToPath(url))) {
          return nextResolve(url.href, context)
        }
      }
    }
    return nextResolve(specifier, context)
  },
  load(url, context, nextLoad) {
    if (url.startsWith('file:') && url.endsWith('.tsx')) {
      const text = readFileSync(fileURLToPath(url), 'utf8')
      const names = [...new Set(Array.from(text.matchAll(exportedName), (match) => match[1]))]
      const source = names.map((name) => `export const ${name} = function ${name}() { return null }`).join('\n')
      return { format: 'module', source, shortCircuit: true }
    }
    return nextLoad(url, context)
  },
})
