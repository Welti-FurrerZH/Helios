export const meta = {
  name: 'wms-welle',
  description: 'Eine Welle des WMS (Bereich Wms im Lagermodul, wms-gliederung 7) bauen, je Paket unabhängig nachprüfen und nachbessern, danach je Teil abgleichen',
  phases: [
    { title: 'Bauen', detail: 'alle Pakete der Welle, Abhängige zuletzt' },
    { title: 'Nachprüfen', detail: 'je Paket ein unabhängiger Prüfer, sobald es gebaut ist' },
    { title: 'Nachbessern' },
    { title: 'Abgleich', detail: 'je Teil: Pakete zusammen bauen, Signaturen und Koordinatorzeilen abgleichen' },
  ],
}

// args: { wave: 'W6', packages: [{ key, title, part, brief?, extra? }, ...], groups?: [{ key, title, members: ['OD', ...] }], note?: '...' }
// part: 1 Kern, 2 Masken und Auswertungen, 3 Scanner, 4 Kundenportal, 5 Tracking (bestimmt den Einzelentwurf).
// brief: Auftrag eines Pakets ohne Zeile in den Entwürfen (Nachzug). extra: Ergänzung zu einem Paket mit Zeile.
// Reihenfolge der Pakete = Startreihenfolge (höchstens 12 Agenten gleichzeitig): Pakete, die auf andere warten, zuletzt.
const W = args.wave
const REPO = 'C:/Users/M Konrad/Desktop/Development/XS Analyzer/helios-erp-v2'
const DOCS = REPO + '/docs/geschaeft'
const SP = 'C:\\Users\\MKONRA~1\\AppData\\Local\\Temp\\claude\\fa3da03e65f43029\\1f9683eb-66c2-4804-9a81-7e2c006037b1\\scratchpad'
const PARTS = {
  1: { doc: 'wms-kern-entwurf.md', name: 'Teil 1 WMS-Kern', table: '8.1', shared: '8.2' },
  2: { doc: 'wms-masken-entwurf.md', name: 'Teil 2 Masken und Auswertungen', table: '8.1', shared: '8.8' },
  3: { doc: 'wms-scanner-entwurf.md', name: 'Teil 3 Scanner-App', table: '8.0', shared: '8.8' },
  4: { doc: 'wms-portal-entwurf.md', name: 'Teil 4 Kundenportal', table: '8.1', shared: '8.8' },
  5: { doc: 'wms-tracking-entwurf.md', name: 'Teil 5 Tracking', table: '8.1', shared: '8.8' },
}

