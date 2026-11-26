# Maske «Währung»

Stand: 11.11.2026 · Modul: Finanzen · Original: Context `Currency` (Version 1.0.2.10)

Erste Maske des Nachbaus (Durchstich). Sie dient als Muster für die übrigen Stammdaten-Masken.

## Was die Maske im Original tut

Quellen: `output/sys/XS_SYS_V250_Welti/contexts/Currency.resolved.xml`,
`output/db/XS_ERP_V250_Welti/sql/procedures/usp_COMM_GetCurrency.sql`,
`output/db/XS_ERP_V250_Welti/sql/tables/tblCurrency.sql`.

- **Aufbau:** links ein Baum (Währungen, darunter ihre Kursperioden), rechts ein Formular
  mit Text, ISO, Symbol, «Basis Währung», Kurs und «gültig (von..bis)», darunter eine Liste
  mit denselben Spalten.
- **Daten:** eine einzige Tabelle `tblCurrency`. Zeilen mit `intParentID = -1` sind
  Währungen, Zeilen mit `intParentID` = Währungs-Id sind Kursperioden. Beide Arten haben
  dieselben Felder. 40 Zeilen, davon 6 aktiv (CHF, EUR, USD mit je einer Periode).
- **Aktionen:** Neu > Währung, Neu > Kurs, Speichern, Löschen, Aktualisieren. Speichern
  läuft über das generische Speichern des Clients, nicht über eine Prozedur.
- **Löschen** ist ein Soft-Delete (`dbStatus = 'D'`). Abgelöste Kursperioden werden von
  den Anwendern gelöscht und bleiben so als Historie in der Tabelle.
- **Prüfungen:** Kurs mindestens 0.0001 mit vier Nachkommastellen (Validator
  `Currency.Rate`); «von» darf nicht nach «bis» liegen.
- **Vorgaben für neue Zeilen:** Kurs 1.0000, «von» und «bis» = heute.
- **Verwendung des Kurses:** Zehn weitere Masken laden die Währungsliste über dieselbe
  Prozedur mit `@intParentID = -1`. Der Kurs einer Währung ist dabei der Kurs der Periode,
  die am Stichtag gilt (ohne Angabe: heute); ohne gültige Periode 0.

## Umsetzung im Nachbau

| Schicht | Ort | Inhalt |
|---|---|---|
| Domäne | `src/Modules/Helios.Modules.Finance/Helios.Modules.Finance.Domain/Currencies/` | Aggregat `CurrencyDefinition` (Währung) mit Kind-Entität `ExchangeRate` (Kursperiode), Regeln, Kursabfrage `RateOn(Stichtag)` |
| Anwendung | `…/Helios.Modules.Finance.Application/Currencies/` | Abfragen `ListCurrencies`, `GetCurrency`; Befehle `CreateCurrency`, `UpdateCurrency`, `DeleteCurrency`, `AddExchangeRate`, `UpdateExchangeRate`, `DeleteExchangeRate` mit Validierung |
| Datenzugriff | `…/Helios.Modules.Finance.Infrastructure/` | Tabellen `finance.currencies` und `finance.exchange_rates`, Migration `InitialCurrencies`; die Datenbank selbst verhindert überschneidende Kursperioden und doppelte ISO-Codes |
| API | `…/Helios.Modules.Finance.Api/CurrenciesController.cs` | `api/v1/finance/currencies` (Liste, Einzelabruf, Anlegen, Ändern, Löschen) und `…/{id}/rates` für Kursperioden |
| Datenübernahme | `tools/Helios.LegacyImport/` | Übernimmt die exportierten Zeilen aus `tblCurrency` samt gelöschter Historie; wiederholbar, erkennt bereits übernommene Zeilen an der alten Id |
| Oberfläche | `web/src/features/finance/currencies/` | Maske mit Baum, Formular, Liste und Werkzeugleiste |
| Tests | `tests/Helios.Modules.Finance.Tests/Currencies/` | 37 Tests (Regeln, Rechte, Versionskonflikt, Sortierung, Kurs am Stichtag) |

Noch offen: Anmeldung und Rollen (die Entwicklungsumgebung arbeitet mit einem festen
Entwicklungsbenutzer mit allen Rechten), Menü und Navigation, Anzeige der gelöschten
Historie.

### Abgleich mit dem Original

| Original (Context `Currency`) | Nachbau |
|---|---|
| Aktion `Init` / `Refresh`: Liste laden | Laden beim Öffnen, Schaltfläche «Aktualisieren» |
| `AddNew` > Währung | «Neue Währung» |
| `AddNew` > Kurs (unter der gewählten Währung oder neben der gewählten Periode) | «Neuer Kurs»; Vorgaben Kurs 1.0000, «von» und «bis» = heute |
| `Save` (Ctrl+S) | «Speichern» (Ctrl+S); speichert den gewählten Datensatz (A-009) |
| `DeleteRows` | «Löschen» mit Rückfrage; Soft-Delete wie im Original |
| `Closing`: Rückfrage bei ungespeicherten Änderungen | Rückfrage beim Wechsel des Datensatzes, beim Aktualisieren und beim Verlassen der Seite |
| Formular gesperrt, solange keine Zeile gewählt ist | gleich |
| Prüfung «von» ≤ «bis», Kurs ≥ 0.0001 | gleich, zusätzlich die Regeln 3 und 4 unten |

