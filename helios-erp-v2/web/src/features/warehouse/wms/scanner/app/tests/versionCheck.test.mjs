import assert from 'node:assert/strict'
import test from 'node:test'
import { chooseEntryScript, isNewVersion, moduleScriptSources } from '../versionCheck.ts'

// WR-S52: Name des Einstiegsskripts in `scanner.html` statt APK-Versionsdatei (`LoginViewModel.cs:122-145`, W-S04).

const built = (name) => `<!doctype html>
<html lang="de-CH">
  <head>
    <meta charset="UTF-8" />
    <title>Helios Scanner</title>
    <script type="module" crossorigin src="/assets/${name}"></script>
    <link rel="modulepreload" crossorigin href="/assets/vendor-abc.js">
    <link rel="stylesheet" crossorigin href="/assets/scanner-def.css">
  </head>
  <body><div id="root"></div></body>
</html>`

test('gebaute Seite: das Skript der Scanner-App', () => {
  assert.deepEqual(moduleScriptSources(built('scanner-B4x9.js')), ['/assets/scanner-B4x9.js'])
  assert.equal(chooseEntryScript(moduleScriptSources(built('scanner-B4x9.js'))), '/assets/scanner-B4x9.js')
})

test('Entwicklungsumgebung: das Hilfsskript von Vite zählt nicht', () => {
  const html = `<script type="module" src="/@vite/client"></script>
    <script type="module" src="/src/features/warehouse/wms/scanner/app/main.tsx"></script>`
  assert.equal(chooseEntryScript(moduleScriptSources(html)), '/src/features/warehouse/wms/scanner/app/main.tsx')
})

test('gewöhnliche Skripte und Skripte ohne Quelle werden übergangen', () => {
  const html = `<script>var x = 1</script><script type="module">import './a.js'</script><script src="/legacy.js"></script>`
  assert.deepEqual(moduleScriptSources(html), [])
  assert.equal(chooseEntryScript([]), null)
})

test('neue Version nur, wenn beide Namen bekannt sind und abweichen', () => {
  assert.equal(isNewVersion('/assets/scanner-a.js', '/assets/scanner-b.js'), true)
  assert.equal(isNewVersion('/assets/scanner-a.js', '/assets/scanner-a.js'), false)
  assert.equal(isNewVersion(null, '/assets/scanner-b.js'), false)
  assert.equal(isNewVersion('/assets/scanner-a.js', null), false)
})
