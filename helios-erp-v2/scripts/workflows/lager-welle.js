export const meta = {
  name: 'lager-welle',
  description: 'Eine Welle des Lagermoduls (Gesamtplan W1-W4) bauen, je Paket unabhängig nachprüfen und nachbessern',
  phases: [
    { title: 'Bauen', detail: 'alle Pakete der Welle gleichzeitig' },
    { title: 'Nachprüfen', detail: 'je Paket ein unabhängiger Prüfer' },
    { title: 'Nachbessern' },
  ],
}

// args: { wave: 'W1', section: '4.2', packages: [{ key: 'LK', title: 'Lagerkern' }, ...], note: '...' }
const W = args.wave
const REPO = 'C:/Users/M Konrad/Desktop/Development/XS Analyzer/helios-erp-v2'
const DOCS = REPO + '/docs/geschaeft'
const SP = 'C:\\Users\\MKONRA~1\\AppData\\Local\\Temp\\claude\\fa3da03e65f43029\\1f9683eb-66c2-4804-9a81-7e2c006037b1\\scratchpad'

const COMMON = `Projekt Helios ERP V2 (Nachbau XS:Dispo), Repo ${REPO}.
Zuerst vollständig lesen (verbindlich): ${DOCS}/_auftrag-bau.md (besonders «Lager-Wellen W1 bis W4», «Muster für Ports…», «Harte Regeln», «Bericht»)
und ${DOCS}/warehouse-gesamtplan.md – er geht den Einzelentwürfen vor (Abschnitte 1 bis 3, 4.${W === 'W1' ? '2' : W === 'W2' ? '3' : W === 'W3' ? '4' : '5'} und 4.6, 5).
Dann die Abschnitte des Einzelentwurfs, die dein Paket in der Spalte «Signaturen» nennt: ${DOCS}/lager-entwurf.md (LE), mietkonto-entwurf.md (ME), kundenlager-entwurf.md (KE), materialschein-entwurf.md (MS).
Entscheide des Auftraggebers: ${REPO}/docs/abweichungen-vom-original.md Abschnitt C (besonders C-078 bis C-089: einheitliche Mietperioden, WMS später im selben Modul, Scanner im WMS,
Kundenlager ganz übernehmen, Materialschein bearbeiten wird gebaut, Mietkonto-Rechte, Nachtlauf schliessen, Transfer nur offene Positionen, Inventur wird gebaut, Mietverlauf bleibt im Altsystem).
Original zum Nachlesen: C:/Users/M Konrad/Desktop/Development/XS Analyzer/output/db/XS_ERP_V250_Welti/sql/ und output/sys/XS_SYS_V250_Welti/contexts/.

Harte Regeln (Kurzfassung, Details im Bauauftrag):
- Nur die Ordner und benannten Dateien deines Pakets (Gesamtplan 4.x, Spalte «Ordner (nur diese)»). Gemeinsame Dateien (DependencyInjection.cs der Module, Program.cs, IntegrationRegistration.cs,
  MenuCatalog.cs, screens.tsx, tools/Helios.LegacyImport/Program.cs, Projektdateien, Migrationen, appsettings.json) ändert nur der Koordinator: Zeilen im Bericht nennen.
- Gleichzeitig bauen die anderen Pakete der Welle. Programmiere gegen die Signaturen im Gesamtplan/Entwurf; braucht dein Paket Typen eines anderen Pakets derselben Welle, warte, bis sie im Repo
  bestehen und sich bauen lassen (alle paar Minuten prüfen), ändere fremde Dateien nie.
- Fehler des Originals berichtigen, ohne Rückfrage, je mit Test (Entwurf: vermutete Fehler).
- Bauen/Testen nur isoliert: dotnet test "tests\\<Projekt>\\<Projekt>.csproj" --artifacts-path "${SP}\\lager-${W}-<paket>-artifacts" --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
  (PowerShell Start-Job + Wait-Job -Timeout 900). Nie ohne --artifacts-path, nie die ganze Solution, kein dotnet ef, kein dotnet run, keine Datenbank, kein Netz, keine Netzlaufwerke.
  Bricht der Build wegen halbfertiger Arbeit eines anderen Pakets: warten, erneut versuchen.
- Oberfläche: npx --no-install tsc --noEmit im Ordner web/; Bausteine aus web/src/components/ui/, Gestaltungsgrundlage, kompakt, nichts überlappt; Aufbau wie im Original.
- Nie öffnen: config/ der Analyse, src/Helios.Api/appsettings.Development.json, output/x/configs/, output/sys/**/applications.json. Keine Zugangsdaten wiedergeben.
- TreatWarningsAsErrors, Nullable; Deutsch in Schweizer Schreibweise (kein ß); Dateien UTF-8 ohne BOM, LF.
- Grosse Tabellen (Aufträge 161'000, Positionen 1,25 Mio., Etappen 422'000): jede Abfrage begrenzt und über einen Index; fehlende Indizes im Bericht nennen.
${args.note || ''}

Schlussbericht (letzte Antwort, höchstens 60 Zeilen): 1 Dateien; 2 genaue Zeilen für gemeinsame Dateien; 3 Tabellen/Spalten/Indizes für die Migration (und von Hand nötiges SQL);
4 Abweichungen vom Entwurf/Gesamtplan mit Grund (je eine Zeile «Original | Nachbau» fürs Register); 5 wörtliche Schlusszeilen der Testläufe und der Typprüfung; 6 Offenes (worauf es wartet).`

