export const meta = {
  name: 'miet-nachzug-2',
  description: 'Verwaiste Perioden der Übernahme (E), Storno gibt Mietperioden frei (C-092), Vorausfakturierung bis 12 Monate (C-093)',
  phases: [
    { title: 'Bauen', detail: 'drei Pakete mit getrennten Dateien' },
    { title: 'Nachprüfen', detail: 'je Paket ein unabhängiger Prüfer' },
    { title: 'Nachbessern' },
  ],
}

const ROOT = 'C:/Users/M Konrad/Desktop/Development/XS Analyzer'
const REPO = ROOT + '/helios-erp-v2'
const SP = 'C:\\Users\\MKONRA~1\\AppData\\Local\\Temp\\claude\\fa3da03e65f43029\\1f9683eb-66c2-4804-9a81-7e2c006037b1\\scratchpad'
const INV = 'src/Modules/Helios.Modules.Invoice'
const WH = 'src/Modules/Helios.Modules.Warehouse'

const COMMON = `Projekt Helios ERP V2 (Nachbau XS:Dispo), Repo ${REPO}.
Lies zuerst: ${REPO}/docs/geschaeft/_auftrag-bau.md (Abschnitte «Harte Regeln», «Muster für Ports…», «Bericht»); im Register ${REPO}/docs/abweichungen-vom-original.md
die Zeilen A-097, A-098, A-108, A-112, C-065, C-067, C-078, C-090 bis C-093; im Mietkonto-Entwurf ${REPO}/docs/geschaeft/mietkonto-entwurf.md alles zu «fakturiert bis» (R-31, R-40 bis R-42, R-86, R-87, VM-4).
Original zum Nachlesen: ${ROOT}/output/db/XS_ERP_V250_Welti/sql/ (z. B. procedures/usp_INVOv3_InitInvoiceMakeRentItem.sql, usp_INVOv2_CopyInvoice.sql).

Harte Regeln:
- Nur die Dateien deines Pakets (unten). Gleichzeitig arbeiten die anderen Pakete PE, ST, VF (je nach Start), die Pakete der Rechnungs- und Mietkonto-Übernahme und sechs Pakete der Lager-Welle W3 im selben Arbeitsordner. Ändere nie fremde Dateien.
  Brauchst du eine Änderung in einer fremden oder gemeinsamen Datei (DependencyInjection.cs, Program.cs, IntegrationRegistration.cs, MenuCatalog.cs, screens.tsx, Migrationen, Projektdateien): genaue Zeilen im Bericht nennen.
- Neue Tests in neuen Testdateien mit dem Kürzel deines Pakets im Namen. Bestehende Testdateien nur, wenn deine Änderung sie bricht; dann im Bericht nennen.
- Kein Commit, kein git checkout/stash/reset.
- Bauen und testen nur isoliert: dotnet test "<Testprojekt>.csproj" --artifacts-path "${SP}\\mn2-<paket>-artifacts" --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
  (PowerShell Start-Job und Wait-Job -Timeout 900). Nie ohne --artifacts-path, nie die ganze Solution, kein dotnet ef, kein dotnet run.
  Keine Datenbank, kein Netz, keine Netzlaufwerke, kein Altsystem. Bricht der Build wegen halbfertiger Arbeit eines anderen Pakets: warten, erneut versuchen.
- Oberfläche: npx --no-install tsc --noEmit im Ordner web/; Bausteine aus web/src/components/ui/; kompakt, nichts überlappt.
- Nie öffnen: ${ROOT}/config/, src/Helios.Api/appsettings.Development.json, output/x/configs/, output/sys/**/applications.json, output/analysis/mietperioden/. Keine Zugangsdaten wiedergeben.
- Tests nur mit erfundenen Werten, keine Kundendaten.
- TreatWarningsAsErrors, Nullable. Deutsch in Schweizer Schreibweise (kein ß). Dateien UTF-8 ohne BOM, LF. Jede Änderung mit Test.

Schlussbericht (letzte Antwort, höchstens 50 Zeilen): 1 Dateien; 2 genaue Zeilen für fremde oder gemeinsame Dateien; 3 Tabellen, Spalten, Indizes (nur falls nötig);
4 Registerzeilen «Original | Nachbau»; 5 wörtliche Schlusszeilen der Testläufe und der Typprüfung; 6 Offenes, und was der Koordinator danach mit den Daten tun muss.`