const COMMON = `Projekt Helios ERP V2 (Nachbau XS:Dispo und XS:Lager), Repo ${REPO}. Das WMS wird als Bereich «Wms» des Moduls
Helios.Modules.Warehouse gebaut (kein eigenes Programm).
Zuerst vollständig lesen (verbindlich): ${DOCS}/_auftrag-bau.md (besonders «Lager-Wellen W1 bis W4», die Abschnitte «Stand nach Lager-Welle …»
und «Stand nach WMS-Welle …», «Muster für Ports…», «Harte Regeln», «Bericht») und ${DOCS}/wms-gliederung.md (Kurzfassung, 3.3, 4, 7 «Bauwellen WMS»
mit 7.7, 8 mit den Entscheiden vom 08.12. und 15.12.2026) – die Gliederung geht den Einzelentwürfen vor, der ${DOCS}/warehouse-gesamtplan.md
(Abschnitte 1 bis 3) gilt für das ganze Modul.
Dann deinen Einzelentwurf ganz: Teil 1 wms-kern-entwurf.md, Teil 2 wms-masken-entwurf.md, Teil 3 wms-scanner-entwurf.md,
Teil 4 wms-portal-entwurf.md, Teil 5 wms-tracking-entwurf.md (alle in ${DOCS}); von den anderen Teilen die Abschnitte, auf die dein Paket verweist.
Wo ein Entwurf andere Wellen nennt, gilt wms-gliederung 7.7: diese WMS-Welle heisst ${W}.
Entscheide des Auftraggebers: ${REPO}/docs/abweichungen-vom-original.md Abschnitt C (besonders C-079 keine Brücke zum alten WMS, C-080 Scanner im WMS,
C-095 Antworten zur Gruppe A vom 08.12.2026, C-097 Antworten zu den Gruppen B und C vom 15.12.2026).
Grundsatz des Auftraggebers (C-097): XS:Lager ist eine Kopie von XS:Dispo und trägt viele ungenutzte Tabellen und Funktionen. Gebaut wird nur, was
XS:Lager nachweislich nutzt; nenne für jede Maske, Liste und Route die Fundstelle (Entwurf, Gerät, Portal, Daten). Was ohne Fundstelle bleibt, entfällt
und kommt als Zeile ins Register (Bericht Punkt 4).
Original zum Nachlesen: C:/Users/M Konrad/Desktop/Development/XS Analyzer/output/db/XS_WMS_DATA_Welti/sql/, output/db/XS_ERP_V250_Welti/sql/,
output/sys/XS_WMS_SYS_Welti/contexts/ und die Quellen, die dein Entwurf in «Quellen» nennt.

Harte Regeln (Kurzfassung, Details im Bauauftrag):
- Nur die Ordner und benannten Dateien deines Pakets (Spalte «Ordner» der Paketübersicht deines Entwurfs; Ordnerprüfung in wms-gliederung 7.2).
  Gemeinsame Dateien (DependencyInjection.cs der Module, Program.cs, IntegrationRegistration.cs, WmsIntegrationRegistration.cs,
  WarehouseIntegrationRegistration.cs, MenuCatalog.cs, menu.json, screens.tsx, tools/Helios.LegacyImport/Program.cs, Projektdateien, Migrationen,
  appsettings.json, vite.config.ts, HostCurrentUser.cs) ändert nur der Koordinator: genaue Zeilen im Bericht nennen.
- Gleichzeitig bauen die anderen Pakete der Welle. Programmiere gegen die Signaturen der Entwürfe; braucht dein Paket Typen eines anderen Pakets
  derselben Welle, warte, bis sie im Repo bestehen und sich bauen lassen (alle paar Minuten prüfen), ändere fremde Dateien nie.
  Weicht ein anderes Paket von einer Signatur ab, richte dich nach dem gebauten Code und nenne es im Bericht.
- Fehler des Originals berichtigen, ohne Rückfrage, je mit Test (Entwurf: vermutete Fehler). Unnötiges weglassen, wie im Entwurf begründet.
- Bauen/Testen nur isoliert: dotnet test "tests\\<Projekt>\\<Projekt>.csproj" --artifacts-path "${SP}\\wms-${W}-<paket>-artifacts" --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
  (PowerShell Start-Job + Wait-Job -Timeout 900). Nie ohne --artifacts-path, nie die ganze Solution, kein dotnet ef, kein dotnet run, keine Datenbank, kein Netz, keine Netzlaufwerke.
  Bricht der Build wegen halbfertiger Arbeit eines anderen Pakets: warten, erneut versuchen.
- Oberfläche: npx --no-install tsc --noEmit im Ordner web/; Bausteine aus web/src/components/ui/, Gestaltungsgrundlage, kompakt, nichts überlappt; Aufbau wie im Original.
  Dossier-Nr. immer mit formatDossierNumber, Eingabe auch mit Punkten; Raster in Dialogen mit minmax(0,1fr); Rückfragen mit window.confirm wie überall.
- Nie öffnen: config/ der Analyse, src/Helios.Api/appsettings.Development.json, output/x/configs/, output/sys/**/applications.json, Verbindungsdateien der
  dekompilierten Programme (ConnectionString.cs, clsConfig.cs), README der MobileObjects. Keine Zugangsdaten, Schlüssel oder Token wiedergeben.
- Passwörter, PIN und Token nur über Helios.Shared.Application.Security (IPasswordHasher, SessionTokens) und Helios.Shared.Infrastructure.Security
  (Pbkdf2PasswordHasher); keine eigene Kryptographie. Tests nur mit erfundenen Werten.
- TreatWarningsAsErrors, Nullable; Deutsch in Schweizer Schreibweise (kein ß); Dateien UTF-8 ohne BOM, LF. Dateien mit Backslashes oder Unicode-Escapes
  mit dem Write-Werkzeug schreiben, nie über einen Heredoc; in C# statt Backslash-u das Backslash-x mit vier Hexziffern.
- Grosse Tabellen (Aufträge 161'000, Positionen 1,25 Mio., Etappen 422'000, Seriennummern und Journale des WMS): jede Abfrage begrenzt und über einen Index;
  fehlende Indizes im Bericht nennen.
${args.note || ''}

Schlussbericht (letzte Antwort, höchstens 60 Zeilen): 1 Dateien; 2 genaue Zeilen für gemeinsame Dateien; 3 Tabellen/Spalten/Indizes für die Migration (und von Hand nötiges SQL);
4 Abweichungen vom Entwurf/von der Gliederung mit Grund (je eine Zeile «Original | Nachbau» fürs Register); 5 wörtliche Schlusszeilen der Testläufe und der Typprüfung; 6 Offenes (worauf es wartet).`

const partOf = p => PARTS[p.part] || PARTS[1]
const extraOf = p => (p.extra ? `\nErgänzung des Koordinators (geht dem Entwurf vor):\n${p.extra}` : '')
// Ein Paket ohne Zeile im Entwurf (Nachzug) bringt seinen Auftrag in `brief` mit.
const taskOf = p => (p.brief
  ? `Du baust **${p.key} ${p.title}** zusammen mit der WMS-Welle ${W}. Dein Paket hat keine Zeile in den Entwürfen; sein Auftrag (Ordner und Dateien eingeschlossen):\n${p.brief}`
  : `Du baust Paket **${p.key} ${p.title}** der WMS-Welle ${W}: ${partOf(p).name}, Entwurf ${DOCS}/${partOf(p).doc}, Zeile ${p.key} der Paketübersicht (Abschnitt ${partOf(p).table}), Signaturen in Abschnitt 8, gemeinsame Dateien in ${partOf(p).shared}.`) + extraOf(p)