// Ein Paket ohne Zeile im Gesamtplan (Nachzug) bringt seinen Auftrag in `brief` mit: { key: 'NZ', title: '...', brief: '...' }
const taskOf = p => p.brief
  ? `Du baust **${p.key} ${p.title}** zusammen mit der Lager-Welle ${W}. Dein Paket hat keine Zeile im Gesamtplan; sein Auftrag (Ordner und Dateien eingeschlossen):\n${p.brief}`
  : `Du baust Paket **${p.key} ${p.title}** der Lager-Welle ${W} (Zeile ${p.key} in Gesamtplan 4.x).`
const briefOf = p => (p.brief ? `Auftrag des Pakets (keine Zeile im Gesamtplan):\n${p.brief}\n\n` : '')

phase('Bauen')
const built = await parallel(args.packages.map(p => () =>
  agent(`${COMMON}\n\n${taskOf(p)}`,
    { label: `bauen:${p.key}`, phase: 'Bauen' }).then(report => ({ ...p, report }))))

phase('Nachprüfen')
const results = await pipeline(
  built.filter(Boolean),
  b => agent(`${COMMON}\n\nDu bist unabhängiger Nachprüfer für Paket ${b.key} ${b.title} der Lager-Welle ${W}. Ändere nichts.
${briefOf(b)}Bericht des Pakets:\n${b.report}\n\nPrüfe am Code gegen Gesamtplan, Entwurf und Original: fehlende Funktionen der Zeile des Pakets; falsche Regeln (Beträge, Mengen, Perioden, Status);
Rückwirkungen auf Auftrag/Rechnung/Mietkonto; Idempotenz der Übernahme; Transaktion und Mandant; Rechte; unbegrenzte Abfragen; Abweichungen von Signaturen, die andere Pakete erwarten;
fehlende Tests. Lass die Testprojekte des Pakets isoliert laufen (--artifacts-path ${SP}\\lager-${W}-verify-${b.key}-artifacts).
Antworte mit «offen:» und nummerierter Liste (Schwere, Datei:Zeile, Ablauf, Massnahme) oder «keine offenen Punkte», dazu die Schlusszeilen der Tests.`,
    { label: `nachprüfen:${b.key}`, phase: 'Nachprüfen' }).then(v => ({ ...b, verify: v })),
  r => {
    if (!r || !r.verify || /keine offenen Punkte/i.test(r.verify)) return { ...r, fixup: null }
    return agent(`${COMMON}\n\nDu setzt Paket ${r.key} ${r.title} der Lager-Welle ${W} fort. ${briefOf(r)}Der Nachprüfer meldet:\n${r.verify}\n\nBehebe jeden zutreffenden Punkt mit Test (zuerst am Code prüfen).
Punkte in fremden Dateien: nicht ändern, genaue Zeilen für den Koordinator nennen. Schlussbericht wie oben, nur die Nachbesserung.`,
      { label: `nachbessern:${r.key}`, phase: 'Nachbessern' }).then(f => ({ ...r, fixup: f }))
  },
)
return results.map(r => r && ({ key: r.key, title: r.title, report: r.report, verify: r.verify, fixup: r.fixup }))