const PACKAGES = [
  {
    key: 'PE', title: 'Übernahme: Perioden mit verwaister Rechnungszeile (Fehler E)',
    files: `Deine Dateien: ${REPO}/tools/Helios.LegacyImport/InvoiceImport.cs, InvoiceImportRows.cs, InvoiceImportSupport.cs, InvoiceImportLookups.cs, exports/invoices.*.sql (nur SELECT);
Tests in tests/Helios.Modules.Invoice.Tests/Import/ (neue Datei).`,
    task: `Befund: Rund 12'800 Zeilen aus tblInvoiceItemPeriod zeigen mit intInvoiceDID auf eine Rechnungszeile, die es im Altsystem nicht mehr gibt (Export-Spalte IsLineMissing = 1;
das Original legt Rechnungszeilen beim Bearbeiten neu an, die Periode behält den alten Schlüssel). Heute zählt die Übernahme sie nur («Position fehlt im Altsystem», InvoiceImport.FinishPeriods) und übernimmt sie nicht.
Damit fehlen sie in der Sperre gegen Doppelfaktura (übernommene Entwürfe), im Prüflauf und bei Gutschriften (Abschrift kopiert die Perioden der Zeile).
Aufgabe: Eine solche Periode wird der Zeile derselben Rechnung (intInvoiceID) zugeordnet, wenn es genau eine übernommene, nicht gelöschte Zeile mit demselben Artikel (intItemID) gibt
(und, falls die Periode einen Auftrag trägt, demselben Auftrag). Gibt es mehrere: eindeutig machen über Zeitraum oder Menge nur, wenn das sicher ist (Regel im Kommentar begründen); sonst nicht übernehmen.
Jede Zuordnung als Befund «Periode neu zugeordnet» mit dem Schlüssel der Periode und der Zeile; jede nicht zuordenbare mit Grund (keine Zeile, mehrdeutig, Rechnung nicht übernommen).
Die Übernahme bleibt wiederholbar (gleiche Zuordnung bei jedem Lauf; bestehende Perioden werden über LegacyId erkannt). Zähler im Bericht des Befehls je Ergebnis.`,
  },
  {
    key: 'ST', title: 'Storno-Gutschrift gibt Mietperioden frei (C-092)',
    files: `Deine Dateien: im Rechnungsmodul ${INV}/Helios.Modules.Invoice.Application/Invoices/InvoiceFinalizer.cs, InvoiceDraftWriter.cs (nur InvoiceCredits und was die Freigabe braucht), InvoiceReconcile.cs,
${INV}/Helios.Modules.Invoice.Application/Rental/**, ${INV}/Helios.Modules.Invoice.Application/Common/Ports/InvoiceRentSource.cs, die Schnittstelle IInvoiceSaveGuard (Application/Common),
${INV}/Helios.Modules.Invoice.Infrastructure/Persistence/Invoices/InvoiceSaveGuard.cs; im Host src/Helios.Api/Integration/Invoice/Rental/**;
im Lager ${WH}/Helios.Modules.Warehouse.Domain/Rental/RentAccountLine.cs, ${WH}/Helios.Modules.Warehouse.Application/Rental/Integration/** und die Verträge in Application/Rental/Common/RentalOfferContracts.cs;
Tests: neue Dateien in tests/Helios.Modules.Invoice.Tests/Rental/, tests/Helios.Modules.Warehouse.Tests/Rental/Integration/, tests/Helios.Api.Tests/Integration/Warehouse/Rental/.
Nicht deine Dateien: Series/**, InvoiceProposalQueries.cs, InvoiceErrors/InvoiceMessages (gehören Paket VF), tools/** (Paket PE).`,
    task: `Entscheid C-092 (08.12.2026): Eine definitive Storno-Gutschrift gibt die Mietperioden ihrer Rechnung wieder frei; die nächste Rechnung bzw. Serie verrechnet sie wieder; die Sperre gegen Doppelfaktura bleibt.
Das Original gibt nichts frei (es zählt jede nicht gelöschte Periode). Heute zählen in Helios die Perioden einer stornierten Rechnung weiter (Kommentare in RentLineBillingQueries.cs und InvoiceSaveGuard.cs).
Vorgaben, am Code prüfen und begründet umsetzen:
1. Welche Periode frei wird: Eine Periode der Rechnung X ist frei, wenn eine definitive Gutschrift mit SourceInvoiceId = X eine Periode mit derselben Mietkonto-Position, demselben Von und Bis trägt
   (die Abschrift kopiert die Perioden der Zeile, InvoiceProposalQueries GetCreditNoteProposal; eine Teil-Gutschrift gibt nur ihre Perioden frei). Gleiches Muster wie C-065 für Auftragspositionen.
2. InvoiceSaveGuard.BilledPeriodsQuery: freie Perioden zählen nicht mehr (EXISTS über invoice_line_periods der Gutschrift, Index auf rent_account_line_id nutzen; Mandant und Löschkennzeichen über die Filter).
   Damit wirken Speichern (Einzelrechnung, Serie) und «fakturiert bis» (ListRentLineBillings) gleich. Kommentare dort nachführen.
3. Zustand im Mietkonto: «fakturiert bis» ist das Späteste aus LegacyBilledThrough, LastInvoicedThrough und den Rechnungen (RentAccountLine.BilledThrough, RentPeriodQueries).
   Neue Nachmeldung der Gutschrift an das Mietkonto (Port IInvoiceRentSource, Adapter im Host, Befehl im Lager): je frei gewordener Periode
   - LastInvoicedThrough: trägt die Position LastInvoiceId = X und LastInvoicedThrough = Bis der Periode, dann zurück auf Von − 1 Tag und LastInvoiceId leer;
   - LegacyBilledThrough (stornierte übernommene Rechnung): ist es gleich dem Bis der Periode, zurück auf Von − 1 Tag;
   - wurde die Position von X mit Grund «Abschlussrechnung» geschlossen (CloseWith(FinalInvoice, …, X)), wieder öffnen;
   - wiederholbar ohne Wirkung beim zweiten Mal; eine inzwischen neu verrechnete Periode (andere Rechnung) bleibt unberührt.
   Prüfe, ob eine «Lücke» (Storno einer älteren Periode, spätere verrechnet) von selbst wieder angeboten wird; wenn nicht, im Bericht als Grenze nennen (Einzelrechnung von Hand), nicht umbauen.
4. InvoiceFinalizer.FollowUpAsync: bei einer definitiven Storno-Gutschrift die neue Nachmeldung als Schritt (Warnung statt Fehler wie die übrigen Schritte);
   bei einer Wiederholung der Nachmeldung der Rechnung X (isRepeat, Abgleich 5.10, R-87) die frei gewordenen Perioden NICHT erneut als fakturiert melden (InvoiceCredits um die Perioden erweitern).
   InvoiceReconcile: dieselbe Ausnahme in der nächtlichen Wiederholung und die Nachmeldung der Gutschriften der letzten 30 Tage wiederholen.
5. Tests: ganze Abläufe (Rechnung definitiv → Gutschrift definitiv → Periode wieder im Angebot und speicherbar; Teil-Gutschrift; übernommene Rechnung; Wiederholung; Abschlussrechnung wieder offen).
6. Zusatz aus der Nachprüfung der Rechnungsübernahme (gleiche Dateien): InvoiceFinalizer.FinalizeAsync prüft die Sperre nicht. Ein übernommener Entwurf (IsLegacy, Status 35) lässt sich direkt
   abschliessen, ohne je über InvoiceDraftWriter gespeichert zu werden; zwei übernommene Entwürfe derselben Periode würden so beide verbucht. Massnahme: InvoiceFinalizer erhält
   IInvoiceSaveGuard? saveGuard = null (DI wie in InvoiceDraftWriter, Registrierung besteht in InvoicePersistenceRegistration.cs); in der Transaktion vor dem Vergeben der Nummer für invoice.IsLegacy
   LockOrdersAsync(InvoiceLinks.RentLockIds(p)) und InvoiceLinks.EnsureRentPeriodsFreeAsync(saveGuard, invoice.Id.Value, p) mit p = InvoiceLinks.RentPeriods(Kind, Zeilen); bei Fehler kein Abschluss. Test: zwei übernommene Entwürfe, direkt abschliessen, der zweite scheitert.
   Ausserdem die überholten Kommentare: Application/Common/InvoiceSaveGuard.cs (Z. 32-33) und Rental/RentLineBillingQueries.cs (Z. 23-24) sagen «ohne übernommene»; richtig ist «ohne übernommene verbuchte; übernommene Entwürfe (Status 35) zählen» (InvoiceSaveGuard.HoldsRentPeriods).`,
  },
  {
    key: 'VF', title: 'Vorausfakturierung höchstens 12 Monate (C-093)',
    files: `Deine Dateien: ${INV}/Helios.Modules.Invoice.Application/Series/**, ${INV}/Helios.Modules.Invoice.Application/Invoices/InvoiceProposalQueries.cs, InvoiceCommands.cs (nur falls nötig),
${INV}/Helios.Modules.Invoice.Application/Common/InvoiceErrors.cs und die Meldungstexte des Moduls, ${INV}/Helios.Modules.Invoice.Api/InvoiceSeriesController.cs, InvoicesController.cs;
web/src/features/invoice/series/**, web/src/features/invoice/invoices/**; Tests: neue Dateien in tests/Helios.Modules.Invoice.Tests/Series/ und tests/Helios.Modules.Invoice.Tests/Invoices/ (oder wo die Vorschlagstests liegen).
Nicht deine Dateien: InvoiceFinalizer.cs, InvoiceDraftWriter.cs, InvoiceReconcile.cs, Application/Rental/**, InvoiceSaveGuard.cs (Paket ST), tools/** (Paket PE).`,
    task: `Entscheid C-093 (08.12.2026): Das Periodenende eines Laufs bzw. der Einzelrechnung darf bis 12 Monate nach heute liegen; ein späteres Periodenende nur nach ausdrücklicher Bestätigung im Lauf bzw. in der Einzelrechnung.
Im Original ist das Periodenende frei wählbar (2025/26 meist bis 3 Monate, einzelne Jahre voraus, ein Entwurf bis 2042).
Vorgaben, am Code prüfen und begründet umsetzen:
1. Server: Jeder Einstieg, der Mietperioden mit einem Periodenende berechnet (Serie: Vorschlag, Berechnen, PDF, Speichern des Laufs; Einzelrechnung: Vorschlag mit Mietperioden), prüft
   Periodenende ≤ heute + 12 Monate (Kalendermonate, Tagesdatum aus IDateTimeProvider; Monatsende sauber, z. B. 31.1. + 12 Monate). Darüber nur mit einem neuen Feld «ConfirmAdvanceBilling» = true;
   sonst eine eigene Validierungsmeldung mit festem Code (z. B. invoice.series.advance_beyond_limit), damit die Oberfläche nachfragen kann. Die Grenze als Konstante an einer Stelle.
2. Oberfläche: Serienfakturierung und Rechnung fragen bei dieser Meldung nach («Das Periodenende liegt mehr als 12 Monate in der Zukunft. Trotzdem verrechnen?»), bei Ja mit dem Feld erneut.
3. Ein gespeicherter Lauf mit späterem Periodenende bleibt lesbar und ladbar; die Bestätigung gilt je Aufruf. Übernommene Entwürfe mit weitem Periodenende bleiben unverändert.
4. Tests: Grenze genau (heute + 12 Monate erlaubt, ein Tag mehr nur mit Bestätigung), Monatsende, Serie und Einzelrechnung, Typprüfung der Oberfläche.`,
  },
]