const briefOf = p => (p.brief ? `Auftrag des Pakets (keine Zeile in den Entwürfen):\n${p.brief}\n\n` : `Entwurf des Pakets: ${DOCS}/${partOf(p).doc} (${partOf(p).name}).${extraOf(p)}\n\n`)

phase('Bauen')
const results = await pipeline(
  args.packages,
  p => agent(`${COMMON}\n\n${taskOf(p)}`, { label: `bauen:${p.key}`, phase: 'Bauen' }).then(report => ({ ...p, report })),
  b => agent(`${COMMON}\n\nDu bist unabhängiger Nachprüfer für Paket ${b.key} ${b.title} der WMS-Welle ${W}. Ändere nichts.
${briefOf(b)}Bericht des Pakets:\n${b.report}\n\nPrüfe am Code gegen Gliederung, Entwurf und Original: fehlende Funktionen der Zeile des Pakets; Gebautes ohne Fundstelle in XS:Lager;
falsche Regeln (Mengen, Seriennummern, Bestände, Status, Preise, Rechte je Lagerkunde); Rückwirkungen auf Lager, Auftrag, Dossier, Mietkonto und Stammdaten;
Idempotenz der Übernahme; Transaktion und Mandant; Anmeldung, Geheimnisse und Protokoll (nichts im Klartext); unbegrenzte Abfragen; Abweichungen von Signaturen,
die andere Pakete erwarten; fehlende Tests. Andere Pakete derselben Welle bauen vielleicht noch; ein Build, der an deren halbfertiger Arbeit bricht, ist kein Befund
des Pakets (warten und erneut versuchen).
Lass die Testprojekte des Pakets isoliert laufen (--artifacts-path ${SP}\\wms-${W}-verify-${b.key}-artifacts).
Antworte mit «offen:» und nummerierter Liste (Schwere, Datei:Zeile, Ablauf, Massnahme) oder «keine offenen Punkte», dazu die Schlusszeilen der Tests.`,
    { label: `nachprüfen:${b.key}`, phase: 'Nachprüfen' }).then(v => ({ ...b, verify: v })),
  r => {
    if (!r || !r.verify || /keine offenen Punkte/i.test(r.verify)) return { ...r, fixup: null }
    return agent(`${COMMON}\n\nDu setzt Paket ${r.key} ${r.title} der WMS-Welle ${W} fort. ${briefOf(r)}Der Nachprüfer meldet:\n${r.verify}\n\nBehebe jeden zutreffenden Punkt mit Test (zuerst am Code prüfen).
Punkte in fremden Dateien: nicht ändern, genaue Zeilen für den Koordinator nennen. Schlussbericht wie oben, nur die Nachbesserung.`,
      { label: `nachbessern:${r.key}`, phase: 'Nachbessern' }).then(f => ({ ...r, fixup: f }))
  },
)

const done = results.filter(Boolean)
let checks = []
if (args.groups && args.groups.length) {
  phase('Abgleich')
  checks = await parallel(args.groups.map(g => () => {
    const members = done.filter(r => g.members.includes(r.key))
    const text = members.map(r => `### ${r.key} ${r.title}\nBericht:\n${r.report}\n\nNachprüfung:\n${r.verify}\n\nNachbesserung:\n${r.fixup || '(keine)'}`).join('\n\n')
    return agent(`${COMMON}\n\nDu gleichst ${g.title} der WMS-Welle ${W} ab (Pakete ${g.members.join(', ')}). Alle Pakete der Welle sind fertig gebaut, nachgeprüft und nachgebessert;
die anderen Teile werden gleichzeitig von anderen Abgleichern geprüft (ändere nur Dateien der Pakete ${g.members.join(', ')}).
Aufgabe: (1) Die Testprojekte der Pakete zusammen isoliert bauen und laufen lassen (--artifacts-path ${SP}\\wms-${W}-abgleich-${g.key}-artifacts) und die Typprüfung der
Oberfläche, wenn ein Paket Oberfläche hat. (2) Prüfen, dass die Pakete zueinander passen: Signaturen, Routen, Rechte-Namen, DTO-Felder zwischen Server und Oberfläche,
Bausteine, auf die ein Paket wartet, Fehlercodes. Gefundene Brüche innerhalb dieser Pakete beheben (mit Test). (3) Die Zeilen für gemeinsame Dateien aller Pakete
zu einer bereinigten Liste zusammenführen (Datei, Stelle, genaue Zeile; Doppel und Widersprüche aufgelöst), dazu die Tabellen und Indizes für die Migration und die
Zeilen fürs Register. (4) Schlussbericht höchstens 80 Zeilen: behobene Brüche, bereinigte Koordinatorzeilen, Migration, Register, Schlusszeilen der Tests, Offenes.

Berichte der Pakete:
${text}`, { label: `abgleich:${g.key}`, phase: 'Abgleich' }).then(r => ({ key: g.key, title: g.title, report: r }))
  }))
}

return {
  packages: done.map(r => ({ key: r.key, title: r.title, report: r.report, verify: r.verify, fixup: r.fixup })),
  groups: checks.filter(Boolean),
}