### Geprüft am 11.11.2026

- Die Liste des Nachbaus stimmt mit dem Original überein: Euro 0.9428, Schweizer Franken
  1.0000 (Basis), US Dollar 0.8381, je eine aktive Kursperiode. Übernommen wurden alle
  40 Zeilen (7 Währungen, davon 4 gelöscht; 33 Kursperioden, davon 30 gelöscht).
- 14 Aufrufe der API gegen eine echte PostgreSQL-Datenbank, darunter Rechteprüfung,
  doppelter ISO-Code, überschneidende Periode und veraltete Versionsmarke.
- In der Oberfläche: Auswahl, neuer Kurs, Ablehnung einer überschneidenden Periode mit
  verständlicher Meldung, Speichern, Löschen, Rückfrage bei ungespeicherten Änderungen,
  gleichzeitige Änderung durch einen zweiten Benutzer (Meldung, «Aktuellen Stand laden»).
- Nicht geprüft: Anmeldung, Verhalten mit mehreren Mandanten, Bedienung nur mit Tastatur
  über Ctrl+S hinaus.

### Aufwand (Messwert für die Hochrechnung)

| | Dateien | Zeilen |
|---|---|---|
| Für diese Maske (Domäne, Anwendung, Datenzugriff, API, Tests, Datenübernahme, Oberfläche) | 21 | rund 2'500 |
| Einmalig für alle Masken (Datenzugriff-Grundlage, API-Grundlage, Startprojekt, Gerüst der Oberfläche, Entwicklungsdatenbank) | 13 | rund 800 |

Vom ersten Domänen-Code bis zur geprüften Maske verging rund eine Dreiviertelstunde
Arbeitszeit des Assistenten, einschliesslich der einmaligen Grundlagen. Die Maske gehört
zur Klasse «klein» (56 von 80 Masken). Für mittlere und grosse Masken ist das kein
Massstab: dort bestimmen Fachlogik, Druck und Schnittstellen den Aufwand.

### Zuordnung der Felder

| Original (`tblCurrency`) | Währung | Kursperiode |
|---|---|---|
| `intCurrencyID` | `LegacyId` (neue Id ist eine UUID) | `LegacyId` |
| `intParentID` | – (= -1) | Zugehörigkeit zur Währung |
| `strText` | `Name` | `Label` |
| `strISOCode` | `IsoCode` | – |
| `strCurrencySymbol` | `Symbol` | – |
| `IsBaseCurrency` | `IsBaseCurrency` | – |
| `decRate` | `Rate` | `Rate` |
| `dtmDateFrom`, `dtmDateTo` | `ValidFrom`, `ValidTo` | `ValidFrom`, `ValidTo` |
| `intCompanyID` | Mandant | über die Währung |
| `dbStatus = 'D'` | gelöscht (Zeitpunkt, Benutzer) | gelöscht (Zeitpunkt, Benutzer) |
| `intCreatedBy` … `dtmUpdatedDate` | Audit-Felder | über die Währung |

ISO-Code und Symbol stehen im Original vereinzelt auch auf Kursperioden (eine gelöschte
Zeile). Sie haben dort keine Wirkung und werden bei der Datenübernahme nur protokolliert.

### Regeln

1. Kurs zwischen 0.0001 und 999'999.9999, kaufmännisch auf vier Stellen gerundet.
2. «von» darf nicht nach «bis» liegen; beide Tage gehören zur Gültigkeit.
3. Aktive Kursperioden einer Währung überschneiden sich nicht (Abweichung A-001).
4. Die Bezeichnung einer Währung ist Pflicht (A-002); der ISO-Code ist unter den aktiven
   Währungen eindeutig (A-003).
5. Gelöschte Kursperioden und Währungen bleiben als Historie erhalten. Wird eine Währung
   gelöscht, werden ihre aktiven Kursperioden mitgelöscht.
6. Ohne Angabe erhält eine Kursperiode den ISO-Code der Währung als Bezeichnung.
7. Berechtigungen `finance.currencies.view`, `.edit`, `.delete` werden auf dem Server
   geprüft; Ändern und Löschen verlangen die Versionsmarke der gelesenen Zeile (A-006).

Die Abweichungen stehen in [`../abweichungen-vom-original.md`](../abweichungen-vom-original.md).

## Offene Fragen

Siehe C-003 bis C-005 im Abweichungsregister: Quelle der monatlichen Kursaktualisierung,
Löschen einer verwendeten Währung, mehrere Hauswährungen.