const SELECTED = args && args.only ? PACKAGES.filter(p => args.only.includes(p.key)) : PACKAGES
log(`Pakete: ${SELECTED.map(p => p.key).join(', ')}`)

phase('Bauen')
const results = await pipeline(
  SELECTED,
  p => agent(`${COMMON}\n\nDu baust Paket **${p.key} ${p.title}**.\n${p.files}\n${p.task}`, { label: `bauen:${p.key}`, phase: 'Bauen' })
    .then(report => ({ ...p, report })),
  b => agent(`${COMMON}\n\nDu bist unabhängiger Nachprüfer für Paket ${b.key} ${b.title}. Ändere nichts.\n${b.files}\n${b.task}\n\nBericht des Pakets:\n${b.report}\n\n` +
    `Prüfe am Code gegen Entscheid, Entwurf und Original: Ist jede Vorgabe erfüllt? Stimmen Daten, Perioden und Status? Wiederholbarkeit? Mandant? Transaktion? Rechte? ` +
    `Wirkung auf Serienlauf, Einzelrechnung, Gutschrift und Mietkonto? Unbegrenzte Abfragen? Fehlende Tests? Kundendaten in Code oder Tests? ` +
    `Lass die Testprojekte isoliert laufen (--artifacts-path ${SP}\\mn2-verify-${b.key}-artifacts). ` +
    `Antworte mit «offen:» und nummerierter Liste (Schwere, Datei:Zeile, Ablauf, Massnahme) oder «keine offenen Punkte», dazu die Schlusszeilen der Tests.`,
    { label: `nachprüfen:${b.key}`, phase: 'Nachprüfen' }).then(v => ({ ...b, verify: v })),
  r => {
    if (!r || !r.verify || /keine offenen Punkte/i.test(r.verify)) return { ...r, fixup: null }
    return agent(`${COMMON}\n\nDu setzt Paket ${r.key} ${r.title} fort.\n${r.files}\n${r.task}\n\nDer Nachprüfer meldet:\n${r.verify}\n\n` +
      `Behebe jeden zutreffenden Punkt mit Test (zuerst am Code prüfen). Punkte in fremden Dateien: nicht ändern, genaue Zeilen für den Koordinator nennen. Schlussbericht wie oben, nur die Nachbesserung.`,
      { label: `nachbessern:${r.key}`, phase: 'Nachbessern' }).then(f => ({ ...r, fixup: f }))
  },
)
return results.map(r => r && ({ key: r.key, report: r.report, verify: r.verify, fixup: r.fixup }))
