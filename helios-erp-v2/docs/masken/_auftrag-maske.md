# Auftrag für den Bau einer Maske (gilt für jeden Agenten, der eine Maske baut)

Helios ERP V2 ist der Nachbau des ERP «XS:Dispo»: .NET 9, C# 13, EF Core 9 mit PostgreSQL,
MediatR, FluentValidation, FluentResults; Oberfläche React 19, TypeScript, TanStack Query 5,
Tailwind 4. Repo: `C:\Users\M Konrad\Desktop\Development\XS Analyzer\helios-erp-v2`.
Analyse-Material des Altsystems (nur lokale Dateien, nur lesen):
`C:\Users\M Konrad\Desktop\Development\XS Analyzer\output\`.

Kommentare, Texte der Oberfläche und Meldungen sind deutsch in Schweizer Schreibweise
(«ss» statt «ß»). Mehrere Agenten bauen gleichzeitig andere Masken.

## Harte Regeln

1. **Kein `dotnet`-Befehl** (kein build, test, ef). Parallele Builds zerstören sich
   gegenseitig. Gebaut, migriert und getestet wird danach zentral.
2. Im Ordner `web/` ist `npx --no-install tsc --noEmit` erlaubt. Fehler ausserhalb der
   eigenen Dateien gehören anderen Agenten. Kein `npm install`, keine neuen Abhängigkeiten.
3. **Kein Datenbankzugriff, kein Netzwerk.** Der Ordner
   `C:\Users\M Konrad\Desktop\Development\XS Analyzer\config\` wird nie geöffnet.
4. `TreatWarningsAsErrors=true` und Nullable sind eingeschaltet: sauberer Code.
5. **Nur neue Dateien in den im Auftrag genannten eigenen Ordnern.** Bestehende Dateien
   werden nicht geändert, ausser der Auftrag nennt sie ausdrücklich. Das gilt besonders für
   `DependencyInjection.cs`, `Program.cs`, DbContexts, `MenuCatalog.cs`, `AssemblyMarker.cs`,
   `web/src/app/screens.tsx`, `tools/Helios.LegacyImport/Program.cs`, Projektdateien,
   Migrationen und fremde Tests. Stattdessen stehen die nötigen Zeilen im Bericht.
6. Entitäten werden über `context.Set<T>()` des Modul-DbContexts angesprochen; ihre
   Konfigurationsklassen in der Infrastructure-Assembly werden von selbst gefunden.
7. Berechtigungs-Konstanten liegen in einer eigenen Datei der Maske
   (`<Präfix>.view`, `.edit`, `.delete`).

8. **Dateien nur mit dem Schreib-Werkzeug anlegen**, nie über die Shell (heredoc, echo):
   die Shell verschluckt doppelte Rückstriche und wandelt `\uXXXX` um.
9. Jedes Repository implementiert die ganze Schnittstelle `IRepository<T, TId>` aus
   `Helios.Shared` (auch `ExistsAsync`); vorher dort nachlesen.
10. In den Export-Dateien (`*.sql`) kommen die Wörter «Passwort» und «Password» nicht vor,
    auch nicht im Kommentar: die Schutzprüfung weist die Datei sonst ab.
11. Formatierte Texte des Originals (RTF) werden reiner Text; die Übernahme meldet die
    betroffenen alten Nummern. Muster: `LegacyContractText` im Modul Offerten.
12. Verweise auf andere Module nur als Id (`Guid?`) oder Typnummer (`int`); die Oberfläche
    lädt Auswahllisten über die API der anderen Maske. Ist die Maske, auf die verwiesen
    wird, noch nicht gebaut, bleibt das Feld als Id im Modell und fehlt in der Oberfläche;
    es steht im Bericht.
13. Ist die Maske sehr gross, zuerst den Kern vollständig bauen (Liste, Formular,
    Unterlisten mit eigenen Tabellen) und im Bericht genau nennen, was fehlt. Lieber weniger
    und sauber als alles halb.

## Zuerst lesen

1. **Original:** `output/sys/XS_SYS_V250_Welti/contexts/<Context>.resolved.xml` (Felder,
   Listen, Aktionen, Validatoren, Vorgaben), die zugehörigen Prozeduren unter
   `output/db/XS_ERP_V250_Welti/sql/procedures/` und Tabellen unter `…/sql/tables/`. Mit
   einer Suche über die Prozeduren klären, wer die Tabelle sonst noch liest: diese Felder
   brauchen die späteren Masken.
2. **Muster:** die Maske «Währung» (`src/Modules/Helios.Modules.Finance/**`, Tests
   `tests/Helios.Modules.Finance.Tests/Currencies/*`, Oberfläche
   `web/src/features/finance/currencies/*`) und als kleineres Beispiel «Artikelkategorie»
   (`src/Modules/Helios.Modules.Item/**`, `tests/Helios.Modules.Item.Tests/Categories/*`,
   `web/src/features/item/categories/*`, `tools/Helios.LegacyImport/ItemCategoryImport.cs`).
   Dazu `web/src/lib/api.ts`, `web/src/app/screenProps.ts`,
   `web/src/features/auth/authContext.ts` (`useAuth().hasPermission`).
3. **Grundsätze:** `docs/abweichungen-vom-original.md` (Fehler werden berichtigt, Schwächen
   nicht übernommen, Unnötiges weggelassen, alles wird festgehalten),
   `docs/masken/stammdaten-paket-1.md`.

## Was zu einer Maske gehört

- **Domäne:** mandantengebundene `AuditableEntity` mit `LegacyId`; Regeln als
  `BusinessRuleViolationException` mit Regelname.
- **Anwendung:** Liste, Einzelabruf, Anlegen, Ändern (`ExpectedVersion` → 409), Löschen
  (Soft Delete). Jeder Handler prüft die Berechtigung über `ICurrentUser`. Befehle geben
  nur die Id zurück. Abfragen, die andere Masken für Auswahllisten brauchen, verlangen nur
  eine Anmeldung und stehen im Bericht.
- **Datenzugriff:** Konfiguration (Längen, eindeutige Indizes mit Filter auf nicht
  gelöschte Zeilen, `(tenant_id, legacy_id)` eindeutig) und Repository.
- **API:** REST wie `CurrenciesController`; Routennamen anwendungsweit eindeutig
  (`"<Maske>.GetById"`).
- **Tests:** Regeln der Domäne und alle Handler mit einem Repository im Speicher.
- **Oberfläche:** `export function <Name>Page({ active, onDirtyChange }: ScreenProps)`:
  Liste, Formular, Werkzeugleiste Neu / Speichern (Ctrl+S nur wenn `active`) / Löschen /
  Aktualisieren; nur lesbar ohne Recht; vor dem Senden prüfen; ein Nachladen überschreibt
  nie ungespeicherte Eingaben; gesendet wird die Versionsmarke, auf der die Eingabe beruht;
  Konflikt (409) mit «Aktuellen Stand laden». Fremde Texte nie als HTML ausgeben.
- **Übernahme:** `public static class <Name>Import` mit `public const string Command` und
  `public static Task<int> RunAsync(IServiceProvider services, string exportDirectory,
  Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)`.
  Liest nur exportierte JSON-Dateien (`<exportDirectory>/<Tabelle>.json`, flache Objekte;
  Zahlen als Zahl oder Text, Daten als `yyyy-MM-dd HH:mm:ss[.fff]`), ist wiederholbar über
  `LegacyId`, kennt `--dry-run`, nennt im Bericht nur alte Nummern (keine Namen). Rückgabe
  0 in Ordnung, 1 Abbruch, 2 Zeilen fehlgeschlagen. Enthält der Export mehrere Firmen, gilt
  die Firma, deren `LegacyId` an der Firma des Mandanten steht (`Company.LegacyId` im
  `SystemAdminDbContext`), sonst Firma 1.
- **Export:** je benötigter Alt-Tabelle eine Datei
  `tools/Helios.LegacyImport/exports/<befehl>.<Tabelle>.sql` mit genau einem `SELECT` und
  fester Spaltenliste (kein `SELECT *`, keine Passwort-Spalten, keine Bilder). Sie wird
  zentral nur lesend ausgeführt.

## Bericht (knapp und sachlich)

1. Angelegte und geänderte Dateien.
2. Genaue Zeilen für die gemeinsamen Dateien: Registrierung (DI), `screens.tsx` (Import und
   Eintrag), `MenuCatalog.cs` (Präfix), Befehl der Übernahme.
3. Neue Tabellen, Spalten, Indizes; von Hand nötiges SQL für die Migration.
4. Abfragen für andere Masken und wie man sie aufruft.
5. Weggelassene Felder mit Grund; Abweichungen vom Original; vermutete Fehler des
   Originals mit Datei und Zeile (je eine Zeile).
6. Ergebnis der Typprüfung.
7. Auffälliges in bestehendem Code (Datei und Zeile).

Nicht behaupten, es übersetze oder funktioniere: gebaut und ausgeführt wird zentral.
