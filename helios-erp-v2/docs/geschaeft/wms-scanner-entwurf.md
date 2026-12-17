# Entwurf WMS Teil 3 «Scanner-App» (Ablösung `XSLagerApp`) – Bauplan

Stand: 17.12.2026 (gebauter Stand W6 und Nachzug W6b nachgeführt, unten; davor 08.12. und 26.11.2026). Teil 3 der Gliederung `docs/geschaeft/wms-gliederung.md` (`GL` 4.4). Grundlage: Gesamtplan Lager
(`GP`, geht vor: Aufbau des Moduls, Bereich `Wms` nach `GP` 1.2, Eigentum, Ports, Wellen), `_auftrag-bau.md`
(harte Regeln, «Muster für Ports»), `geschaeftskern-vertrag.md` (`V`) und das Register
`docs/abweichungen-vom-original.md` Abschnitt C, verbindlich C-079 (WMS vor der Einführung in Helios, XS:Lager läuft bis
zum Stichtag unverändert, keine Brücke), C-080 (gescannt wird im WMS), C-081 (Kundenlager ganz übernehmen). Ziel des
Auftraggebers: alles in einem System; am Stichtag ersetzt Helios XS:Dispo **und** XS:Lager, beide Datenbanken gehen in
die eine PostgreSQL-Datenbank von Helios. Gebaut wird in den Paketen S1 bis S6 aus Abschnitt 8.

Nur gelesen: Datenbank-Exporte, dekompilierter Code, Analysen, Helios-Code. Keine Datenbank, kein Netzwerk, keine
Netzlaufwerke, nichts gebaut, nichts exportiert. **Zugangsdaten:** Die App lädt beim Anmelden eine
Verbindungszeichenfolge vom Server; deren Inhalt liegt nicht vor (Zugangsdaten vorhanden, nicht geöffnet:
`APP/DataAccess/ConnectionString.cs`, die Dateien unter `/download/`). Die fest codierte Sonder-Personalnummer der
Einstellungsseite wird nicht wiedergegeben (`APP/ViewModels/LoginViewModel.cs:66`). Nicht geöffnet: `config/`,
`src/Helios.Api/appsettings.Development.json`, `output/x/configs/`, `output/sys/**/applications.json`.

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen; [Unbekannt] =
aus dem Material nicht entscheidbar; «nach A27 x» = aus der Analyse übernommen, hier nicht erneut gelesen. Die Regeln
dieses Teils tragen das Präfix **WR-S** (Scanner), damit sie sich von den WR-Nummern der anderen WMS-Teile
unterscheiden; vermutete Fehler **VF-S**, Weggelassenes **W-S**, Berichtigungen **B-S**, Fragen **F-S**.

**Abgleich mit Teil 1 und den Teilen 2, 4, 5 (26.11.2026, verbindlich).** Es gelten die Verträge von
`wms-kern-entwurf.md` 6.6 (Kürzel `WK`), seine Typen (`WmsDirection`, `WmsBookingKind`, `WmsBookingInput`,
`WmsBookingResult`) und seine Rechtezuordnung (`WK` 4.9; die Rechte dieses Teils bleiben). Folgen: (1) `wms_scanner_profiles`
und `ScannerProfile` entfallen; der Standort steht in `wms_user_settings.OrderGroup` von Teil 1 und wird im Reiter
«Scanner-Benutzer» über dessen Befehl `SetWmsUserOrderGroup` gepflegt; «alle Daten» folgt `UnboundedOrderGroups`
(`WK` WR-52), bis F-S7 entschieden ist. (2) Die Übernahme `wms-scanner-profiles` wird zum Bericht `wms-scanner-users`
(schreibt nichts, eigener Exportname, weil `WMS_tblUser.json` von Teil 1 kommt); den Standort übernimmt `wms-clients`.
(3) S3 setzt `IWmsTaskReleaseHook` um. (4) Die Einlagerungsliste zeigt Soll-Zeilen nur, wenn Tracking-Stufen 20 bis 29
vorliegen (`WK` 6.6, `IWmsDeviceOrders.GetLinesAsync`). (5) Den Platzcode zerlegt `WmsLocationCode.TryParse` von Teil 1
(`WK` 4.11); `ScanText.TrySplitLocation` ruft ihn. (6) Wellen nach `GL` 7: S2 in W4 nach der Vorarbeit V-P1 von Teil 4,
S1, S3 bis S6 in W5.

**Nachführung 08.12.2026 (Register C-095; nur Verweise, keine Regel dieses Teils ändert sich).** (a) Die Antworten der
Gruppe A zu diesem Teil sind wie die Annahme entschieden: Web-App (`GL` F-3 = F-S1), nur Android-Geräte beider
Hersteller, kein Windows CE, kein RFID (F-4 = F-S2), Personal-Nr. und 6-stellige PIN nur auf eingerichteten Geräten
(F-5 = F-S3, F-S4), kein Scanner für das Mietmaterial des ERP-Lagers (F-11 = F-S8). (b) Anders als die Annahme
entschieden (`GL` F-14): Kundenartikel werden auch am Desktop in der Maske «Lager» von Hand ein-, um- und ausgebucht
(`WK` 4.12, Paket WH; Oberfläche Teil 2, Paket OA). Der Scanner bleibt der Regelweg; beide Wege rufen denselben
Buchungsdienst `IWmsBookingEngine` (Maske `Origin = 1`, Gerät `Origin = 2`). Für diesen Teil folgt daraus: Eine
Handbuchung «aus Auftrag» nimmt die Etappe an und schliesst die Richtung ab; die Scanliste derselben Etappe und
Richtung verwirft S3 dabei über `IWmsTaskReleaseHook` wie bei `CloseWmsTask` (6.1) – nur nach gelungener Buchung: eine
abgelehnte Handbuchung lässt Sperre, Zeilen und Scanliste unberührt (`WK` 5 «Ablauf einer Handbuchung», Schritt 5d;
Nachbesserung 08.12.2026). Eine Etappe, die ein anderer Benutzer am Gerät angenommen hat, lehnt die Handbuchung ab
(`wms.task.locked`). Eine Umlagerung am Desktop ist ein Schritt
(`WmsBookingKind.Relocate = 8`) und hinterlässt keinen offenen Ausgang (WR-S43 betrifft sie nicht). Die neuen Felder
`WmsBookingInput.RegisterMissingSerials` und `WmsBookingLineInput.Description` haben Vorgaben; die Aufrufe dieses Teils
bleiben, wie sie sind (`WK` 8.6). (c) Wellen (`GL` 7.6): Die Lager-Welle W4 läuft ohne WMS-Pakete; S2 baut in W5, S1 und
S3 bis S6 in W6. Wo dieser Entwurf «W4» bzw. «W5» für seine Pakete nennt, ist W5 bzw. W6 gemeint.

**Nachführung 17.12.2026 (Welle W6 und Nachzug W6b; Register A-153, A-159, A-160, C-097).** Massgeblich für Routen,
Regelcodes und Felder ist der Code; 3, 4, 5, 6.6, 8 und 9 sind nachgeführt. (a) Nach C-097 (nur, was XS:Lager
wirklich nutzt) entfallen ohne Fundstelle im Gerät: `GET drafts/mine` (`ListMyScanDrafts`; die offenen Listen liefert
`GET context`), `PUT drafts/{id}/lines/{lineId}` (`SetScanLineQuantity`; die Menge ändert sich nur über einen
erneuten Scan, WR-S21) und die Anzeige der eigenen offenen Umlagerungs-Ausgänge mit der Route `GET transfers/open-count`
(WR-S43) (A-153). (b) «Hinzufügen» wählt auch den Lagerkunden allein (`SelectScannerItem` mit `Guid? ItemId`, WR-S40).
(c) Neu WR-S29: Fachwahl am Gerät für Mengenartikel in mehreren Fächern (A-159); die Abweisung der Welle W6 «am Gerät
nur aus genau einem Fach, sonst Handbuchung» ist damit ersetzt. (d) Barcode-Regeln mit Versionsmarke (3.3, 8.6; A-160).

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `APP/` | `decompiled_x/XSLagerApp/XSLagerApp/XSLagerApp/` |
| `DROID/` | `decompiled_x/XSLagerApp/XSLagerApp.Android/XSLagerApp/Droid/` |
| `SP/`, `TBL/`, `TRG/` | `output/db/XS_WMS_DATA_Welti/sql/procedures/`, `…/tables/`, `…/triggers/` |
| `WRAW/` | `output/db/XS_WMS_DATA_Welti/raw/` (`index_size_stats.json`, `unique_constraints.json`) |
| `SDCS/` | `decompiled_x/Scanner_XSStockSDcs/XSStockSDcs/XSS2_V250_SD_cs/` |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `COV`, `INV` | `output/analysis/sp_coverage_XS_WMS_DATA_Welti.json`, `output/inventory/XS_WMS_DATA_Welti.json` |
| `EXP` | `scripts/20_export_masterdata.py` |
| `H/` | `helios-erp-v2/` |
| `GL`, `GP`, `LE`, `KE`, `ME`, `Reg.` | `H/docs/geschaeft/wms-gliederung.md`, `warehouse-gesamtplan.md`, `lager-entwurf.md`, `kundenlager-entwurf.md`, `mietkonto-entwurf.md`, `H/docs/abweichungen-vom-original.md` |
| `W/` | `H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.` – danach die Schicht |
| `SA/` | `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.` – danach die Schicht |
| `I/`, `WEB/`, `TW/`, `TSA/`, `IMP/` | `H/src/Helios.Api/Integration/`, `H/web/src/features/`, `H/tests/Helios.Modules.Warehouse.Tests/`, `H/tests/Helios.Modules.SystemAdmin.Tests/`, `H/tools/Helios.LegacyImport/` |

Inhalt: Kurzfassung · 1 Zweck und Abgrenzung · 2 Aufbau des Originals · 3 Datenmodell · 4 Regeln · 5 Abläufe ·
6 Schnittstellen · 7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## Kurzfassung

- Die App `XSLagerApp` (Xamarin.Forms, Version 1.0.0.15) holt beim Anmelden per HTTP-GET eine Verbindungszeichenfolge
  als Textdatei und ruft damit **24 Prozeduren** direkt über `SqlConnection` auf (23 `usp_WMS_SD_*` und
  `SDsp_SYST_Authenticate`); `usp_WMS_SD_ORDE_DeleteOrderStatus` hat keinen Aufrufer [Beobachtet]
  (`APP/DataAccess/WebClient.cs:16-84`; `APP/DataAccess/GetData.cs:19-791`; `COV`). Das kann in Helios nicht
  weiterlaufen: Die Prozeduren gibt es dort nicht, und eine Datenbankverbindung auf dem Handgerät ist ausgeschlossen.
- Ersatz: eine **Web-App für Handscanner** (eigener Einstieg `scanner.html` in der Helios-Oberfläche) über eine
  **gesicherte HTTP-Schnittstelle** des Bereichs `Wms` (`api/v1/warehouse/wms/scanner/…`). Anmeldung mit
  **Personal-Nr. und PIN** auf einem **registrierten Gerät**, als gewöhnliche Helios-Sitzung (Cookie, Rechte,
  Sperre nach Fehlversuchen); heute genügt die Personal-Nr. ohne Passwort (`SP/SDsp_SYST_Authenticate.sql:31-46`).
- **Sechs Funktionen** wie im heutigen Menü: Aufträge (Aus- und Einlagern auf Auftrag mit Annehmen und Sperre),
  Hinzufügen (Seriennummern erfassen), Einlagern, Entsorgen, Umlagern (Ausgang und Eingang), Lagerinformation
  (`APP/AppShell.cs:1084-1118`). Nicht gebaut: Verfügbarkeit, Lagerumstrukturierung, Palette, Vorlagenreste.
- Jede Funktion arbeitet auf einer **Scanliste auf dem Server** (`warehouse.wms_scan_drafts`); jeder Scan wird sofort
  geprüft und gespeichert. Heute leben die freien Listen nur im Speicher der App, der Auftrags-Zwischenstand wird
  erst beim Verlassen der Seite geschrieben (`APP/ViewModels/OrderMoveOutViewModel.cs:505-531`).
- **Barcode-Regeln**: Symbologie, wenn das Gerät sie mitliefert, sonst Muster (Platzcode
  «Lager-Geschoss-Regal-Fach»); die fest codierten Sonderregeln `ima`, `uzh`, `87`, `71` werden **Stammdaten je
  Lagerkunde** (`APP/ViewModels/AddViewModel.cs:297-341`).
- Buchungs- und Auftragsregeln (Bestand, Seriennummer-Zustände, Sperre, Auftragsliste, gelieferte Menge) baut
  **Teil 1**; Teil 3 ruft dessen modulinterne Verträge auf (6.1) und bucht nie selbst.
- Wichtigste Befunde: 20 vermutete Fehler (4.8), darunter vertauschte Parameter beim Druckauftrag jeder
  Scannerbuchung (`SP/usp_WMS_SD_WARE_SaveMoveIn.sql:158` gegen `SP/usp_RPLL_SetQueue.sql:20-26`), Auftrags-Einlagerung
  ohne Annehmen und ohne Prüfung (`APP/ViewModels/OrderViewModel.cs:114-116`, `OrderMoveInViewModel.cs:310`),
  Umformung von Seriennummern in «Hinzufügen» (`AddViewModel.cs:297-327`), Operator-Rangfolge in der Sperre
  (`SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:40-48`).
- Sechs Baupakete S1 bis S6: S2 (Zulieferung im Modul Stammdaten, Anmeldung am Gerät) in W4, die übrigen in W5 (`GL` 7).

---

## 1. Zweck und Abgrenzung

### 1.1 Zweck

Die Lagermitarbeitenden buchen Kundenartikel der Lagerkunden mit dem Handscanner: Aufträge kommissionieren und
einlagern, Seriennummern erfassen, frei ein-, um- und auslagern (entsorgen) und nachsehen, was wo liegt. Teil 3
liefert dafür die Geräteschnittstelle, die Anmeldung am Gerät, die Scanlisten, die Barcode-Erkennung und die
Oberfläche für Zebra- und Datalogic-Handscanner, dazu Verteilung, Versionen und getrennte Test- und
Produktivumgebung.

### 1.2 Umfang

| Gegenstand | In Teil 3 | Beleg Original |
|---|---|---|
| Geräteschnittstelle HTTP (statt 24 Prozeduraufrufen) | ja, Pakete S1, S3, S4 | `APP/DataAccess/GetData.cs:19-791` |
| Anmeldung Personal-Nr. + PIN, Gerät registrieren, Sitzung, Abmelden, PIN ändern | ja, S2 (Zulieferung Stammdaten) | `APP/ViewModels/LoginViewModel.cs:56-120`; `APP/AppShell.cs:40-43` |
| Aufträge: Liste, Annehmen (Sperre), Auslagern, Einlagern, Zwischenstand, Abbrechen, Abschliessen | ja, S3 (Regeln der Sperre und Buchung: Teil 1) | `APP/ViewModels/OrderViewModel.cs`, `OrderMoveOutViewModel.cs`, `OrderMoveInViewModel.cs` |
| Hinzufügen, Einlagern, Entsorgen, Umlagern, Lagerinformation | ja, S4 | `APP/ViewModels/AddViewModel.cs`, `MoveInViewModel.cs`, `MoveOutViewModel.cs`, `TransferOutViewModel.cs`, `TransferInViewModel.cs`, `WarehouseInfoViewModel.cs` |
| Barcode-Regeln als Stammdaten, Scanner-Profile (Standort), offene Scanlisten verwalten, Übernahme | ja, S5 | `AddViewModel.cs:297-341`; `SP/usp_WMS_SD_ORDE_GetOrderList.sql:28-29`, `:83` |
| Oberfläche für Handscanner, Verteilung, Versionen, Umgebungen | ja, S6 | `DROID/Services/ScannerService.cs`; `LoginViewModel.cs:122-145`; `APP/Views/LoginPage.cs:54-69` |

### 1.3 Nicht in Teil 3

- **Buchungs- und Auftragsregeln** (Teil 1, `wms-kern-entwurf.md`): Seriennummern und ihre Zustände (0, 1, 2, 3, 4, 7),
  Bestand und Bewegung über `IStockBookingService`, Bearbeitungsstand und Sperre der Etappe (`wms_tasks`, `WK` 3.9),
  Auftragsliste mit Standort- und Datumsfilter, Fremdartikel-Position, gelieferte Menge, Platzcode-Auflösung über
  die Kürzel, Tracking-Grundstufen 20/30. Teil 3 ruft nur die Verträge aus 6.1.
- **Tracking-Seite** (Teil 5): Sie kommt als weitere Seite in dieselbe App (Einsatzstelle 6.2).
- **Desktop-Masken** (Teil 2), **Kundenportal** (Teil 4).
- **Abgrenzung zum ERP-Lager:** Die Maske «Lager» des ERP bucht von Hand (C-080, `GP` G-3); seit dem Entscheid vom
  08.12.2026 bucht sie auch Kundenartikel von Hand, mit Seriennummern über den Buchungsdienst von Teil 1 (`WK` 4.12). Funktionen für das
  ERP-Artikellager (alte Programme `XSStockSD`, `XSStockSDcs`, Prozeduren `SDsp_*`/`SDsp2_*`) baut Teil 3 nur, wenn
  F-11 (`GL` 5) das verlangt, dann über `IStockBookingService` und `IInventoryCountWriter` (6.4). Fine Art
  (`FAWarehouse`) bleibt ausser Umfang; der RFID-Leser `XSCAEN_Reader` nur nach F-4.

### 1.4 Grundentscheide dieses Entwurfs (technisch)

| Nr. | Entscheid | Begründung |
|---|---|---|
| E-S1 | **Web-App** im Browser des Handgeräts, Scan als Tastatureingabe (Gerätesoftware im «Keyboard-Wedge»-Betrieb), Kamera als Ersatz | vorläufige Annahme zu F-3 (`GL` 5); keine APK-Verteilung, eine Oberfläche für beide Hersteller; Helios hat nur eine Web-Oberfläche (`H/web/package.json`) |
| E-S2 | Anmeldung am Gerät ist eine **gewöhnliche Helios-Sitzung** (Sitzungs-Cookie, `ICurrentUser`, Rechte, Sperre), gebaut als Zulieferung im Modul Stammdaten (Paket S2) | Sitzung, Cookie, Fehlversuch-Sperre und Rechte liegen dort (`SA/Api/SystemAdminApi.cs:76-107`, `SA/Domain/Identity/Session.cs:27-107`); ein zweites Anmeldeverfahren im Lager hätte eigene Rechte und eigenen Schutz |
| E-S3 | **Gerätebindung**: PIN-Anmeldung nur auf einem vom Administrator registrierten Gerät (Gerätegeheimnis im Cookie, nur als Hash gespeichert) | eine 6-stellige PIN allein ist schwach; heute bucht, wer eine Personal-Nr. kennt (nach A27 5) |
| E-S4 | **Scanliste auf dem Server** für alle Funktionen, jeder Scan einzeln gespeichert und geprüft | übersteht Neustart, Netzabbruch, Gerätewechsel; Prüfung je Scan statt stillem Verwerfen beim Buchen (nach A27 Konsequenzen 4, 9) |
| E-S5 | **Abschluss alles oder nichts**: eine Buchung je Abschluss mit Vorgangsschlüssel vom Gerät; Fehler je Zeile | heute verwerfen die Prozeduren ungültige Zeilen still und melden `success` (`SP/usp_WMS_SD_WARE_SaveMoveIn.sql:123-126`, `:418`) |
| E-S6 | Teil 3 ruft Teil 1 nur über **modulinterne Verträge** (ändern verfolgte Entitäten, speichern nicht), nie über `ISender` | `GP` 1.1 (ein Kontext, eine Speicherung je Befehl) |

---

## 2. Aufbau des Originals

### 2.1 Programme und Wege

| Programm | Gerät, Technik | Funktionen | Prozeduren | Stand / Nutzung | Beleg |
|---|---|---|---|---|---|
| **`XSLagerApp`** (Zebra) | Android, Xamarin.Forms, Zebra EMDK | Aufträge, Hinzufügen, Einlagern, Entsorgen, Umlagern, Lagerinformation | 23 `usp_WMS_SD_*` + `SDsp_SYST_Authenticate` (WMS-Datenbank) | Version 1.0.0.15, Build «Debug»; Prozeduren bis 2025-05-02 geändert | `APP/Constants.cs:5`; `DROID/Services/ScannerService.cs:49-78`; nach A27 7, 8 |
| `XSLagerApp` (Datalogic) | Android, Datalogic SDK | wie Zebra (gemeinsamer Kern) | wie Zebra | nur Paketliste, kein Quelltext | nach A27 6.3 |
| `XSStockSD` (2010), `XSStockSDcs` (2015) | Windows-CE-Handgerät, WinForms .NET 3.5 | Einlagern, Auslagerung, Entsorgung, Hilfsmaterial, Umlagerung, Inventar | 15 `SDsp_*`/`usp_WARE_*` der ERP-Datenbank | Aufrufer von `SDsp2_*` unbekannt | `SDCS/frmMain.cs:143-184`; `SDCS/clsBusinessLogic.cs:38-455`; `GL` 1.2 |
| `XSCAEN_Reader` | Psion WorkAbout Pro mit CAEN-RFID | Bibliothek, keine Prozedur | – | unbekannt | `GL` 1.2 |
| `FAWarehouse` | Windows CE | Fine Art | `FAsp_ORDE_*` | ausser Umfang | `GL` 1.2 |

Nutzungsindizien [Beobachtet] (`INV`; nach A27 8): Seriennummer-Journal 80'382 Zeilen, Lagerjournal 29'159,
Löschprotokolle 8'216 (schreiben nur Scannerprozeduren, seit 2023-03), Auftrags-Zwischenstand Auslagern 1'641,
Einlagern 1. [Abgeleitet] Freie Ein- und Auslagerung und Auftrags-Auslagerung sind in Gebrauch, die
Auftrags-Einlagerung kaum.

### 2.2 Start, Anmeldung, Menü, Einstellungen

- **Start**: liest die Server-Adresse aus `url.txt` im App-Ordner, Startseite ist die Anmeldung (`APP/App.cs:23-34`;
  `APP/AppShell.cs:1073`) [Beobachtet].
- **Anmeldung** (`APP/Views/LoginPage.cs`, `APP/ViewModels/LoginViewModel.cs`) [Beobachtet]:

  | Element | Art | Verhalten | Beleg |
  |---|---|---|---|
  | «Personal-Nr.» | Zahlenfeld | nur Ziffern, sonst geschieht nichts | `LoginViewModel.cs:40-54`, `:72-75` |
  | «Test Datenbank» / «Produktiv Datenbank» | Schalter | wählt die zweite Verbindungsdatei; im Test Grundfarbe Koralle | `LoginPage.cs:54-69`; `WebClient.cs:70-73`; `LoginViewModel.cs:105-112` |
  | «Login» | Knopf | lädt die Verbindungszeichenfolge, ruft `SDsp_SYST_Authenticate(@intAbacusID)`; bei Misserfolg ein zweiter Aufruf, dann «Personal-Nr. falsch oder nicht vorhanden.»; Erfolg → Seite «Hinzufügen» | `LoginViewModel.cs:58-62`, `:77-113` |
  | Versionsprüfung | beim Erscheinen | lädt `<Adresse>/download/<Paket>.version.txt`; weicht sie ab: «Neue Version verfügbar, bitte updaten» mit Download und Installation der APK, abwählbar | `LoginViewModel.cs:122-145`; `WebClient.cs:86-103` |
  | Sonder-Personalnummer | fest codiert | öffnet die Einstellungsseite (Version, «Continious Scan», Server-Adresse, «Beenden»); Wert hier nicht wiedergegeben | `LoginViewModel.cs:66-69`; `APP/Views/SettingsPage.cs:35-112` |

- **Prozedur** `SDsp_SYST_Authenticate`: sucht einen nicht gelöschten Benutzer mit `intAbacusID`; liefert Name,
  Firma, Abteilung (`TOP 1` ohne Sortierung über `tblUserCompany`), sonst `-1` «Zugriff verweigert»; kein Passwort,
  keine Rolle (`SP/SDsp_SYST_Authenticate.sql:29-46`, `:73-81`) [Beobachtet].
- **Sitzung**: statische Felder `Constants.intAbacusID`, `DataValues.*`; kein Token, kein Ablauf; «Logout» beendet
  den Prozess (`APP/AppShell.cs:40-43`; `APP/DataAccess/DataValues.cs:5-17`) [Beobachtet].
- **Menü** (Seitenleiste, in dieser Reihenfolge): Aufträge · Hinzufügen · Einlagern · Entsorgen · Umlagern ·
  Lagerinformation · (versteckt: Verfügbarkeit, Lagerumstrukturierung) · Logout (`APP/AppShell.cs:1084-1139`)
  [Beobachtet].

### 2.3 Seiten mit Feldern, Knöpfen und Meldungen

**Aufträge** (`APP/Views/OrderPage.cs`, `APP/ViewModels/OrderViewModel.cs`) [Beobachtet]

| Element | Inhalt / Verhalten | Beleg |
|---|---|---|
| Reiter «Auslagern» / «Einlagern» | je eine Liste aus `usp_WMS_SD_ORDE_GetOrderList(@intAbacusID, @intOrderTyp 1/2)` | `OrderViewModel.cs:163-187`; `GetData.cs:291-319` |
| Zeile | Auftrag «<Auftrags-Nr.>-M<Etappe>», Lagerkunde, Datum `dd.MM.yyyy`, Bemerkung (Titel, Text, Volumen, Anweisung), Marke «In Bearbeitung» bei Status 21 | `GetData.cs:316`; `SP/usp_WMS_SD_ORDE_GetOrderList.sql:49-67` |
| aufklappen | zeigt «Annehmen» (gesperrt, wenn in Bearbeitung) und den Pfeil zu den Positionen | `OrderViewModel.cs:148-161` |
| «Annehmen» | Rückfrage «Möchten Sie den ausgewählten Auftrag wirklich annehmen?»; `SaveOrderStatus 'I'`; Erfolg → Positionsseite, sonst Text der Prozedur | `OrderViewModel.cs:120-146` |
| Pfeil | Positionsseite ohne Annahme (Auslagern: nur Ansicht; Einlagern: **mit** Scanfreigabe, VF-S07) | `OrderViewModel.cs:96-118` |
| nach unten ziehen | aktualisieren | `OrderViewModel.cs:72-94` |

**Auftrag Auslagern** (`APP/Views/OrderMoveOutPage.cs`, `APP/ViewModels/OrderMoveOutViewModel.cs`) [Beobachtet]

| Element | Inhalt / Verhalten | Beleg |
|---|---|---|
| Liste je Artikel | Artikel-Nr., Bezeichnung, Ist/Soll (`{0:F0}`), Lagerorte mit Menge «Fach (Menge)», Farbe grün = Soll erreicht, orange = überbucht oder zusätzlich | `OrderMoveOutViewModel.cs:453-469`; `SP/usp_WMS_SD_ORDE_GetOrderDetailList.sql:116-145`, `:173-191` |
| Scan QR/DataMatrix | `CheckSerialNoInfo` (vier Antworten), dann `GetItemID`; Serienartikel +1, Mengenartikel mit Mengenabfrage «Anzahl:» (höchstens 4 Ziffern) | `OrderMoveOutViewModel.cs:300-451`; `SP/usp_WMS_SD_WARE_CheckSerialNoInfo.sql:31-64` |
| Rückfrage Überbuchen | «Möchten Sie den aktuellen Artikel wirklich überbuchen?» (Serienartikel nur, wenn Ist = Soll; Mengenartikel bei jeder Menge über Soll) | `OrderMoveOutViewModel.cs:340-348`, `:383-391`, `:412-420` |
| Rückfrage Fremdartikel | «Dieser Artikel ist nicht auf der Bestellung enthalten, möchten Sie ihn dennoch hinzufügen?» | `OrderMoveOutViewModel.cs:361-369`, `:436-445` |
| Pfeil / «SN Löschen» | Seriennummern ansehen / alle Seriennummern des Artikels aus dem Zwischenstand löschen | `OrderMoveOutViewModel.cs:164-213` |
| «Auslagern» | «Möchten Sie den aktuellen Auftrag wirklich abschliessen?»; Zwischenstand schreiben, `SaveMoveOutOrder(@IsFinished=1)`; «Auftrag wurde erfolgreich ausgelagert» | `OrderMoveOutViewModel.cs:230-253` |
| «Löschen» | «Möchten Sie den aktuellen Auftrag wirklich abbrechen und alle erfassten Daten löschen?»; Zwischenstand löschen, `SaveOrderStatus 'D'` | `OrderMoveOutViewModel.cs:215-228`, `:272-298` |
| Verlassen der Seite | schreibt alle gescannten Nummern in den Zwischenstand | `OrderMoveOutViewModel.cs:505-531` |

**Auftrag Einlagern** (`APP/Views/OrderMoveInPage.cs`, `APP/ViewModels/OrderMoveInViewModel.cs`) [Beobachtet]:
Liste je Artikel und Fach; Scan QR/DataMatrix ohne Serverprüfung (Ergebnis fest `success`, `:310`); Code 128 setzt
den Lagerplatz (`:376-379`); Symbol «Zwischenspeichern» (Rückfrage «Möchten Sie diese Buchungen wirklich
zwischenspeichern?», nur mit Platz und offener Zeile; Zeilen werden grün mit Fach, `:99-132`); «Einlagern»
(Abschluss, nur mit mindestens einer zwischengespeicherten Zeile, `:185-208`, `:269-272`); «Löschen» (Abbrechen,
`:170-183`, `:220-242`); Zeile löschen (`:134-168`).

**Hinzufügen** (`APP/Views/AddPage.cs`, `APP/ViewModels/AddViewModel.cs`) [Beobachtet]: Felder «Mandant», «Gruppe»,
«Artikel» (je über die Suchliste mit Feld «Suche», `APP/Views/SearchPage.cs:318`), «Seriennummer» (zuletzt
gescannt), «Anzahl»; Kamera-Symbol; Knöpfe «Hinzufügen» (Rückfrage «Möchten Sie die aktuellen Seriennummern wirklich
erfassen?», `:212-244`) und «Löschen» (setzt alles zurück, `:246-255`). Scan nur QR/DataMatrix; Artikelnummer-Erkennung
mit Umformung (2.5); «Artikelnummer ist nicht dem ausgewählten Mandant zugeordnet. Überprüfen sie den Mandant.»
(`:328-341`).

**Einlagern, Entsorgen, Umlagern** (`APP/ViewModels/MoveInViewModel.cs`, `MoveOutViewModel.cs`, `TransferOutViewModel.cs`,
`TransferInViewModel.cs`) [Beobachtet]: Hinweis «Seriennummern scannen», Liste je Artikel (Artikel-Nr., Bezeichnung,
Anzahl; aufgeklappt «B/L/H:», «Farbe:», «Material:», bei Entsorgen und Umlagern-Ausgang das Artikelbild), Zeile
löschen, Knöpfe «Einlagern»/«Entsorgen»/«Auslagern» mit Rückfrage («… wirklich einlagern?», «… Entsorgung wirklich
bestätigen?», «… Auslagerung wirklich bestätigen?») und «Löschen» (Rückfrage «… wirklich löschen?»). Einlagern und
Umlagern-Eingang brauchen einen Platz (Code 128); Meldungen «Artikel bereits an Lager» bzw. «Dieser Artikel ist bereits
ausgelagert» (`MoveInViewModel.cs:163-306`; `MoveOutViewModel.cs:127-195`; `TransferInViewModel.cs:162-297`;
`TransferOutViewModel.cs:115-183`). «Umlagern» ist eine Reiterseite «Auslagern» | «Einlagern»
(`APP/Views/TransferPage.cs:67-80`).

**Lagerinformation** (`APP/ViewModels/WarehouseInfoViewModel.cs:116-149`) [Beobachtet]: «Seriennummer oder
Lagerplatzetikette scannen»; Code 39/QR/DataMatrix → Bild, «Serien-Nr.:», «Artikel-Nr.:», «Artikel:», «B/L/H:»,
«Farbe:», «Material:», «Lagerort:»; Code 128 → Artikel im Fach mit Bild, Anzahl «{0}x» und Seriennummern; Tipp auf
einen Artikel → Artikeldetail; «Seriennummer wurde noch nicht erfasst».

### 2.4 Datenfluss heute

```
Handscanner ──HTTP GET (ohne Anmeldung)──► <Adresse>/download/connectstring…txt   (Zugangsdaten vorhanden)
     │
     └─SqlConnection je Aufruf──► XS_WMS_DATA_Welti: usp_WMS_SD_* (Rückgabe 'success' oder Text)
                                      │ schreibt tblItemSerialNo, …Journal, tblWarehouseDetail/-Journal/-Mapping,
                                      │ tblOrderDetail, tblOrderTask, xst_trtWMSOrderTask(+MoveIn), Löschprotokolle,
                                      │ xst_PrintServiceQueue («Lager\Smart Device Journal»)
                                      └─Trigger utr_ORDE_UpdOrderTask/-Detail ──► XS_ERP_V250_Welti (Status 21/25)
```

Belege: `APP/DataAccess/WebClient.cs:16-84` (Verbindung, je Aufruf neu, Ausnahmen → `null`); `SP/usp_RPLL_SetQueue.sql:38-53`;
`TRG/utr_ORDE_UpdOrderTask.sql:110` (nur `intStatus`, nicht die Sperre `intStatusTransfer`); `GL` 3.2 Weg 7
[Beobachtet]. Keine Transaktion in der App; serverseitig nur in `SaveRelocateIn`/`SaveRelocateOut` (nach A27 4).

### 2.5 Barcodes und Scanner

| Symbologie | Bedeutung | Seiten | Beleg |
|---|---|---|---|
| Code 128 | Lagerplatz «Lager-Geschoss-Regal-Fach», `Split('-', 4)`, Auflösung über `strAbbr` der vier Ebenen | Einlagern, Umlagern-Eingang, Auftrag Einlagern, Lagerinformation | `MoveInViewModel.cs:189-191`, `:300-303`; `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:135-147` |
| QR, DataMatrix | Seriennummer bzw. Mengen-Code (Mengenartikel haben ebenfalls einen Code in `tblItemSerialNo`, Menge `Code$Menge`) | alle Buchungsseiten | `SP/usp_WMS_SD_ORDE_SaveTrtOrderTask.sql:74-97`; nach A27 3.2 |
| QR, DataMatrix mit `ima`/`uzh` oder letztem Teil `87…`/`71…` | Artikelnummer (nur «Hinzufügen», nach Umformung) | Hinzufügen | `AddViewModel.cs:297-341` |
| `ima`/`uzh` im Text | wird auf Buchungsseiten und in der Lagerinformation verworfen | alle ausser Hinzufügen | `MoveInViewModel.cs:224`; `OrderMoveOutViewModel.cs:311-318`; `WarehouseInfoViewModel.cs:126-129` |
| Code 39 | Seriennummer | nur Lagerinformation | `WarehouseInfoViewModel.cs:124` |

**Umformung in «Hinzufügen»** [Beobachtet] (`AddViewModel.cs:297-327`): Hat der Code mit `_` oder `-` mehr als zwei
Teile, wird er zu «<zweiter Teil>-<erste zwei Zeichen des letzten Teils>» (Trenner: `_`, falls vorhanden; die Teile
aber nach `-`, wenn beides vorkommt). Danach gilt er als Artikelnummer, wenn ein Lagerkunde gewählt ist und der
**umgeformte** Code `ima` oder `uzh` enthält oder der letzte Teil des **ursprünglichen** Codes mit `87` oder `71`
beginnt (`:328`); sonst als Seriennummer. Welche Etiketten welcher Lagerkunden das abbildet, ist [Unbekannt]
(A27 O5).

**Zebra** (`DROID/Services/ScannerService.cs`) [Beobachtet]: EMDK, Typen `CODE128`, `CODE39`, `QRCODE`, `DATAMATRIX`
werden umbenannt und mit dem Text an die Seite gemeldet (`:129-159`); Code 39 und Code 128 ausdrücklich ein,
Dauerlesen, gleiches Symbol 1 s gesperrt (`:198-219`); «Continious Scan» schaltet auf «PressAndSustain»
(`:221-251`). **Datalogic**: nur Paketliste (nach A27 6.3). **Kamera** (ZXing): setzt das Format nur für Code 39 und
Code 128 (`APP/ViewModels/ScannerViewModel.cs:33-46`).

### 2.6 Version, Update, Umgebungen

Versionsnummer im Code (`APP/Constants.cs:5`), Prüfung und APK-Download ohne Prüfsumme beim Anmelden
(`LoginViewModel.cs:122-145`; `DROID/Services/FileOpener.cs:15-53`), je Hersteller ein Paket und eine
Versionsdatei, Test/Produktiv über einen Schalter auf der Anmeldeseite mit zweiter Verbindungsdatei
(`APP/Constants.cs:9-11`; `WebClient.cs:69-73`) [Beobachtet].

### 2.7 Die 24 Aufrufe und ihr Ersatz

| Aufruf (`GetData`-Zeile) | Prozedur | Ersatz in Helios (Route unter `api/v1/warehouse/wms/scanner/`, Paket) | Regel/Logik bei |
|---|---|---|---|
| `Login` (780) | `SDsp_SYST_Authenticate` | `POST api/v1/auth/device/login` (S2) | S2 |
| `GetItemDetail` (19) | `usp_WMS_SD_WARE_GetClientGroupItem` (Typ 0-3) | `GET clients`, `GET clients/{id}/groups`, `GET groups/{id}/items` (S4); Typ 3 in `POST drafts/{id}/scans` | Teil 1 (`IWmsDeviceCatalog`) |
| `SaveItemSerialNumber` (107) | `…SaveItemSerialNumber` | `POST drafts/{id}/complete` der Funktion «Hinzufügen» (S1/S4) | Teil 1 (`IWmsSerialRegistry`) |
| `GetMoveInInfo` (238, Flag 0 und 2) | `…GetMoveInInfo` | `POST drafts/{id}/scans` (S1/S4) | Teil 1 (`IWmsScanLookup`) |
| `SaveMoveIn` (138) | `…SaveMoveIn` | `POST drafts/{id}/complete` «Einlagern» | Teil 1 (`IWmsBookingService`) |
| `GetMoveOutInfo` (216), `GetItemPicture` (265) | `…GetMoveOutInfo`, `…GetItemPicture` | `POST drafts/{id}/scans`, `GET items/{itemId}/picture` (S4) | Teil 1 |
| `SaveMoveOut` (592) | `…SaveMoveOut` | `POST drafts/{id}/complete` «Entsorgen» | Teil 1 |
| `SaveTransferOut` (675), `SaveTransferIn` (624) | `…SaveRelocateOut`, `…SaveRelocateIn` | `POST drafts/{id}/complete` «Umlagern Ausgang/Eingang» | Teil 1 |
| `GetOrders` (291) | `usp_WMS_SD_ORDE_GetOrderList` | `GET orders?direction=issue` bzw. `=receipt` (S3) | Teil 1 (`IWmsDeviceOrders`) |
| `SaveOrderStatus` (561) | `…SaveOrderStatus` (`I`/`D`) | `POST orders/{taskId}/accept`, `POST orders/{taskId}/release` (S3) | Teil 1 |
| `GetOrderMoveOutDetail` (321), `GetOrderMoveInDetail` (356) | `…GetOrderDetailList`, `…GetOrderDetailListMoveIn` | `GET orders/{taskId}/lines?direction=` und `ScanDraftDto` (S3) | Teil 1 |
| `CheckSerialNo` (759), `GetOrderItem` (395) | `…CheckSerialNoInfo`, `…GetItemID` | `POST drafts/{id}/scans` (S3) | Teil 1 |
| `SaveMoveOutOrderTemp` (412), `SaveMoveInOrderTemp` (448) | `…SaveTrtOrderTask`, `…SaveTrtOrderTaskMoveIn` | entfällt als eigener Aufruf: jeder Scan wird gespeichert (`wms_scan_drafts`, S1) | Teil 3 |
| `SaveMoveOutOrderDefinitive` (509), `SaveMoveInOrderDefinitive` (535) | `…SaveMoveOutOrder`, `…SaveMoveInOrder` | `POST drafts/{id}/complete` «Auftrag» (S1/S3) | Teil 1 |
| `GetItemInfo` (189), `GetBinInfo` (706) | `…GetItemInfo`, `…GetBinInfo` | `GET info?code=&symbology=`, `GET items/{itemId}` (S4) | Teil 1 |
| `GetWarehouseDetail` (54), `SaveNewHolm` (81) | `…GetWarehouseFloorRackBin`, `…SaveWarehouseFloorRackBin` | **nicht gebaut** (versteckte Seite, W-S05) | – |

---

## 3. Datenmodell für Helios

### 3.1 Zielort und Eigentum

Modul `Helios.Modules.Warehouse`, Schema `warehouse`, `WarehouseDbContext`, Bereich `Wms` nach `GP` 1.2, Unterordner
`Wms/Devices` je Schicht (`GL` 4.1). Namensräume `Helios.Modules.Warehouse.<Schicht>.Wms.Devices[.<Teil>]`. Rechte
`warehouse.wms.scanner…`, Routen `api/v1/warehouse/wms/scanner/…`. Die Anmeldung am Gerät liegt im Modul Stammdaten,
Schema `system_admin` (`SA/Infrastructure/Persistence/SystemAdminDbContext.cs:8-17`).

| Tabelle | Aggregat / Entität | legt an | schreibt | liest |
|---|---|---|---|---|
| `warehouse.wms_scan_drafts`, `wms_scan_draft_lines` | `ScanDraft` mit `ScanDraftLine` | S1 | S1 (Scan, Menge, Löschen, Abschluss), S3 (Annehmen, Zwischenspeichern), S5 (verwerfen durch Verwaltung) | S1, S3, S4, S5 |
| `warehouse.wms_barcode_rules` | `BarcodeRule` | S1 | S5 (Maske, Übernahme) | S1 (Erkennung) |
| (`wms_scanner_profiles` entfällt) | – | – | – | Standort in `wms_user_settings` von Teil 1 (`WK` 3.12; Abgleich 26.11.2026) |
| `system_admin.sign_in_devices` | `SignInDevice` | S2 | S2 | S2 |
| `system_admin.users` (neue Spalten PIN) | `User` (gebaut) | S2 (benannt) | S2 | S2 |
| `system_admin.sessions.device_id` | `Session` (gebaut) | S2 (benannt) | S2 | S2 |

Kein Paket von Teil 3 schreibt Tabellen von Teil 1, `LE`, `KE` oder `ME`; Buchungen nur über Teil 1 (E-S6).

### 3.2 Scanliste `ScanDraft` (ersetzt `xst_trtWMSOrderTask`, `xst_trtWMSOrderTaskMoveIn`)

Heute zwei Zwischenstand-Tabellen nur für Aufträge (`TBL/xst_trtWMSOrderTask.sql:6-22`,
`TBL/xst_trtWMSOrderTaskMoveIn.sql:6-24`): Etappe, Seriennummer als Text und Id, Artikel, Fach, Menge
`decimal(10,2)`, `IsDone`, Anlage-Nr.; Einlagern mit den vier Platzteilen als Text [Beobachtet].

`wms_scan_drafts` (Kopf):

| Spalte | Typ | Pflicht | Bedeutung / Quelle |
|---|---|---|---|
| `id` | `uuid` | ja | |
| `tenant_id` | `uuid` | ja | Mandant der Firma |
| `user_id` | `uuid` | ja | Benutzer der Sitzung (heute `intAbacusID`, `SP/usp_WMS_SD_ORDE_SaveTrtOrderTask.sql:46`) |
| `function` | `smallint` | ja | `ScanFunction` 1 Hinzufügen, 2 Einlagern, 3 Entsorgen, 4 Umlagern Ausgang, 5 Umlagern Eingang, 6 Auftrag Auslagern, 7 Auftrag Einlagern (11-16 frei für F-11) |
| `order_id`, `task_id` | `uuid` | bei 6, 7 | Helios-Auftrag und -Etappe (Lagerauftrag = Helios-Auftrag, `GL` 3.3) |
| `client_id`, `item_id` | `uuid` | bei 1 | gewählter Lagerkunde und Artikel («Mandant», «Artikel») |
| `target_location_id`, `target_code` | `uuid`, `varchar(100)` | nein | zuletzt gescannter Platz (Einlagern, Umlagern Eingang, Auftrag Einlagern) |
| `created_at`, `updated_at`, Prüfspalten | | ja | `IAuditable` |
| `xmin` | | | Versionsmarke |

`wms_scan_draft_lines`:

| Spalte | Typ | Pflicht | Bedeutung |
|---|---|---|---|
| `id`, `draft_id` | `uuid` | ja | |
| `line_number` | `int` | ja | Reihenfolge der Scans |
| `scan_id` | `uuid` | ja | Kennung des Scans vom Gerät (WR-S23) |
| `code` | `varchar(200)` | ja | gescannter Code nach WR-S10 |
| `serial_id` | `uuid` | nein | Seriennummer bzw. Mengen-Code von Teil 1; leer bei «Hinzufügen» (neu) |
| `item_id` | `uuid` | ja | Artikel |
| `is_serial` | `bool` | ja | Serienartikel (Menge 1) oder Mengenartikel |
| `quantity` | `numeric(12,2)` | ja | 1 bei Serienartikeln; Mengenartikel 1 bis 9'999 (WR-S22) |
| `is_foreign` | `bool` | ja | Fremdartikel bestätigt (WR-S34) |
| `overbooking_confirmed` | `bool` | ja | Überbuchen bestätigt (WR-S33) |
| `target_location_id`, `target_code`, `batch_number` | `uuid`, `varchar(100)`, `int` | nein | Auftrag Einlagern: Fach und Nummer des Zwischenspeicherns (WR-S37) |
| `source_location_id`, `source_code` | `uuid`, `varchar(100)` | nein | Quellfach eines Mengenartikels (WR-S29: Auftrag Auslagern, Entsorgen, Umlagern Ausgang); `source_code` leer = ohne Quelle, ein Pfad ohne Platzcode wird vorne gekürzt («…» und Ende, A-159) |
| `scanned_at` | `timestamptz` | ja | |

Indizes: eindeutig `(draft_id, scan_id)`; eindeutig `(draft_id, code)` für Serienartikel (gefiltert `is_serial`;
WR-S21); ein Mengen-Code hat je Quellfach eine eigene Zeile (WR-S29, ohne eigenen Index); eindeutig
`(tenant_id, user_id, function)` gefiltert `task_id IS NULL` (eine offene Liste je Benutzer und freie Funktion);
eindeutig `(tenant_id, task_id, function)` gefiltert `task_id IS NOT NULL` (eine Liste je Etappe und
Richtung). Gelöscht wird hart (die Liste ist Arbeitsstand, kein Beleg; der Beleg ist die Buchung von Teil 1).

### 3.3 Barcode-Regeln `BarcodeRule` (ersetzt die fest codierten Kennungen)

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id`, `tenant_id` | `uuid` | |
| `client_id` | `uuid` | Lagerkunde (Teil 1 `wms_clients`); leer = gilt für alle |
| `sort_order` | `int` | Prüfreihenfolge |
| `match_kind` | `smallint` | 1 «enthält» (ohne Gross-/Kleinschreibung), 2 «letzter Teil beginnt mit» |
| `pattern` | `varchar(50)` | z. B. `ima`, `uzh`, `87`, `71` |
| `transform` | `smallint` | 0 keine, 1 «zweiter Teil + '-' + erste zwei Zeichen des letzten Teils» (bei drei und mehr Teilen) |
| `is_active` | `bool` | |
| `note` | `varchar(200)` | Beschreibung, z. B. Etikettentyp |
| `is_deleted`, Prüfspalten, `xmin` | | Löschen weich; `xmin` ist die Versionsmarke: Ändern und Löschen nennen sie, eine veraltete oder fehlende Marke gibt 409 `wms.scanner.barcode_rule_changed` (A-160, 8.6) |

Die Übernahme legt die vier heutigen Regeln für alle Lagerkunden an, mit Umformung 1 (bildet `AddViewModel.cs:297-328`
genau ab; 7.2). Die Symbologie-Zuordnung (Code 128 = Platz, QR/DataMatrix = Code, Code 39 = Seriennummer in der
Lagerinformation) ist eine feste Regel im Code (WR-S11), keine Tabelle.

### 3.4 Scanner-Profil `ScannerProfile` (ersetzt `tblUser.strOccupation` als Standort)

**Abgleich 26.11.2026: entfällt als eigene Tabelle.** Der Standort ist `WmsUserSetting.OrderGroup` von Teil 1 (`WK` 3.12),
übernommen mit `wms-clients`, gepflegt im Reiter «Scanner-Benutzer» (S5) über `SetWmsUserOrderGroup`; «alle Daten» über
`UnboundedOrderGroups` (`WK` WR-52). Die folgende Beschreibung bleibt nur als Befund.

Heute filtert die Auftragsliste nach `tblUser.strOccupation` des Benutzers gegen den Ort des Lagerkunden; der Wert
`IET` hebt die Datumsgrenze auf (`SP/usp_WMS_SD_ORDE_GetOrderList.sql:28-29`, `:45-47`, `:83`) [Beobachtet]. In der
ERP-Übernahme ist dieses Feld die «Kaderstufe» (`IMP/IdentityImporter.cs:53`, `:2170`).

| Spalte | Typ | Bedeutung |
|---|---|---|
| `tenant_id`, `user_id` | `uuid` | Schlüssel; Helios-Benutzer |
| `site_key` | `varchar(100)` | Standort wie heute (Vergleich mit dem Standort des Lagerkunden in Teil 1) |
| `all_dates` | `bool` | Auftragsliste ohne Datumsgrenze (ersetzt den Sonderwert `IET`) |
| `legacy_user_id`, `legacy_personnel_number` | `int` | `tblUser.intUserID`, `intAbacusID` (Übernahme) |

Ohne Profil zeigt die Auftragsliste nur die eigenen angenommenen Etappen und meldet «Kein Standort hinterlegt»
[Abgeleitet: heute leerer Standort = Vergleich mit Leertext, `:29`].

### 3.5 Zulieferung Stammdaten: Anmeldung am Gerät (Paket S2)

| Ort | Neu | Bemerkung |
|---|---|---|
| `system_admin.sign_in_devices` | `id`, `tenant_id`, `name` (100), `model` (100), `serial_number` (100), `note` (200), `secret_hash` (64, SHA-256), `enrollment_code_hash` (64), `enrollment_expires_at`, `enrolled_at`, `is_blocked`, `blocked_at`, `last_seen_at`, `last_user_id`, Prüfspalten | eindeutig `secret_hash`, `enrollment_code_hash` (gefiltert, nicht leer) |
| `system_admin.users` | `device_pin_hash` (wie `password_hash`), `device_pin_set_at`, `device_pin_must_change` | PIN als Einweg-Hash (Verfahren wie A-010) |
| `system_admin.sessions` | `device_id` (nullable) + Index | Gerätesitzung: eigene Untätigkeitsgrenze, endet beim Sperren des Geräts |

Gerätegeheimnis und Einmalcode werden nur als Hash gespeichert, wie das Sitzungs-Token
(`SA/Domain/Identity/Session.cs:22-24`).

### 3.6 Was aus Lager, Kundenlager, Mietkonto und Teil 1 wiederverwendet wird

| Gegenstand | Herkunft | Verwendung in Teil 3 |
|---|---|---|
| Lagerorte, Kürzel, Platzcode | `LE` 3.1 (LK), Kürzel als Zulieferung von Teil 1 (`GL` 4.2) | nur über `IWmsScanLookup.ResolveLocationCodeAsync` (Teil 1) |
| Bestand, Bewegung, `IStockBookingService` (`StockMovementOrigin.Scanner = 2`, `SkipScopeCheck` für Scanner) | `LE` 8.3 (LK, LB) | nur über Teil 1; direkt erst nach F-11 (6.4) |
| `IInventoryCountWriter`, `InventoryCountOrigin.Scanner` | `LE` 6.6, 8.3 (LN) | nur nach F-11 |
| `IWarehouseNames.GetUsersAsync` (`WarehouseUserName` mit Abacus-Nr.) | `GP` 3.1 (LK) | Namen in der Profil- und Listenverwaltung (S5) |
| Lagerbuchungs-Beleg `BuildBookingReceipt(Guid BookingId)` | `LE` 8.4 «L6» (LD) | Beleg einer Scannerbuchung auf Abruf (statt Druckwarteschlange, VF-S13) |
| Kundengüter, Belegung | `KE` | nichts (Kundengüter werden nicht gescannt; kein Beleg im Original) |
| Mietkonto, `IRentSerialNumbers` | `ME` 8.4 | nichts (Teil 1 bedient den Port) |
| Seriennummern, Zustände, Kundenartikel, Bilder, Bearbeitungsstand und Sperre | Teil 1 | über die Verträge 6.1 |

### 3.7 Zustände dieses Teils

- **Scanliste:** offen → (Abschluss) gebucht und gelöscht; oder verworfen. Bei Aufträgen besteht sie nur, solange die
  Etappe vom Benutzer angenommen ist (Sperre bei Teil 1).
- **Zeile beim Auftrag** (Farbe wie heute): offen (weiss), erfüllt Ist = Soll (grün), überbucht oder Fremdartikel
  (orange), Auftrag Einlagern: zwischengespeichert (grün mit Fach) (`OrderMoveOutViewModel.cs:340-357`,
  `OrderMoveInViewModel.cs:121-127`).
- **Antwort auf einen Scan** (`ScanVerdict`): aufgenommen, Menge nötig, Rückfrage nötig (Überbuchen, Fremdartikel;
  «Aus welchem Fach?» als Rückfrage ohne Art der Bestätigung mit Regel `wms.scanner.source_choice` und den Fächern,
  WR-S29), Platz gesetzt, Artikel gewählt, schon in der Liste, abgewiesen (mit Regelcode).
- **Gerät:** angelegt (Einmalcode offen) → eingerichtet → gesperrt ↔ entsperrt.

---

## 4. Regeln

### 4.1 Anmeldung, Gerät, Sitzung, Rechte

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S01 | Anmeldung am Gerät mit Personal-Nr. (`User.AbacusNumber`) und PIN. Es muss genau ein nicht gelöschter, nicht gesperrter Benutzer mit dieser Nummer und einer Zuordnung zur Firma des Geräts bestehen; sonst und bei falscher PIN dieselbe Meldung «Personal-Nr. oder PIN falsch.» (verrät nicht, ob es die Nummer gibt). Heute: Nummer genügt, `TOP 1` ohne Sortierung | `SP/SDsp_SYST_Authenticate.sql:31-46`; `LoginViewModel.cs:72-96`; `SA/Domain/Identity/User.cs:131` | [Beobachtet]/neu |
| WR-S02 | PIN: genau 6 Ziffern (Einstellung), nicht alle gleich, nicht auf- oder absteigend, nicht die Personal-Nr. Ein Administrator setzt eine Start-PIN (nie für das eigene Konto); sie gilt 7 Tage und muss bei der ersten Anmeldung am Gerät geändert werden. Gespeichert nur als Einweg-Hash | analog A-010, A-017 | neu |
| WR-S03 | Fehlversuche zählen gemeinsam mit denen des Passworts: nach 5 in Folge 15 Minuten gesperrt; je Absender-Adresse 10 Versuche pro Minute (`sign-in`) | A-011; `SA/Api/SystemAdminApi.cs:87-107`; `User.cs:326` | gebaut, wiederverwendet |
| WR-S04 | PIN-Anmeldung nur auf einem eingerichteten, nicht gesperrten Gerät (Gerätegeheimnis im Cookie `__Host-helios_device`, HttpOnly, Secure, SameSite=Strict, 400 Tage, bei jeder Anmeldung verlängert). Einrichten: Administrator legt das Gerät an und erzeugt einen Einmalcode (8 Zeichen, 15 Minuten, einmal gültig); am Gerät eingegeben, setzt der Server das Cookie. Einstellung `RequireRegisteredDevice` (Vorgabe `true`, F-S4). Heute ist die Verbindungszeichenfolge ohne Anmeldung abrufbar | `WebClient.cs:64-84` | neu |
| WR-S05 | Gerätesitzung = gewöhnliche Helios-Sitzung mit `DeviceId`: endet nach 60 Minuten ohne Aktivität, spätestens nach 12 Stunden, beim Abmelden, beim Sperren des Benutzers oder des Geräts, bei neuer PIN. Heute kein Ende, «Logout» beendet nur den Prozess | `APP/AppShell.cs:40-43`; A-016 | neu |
| WR-S06 | Anmelden am Gerät verlangt das Recht `warehouse.wms.scanner.view` (Einstellung `DeviceSignInPermission`); jede Anfrage prüft die Rechte neu (A-013): `.view` Lagerinformation und Auftragsliste, `.edit` Aufträge annehmen und buchen, Hinzufügen, Einlagern, Umlagern, `.delete` Entsorgen. Heute keine Rechte | nach A27 5; `SA/Application/Navigation/MenuCatalog.cs:128-160` | neu |
| WR-S07 | Eine Sonder-Personalnummer und eine Einstellungsseite am Gerät gibt es nicht; die Adresse kommt aus der Geräteverwaltung bzw. dem Lesezeichen | `LoginViewModel.cs:66-69`; `SettingsPage.cs:55-112` | entfällt (W-S01) |

### 4.2 Scan-Erkennung und Barcode-Regeln

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S10 | Ein Scan wird vor jeder Prüfung bereinigt: Zeilenumbrüche und Steuerzeichen entfernt, Leerzeichen am Rand entfernt; in «Hinzufügen» alle Leerzeichen (wie heute). Höchstens 200 Zeichen | `MoveInViewModel.cs:223`; `AddViewModel.cs:222`, `:291` | [Beobachtet] |
| WR-S11 | **Symbologie oder Muster.** Liefert das Gerät eine AIM-Kennung (`]C…` Code 128, `]A…` Code 39, `]Q…` QR, `]d…` DataMatrix), wird sie abgetrennt und gilt: Code 128 = Lagerplatz; QR/DataMatrix = Code; Code 39 = Seriennummer nur in der Lagerinformation. Ohne Kennung entscheidet das Muster: Text mit mindestens vier `-`-Teilen, der über die Kürzel auf ein Fach auflöst, ist ein Lagerplatz (Fach darf `-` enthalten); sonst ein Code | `MoveInViewModel.cs:226`, `:300-303`; `WarehouseInfoViewModel.cs:124`, `:143-147`; `DROID/Services/ScannerService.cs:141-155` | [Beobachtet]/[Abgeleitet] |
| WR-S12 | **Artikelnummer-Regeln** (`wms_barcode_rules`) gelten in «Hinzufügen» für den gewählten Lagerkunden (eigene und allgemeine Regeln, nach `sort_order`): Umformung nach `transform` nur, wenn der Code drei oder mehr Teile hat (Trenner `_`, falls vorhanden, sonst `-`); «enthält» prüft den umgeformten Code, «letzter Teil beginnt mit» den ursprünglichen. Trifft eine Regel, wird der (umgeformte) Code als Artikelnummer beim Lagerkunden gesucht; kein Treffer → «Artikelnummer ist nicht dem ausgewählten Lagerkunden zugeordnet.» | `AddViewModel.cs:297-341`; `SP/usp_WMS_SD_WARE_GetClientGroupItem.sql:56-65` | [Beobachtet], Daten statt Code |
| WR-S13 | Auf Buchungsseiten geht eine **bekannte** Seriennummer bzw. ein bekannter Mengen-Code vor; ein **unbekannter** Code, der eine Artikelnummer-Regel trifft, wird mit «Artikelnummer, bitte Seriennummer scannen» abgewiesen. Heute werden Codes mit `ima`/`uzh` still verworfen, auch bekannte | `MoveInViewModel.cs:224`; `OrderMoveOutViewModel.cs:311-319`; `TransferOutViewModel.cs:158` | B-S06 |
| WR-S14 | Die Umformung gilt nur für Artikelnummern, nie für Seriennummern: In «Hinzufügen» wird ein Code, der keine Regel trifft, unverändert als Seriennummer aufgenommen | `AddViewModel.cs:297-327` (heute vor der Unterscheidung) | B-S05 (VF-S05) |
| WR-S15 | Ein Lagerplatz muss genau ein Fach treffen, sonst «Lagerplatz unbekannt» und die Liste bleibt; ein Code, der ein Lagerplatz ist, wird in «Hinzufügen» nicht als Seriennummer angenommen («Lagerplatz, keine Seriennummer») | `MoveInViewModel.cs:189-191`; `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:135-147` | B-S04 (VF-S06) |
| WR-S16 | Kamera als Ersatz (Knopf am Scanfeld, alle Scanseiten): erkannt werden QR, DataMatrix, Code 128, Code 39, jeweils mit Symbologie | `ScannerViewModel.cs:33-46` (heute QR/DataMatrix ohne Format) | B-S07 (VF-S04) |

### 4.3 Scanliste und Abschluss

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S20 | Jede Funktion arbeitet auf einer Scanliste auf dem Server; jeder Scan, jede Mengenänderung und jedes Löschen wird sofort gespeichert. Eine offene Liste je Benutzer und freier Funktion, je Etappe und Richtung bei Aufträgen; beim Öffnen der Seite wird sie fortgesetzt («Offene Liste vom <Datum>») | `OrderMoveOutViewModel.cs:505-531`; `GetData.cs:339-347`; nach A27 4 | B-S01 |
| WR-S21 | Dieselbe Seriennummer steht höchstens einmal in einer Liste (zweiter Scan: «bereits erfasst», ohne Fehlerton). Ein Mengen-Code darf mehrfach gescannt werden: dann Mengenabfrage mit der bisherigen Menge als Vorschlag; die neue Menge ersetzt die bisherige (mit Quellfach je Fach, WR-S29). Die Menge ändert sich nur über einen erneuten Scan; einen eigenen Befehl dafür gibt es nicht (`PUT drafts/{id}/lines/{lineId}` entfällt, C-097, A-153) | `MoveInViewModel.cs:249`, `:271-278`; `AddViewModel.cs:343`; `ChangeAmountCommand` in keiner Seite gebunden (`OrderMoveOutViewModel.cs:132-141`, `MoveInViewModel.cs:125-135`) | [Beobachtet] |
| WR-S22 | Menge bei Mengenartikeln: ganze Zahl 1 bis 9'999 (Eingabe höchstens 4 Ziffern), Abbrechen behält die bisherige Menge | `OrderMoveInViewModel.cs:257-267`; `SP/usp_WMS_SD_ORDE_SaveTrtOrderTask.sql:70` (`iCount int`) | [Beobachtet] |
| WR-S23 | Jeder Scan trägt eine Kennung (`ScanId`, vom Gerät erzeugt); kommt derselbe Scan zweimal an (Wiederholung nach Netzfehler), ändert der zweite nichts und liefert dieselbe Antwort | neu (nach A27 Konsequenz 3) | neu |
| WR-S24 | Jeder Scan wird sofort geprüft; die Meldung nennt die Ursache einzeln: «Code unbekannt», «bereits an Lager (Fach …)», «bereits ausgelagert», «entsorgt», «in Umlagerung», «nicht in Umlagerung», «gehört einem anderen Lagerkunden», «nicht an Lager». Die Zustandsregeln je Funktion liefert Teil 1 (`IWmsScanLookup`) | `SP/usp_WMS_SD_WARE_GetMoveInInfo.sql:26-56`, `:69-80`; `…GetMoveOutInfo.sql:27-44`; `…CheckSerialNoInfo.sql:46-64` | B-S02 |
| WR-S25 | Der zuletzt gescannte Lagerplatz gilt für die ganze Liste (Einlagern, Umlagern Eingang); «Einlagern» ist erst mit Platz und mindestens einer Zeile möglich | `MoveInViewModel.cs:212-215`, `:300-303` | [Beobachtet] |
| WR-S26 | Löschen: eine Zeile (Seriennummer) oder alle Zeilen eines Artikels; «Löschen» der ganzen Liste mit Rückfrage | `MoveInViewModel.cs:163-178`; `OrderMoveOutViewModel.cs:170-213` (heute nur ganzer Artikel) | B-S09 |
| WR-S27 | **Abschluss**: Rückfrage wie heute; eine Buchung je Abschluss mit Vorgangsschlüssel (`BookingId`) vom Gerät; Teil 1 bucht alles oder nichts. Wiederholung mit demselben Schlüssel liefert das Ergebnis der ersten Buchung. Abgewiesene Zeilen kommen mit Regel und Text zurück, die Liste bleibt; nach Erfolg wird sie gelöscht | heute: `success` trotz verworfener Zeilen, `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:123-126`, `:418`; nur Umlagern mit Transaktion | B-S03 |
| WR-S28 | Je Liste höchstens 2'000 Zeilen (Einstellung); ein Scan darüber wird abgewiesen | neu | neu |
| WR-S29 | **Fachwahl für Mengenartikel** (Auftrag Auslagern, Entsorgen, Umlagern Ausgang). Liegt der Kundenartikel in genau einem Fach mit Bestand, gilt dieses ohne Rückfrage; in mehreren fragt der Scan vor der Mengenabfrage «Aus welchem Fach?» (Regel `wms.scanner.source_choice`, kein Fehler) mit höchstens 200 Fächern und ihrem Bestand, jüngster Bestand zuerst. Gewählt wird durch Tippen oder durch Scannen des Fachetiketts; die App schickt denselben Scan mit `sourceLocationId` (`ScanRequest`/`SubmitScan.SourceLocationId`). Es zählen nur Fächer eines Lagerhauses wie im Buchungsweg; ohne solches Fach «… liegt in keinem Fach mit Bestand; Bestand ausserhalb der Fächer nur über die Handbuchung.» (`wms.source.required`). Der Server prüft beim Scan Lagerkunde, Artikel und Bestand des gewählten Fachs (sonst `wms.scanner.source_without_stock` «… bitte ein Fach aus der Liste wählen.»), und alle Zeilen des Artikels aus einem Fach zusammen höchstens dessen Bestand (`wms.stock.insufficient`). Die Zeile trägt das Quellfach (Anzeige «aus Fach …»), der Abschluss bucht genau daraus (`WmsBookingLineInput.SourceLocationId`, Kern WR-43). Mehr als 200 Fächer: die ältesten nur über die Handbuchung | heute bestimmt die Artikelcode-Zeile den Ort (`intMappingID`, `SP/usp_WMS_SD_WARE_SaveMoveOutOrder.sql:105-115`) | neu (A-159) |

### 4.4 Aufträge

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S30 | Auftragsliste je Richtung (Auslagern = Positionen mit Auftragstyp `intOrderTyp` 1, Einlagern = 2; eine Etappe kann in beiden Listen stehen, `SP/usp_WMS_SD_ORDE_GetOrderList.sql:72`): Teil 1 liefert die Etappen nach dem Standort des Benutzers (`wms_user_settings`), Datum heute bis nächster Arbeitstag (ohne Grenze für Standorte in `UnboundedOrderGroups`), noch nicht angenommen, sowie die eigenen angenommenen. Die App sortiert nach Datum, dann Auftrags-Nr. | `SP/usp_WMS_SD_ORDE_GetOrderList.sql:28-116`; `OrderViewModel.cs:170-171` (Sortierung heute wirkungslos) | Regel Teil 1; B-S10 |
| WR-S31 | Bearbeiten nur nach «Annehmen» (Rückfrage); die Sperre setzt Teil 1, die Scanliste entsteht in derselben Speicherung. Angenommene Etappen anderer Benutzer zeigt die Liste nicht; bei gleichzeitigem Annehmen gewinnt der erste («Dieser Auftrag ist in Bearbeitung von <Name>»). Ohne Annahme nur Ansicht, **auch beim Einlagern** | `OrderViewModel.cs:96-146`; `OrderMoveOutViewModel.cs:470-488`; `SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:38-82` | B-S08 (VF-S07) |
| WR-S32 | Auslagern: Ist = Summe der gescannten Mengen je Artikel; Farbe grün bei Ist = Soll, orange bei Ist > Soll oder Fremdartikel, sonst weiss; Hinweis auf die Fächer mit Menge je Artikel (Teil 1; nur Fächer eines Lagerhauses, höchstens 200, A-159); Mengenartikel mit Fachwahl nach WR-S29 | `OrderMoveOutViewModel.cs:340-357`, `:453-469`; `SP/usp_WMS_SD_ORDE_GetOrderDetailList.sql:116-170` | [Beobachtet] |
| WR-S33 | **Überbuchen** mit Rückfrage «Möchten Sie den aktuellen Artikel wirklich überbuchen?»: Serienartikel beim ersten Scan über Soll (danach ohne Frage), Mengenartikel bei jeder Menge über Soll. «Nein» nimmt den Scan nicht auf | `OrderMoveOutViewModel.cs:340-348`, `:383-391`, `:412-420` | [Beobachtet] |
| WR-S34 | **Fremdartikel** (Artikel des Lagerkunden, nicht auf der Etappe) mit Rückfrage «Dieser Artikel ist nicht auf der Bestellung enthalten, möchten Sie ihn dennoch hinzufügen?»; beim Abschluss legt Teil 1 die Position an. Gilt auch beim Einlagern (heute ohne Rückfrage) | `OrderMoveOutViewModel.cs:361-369`; `OrderMoveInViewModel.cs:332-338`; `SP/usp_WMS_SD_ORDE_GetOrderDetailList.sql:98-113` | [Beobachtet]; B-S11 |
| WR-S35 | Codes eines anderen Lagerkunden als dem des Auftrags werden abgewiesen («gehört einem anderen Lagerkunden»), auch beim Einlagern (heute ohne Prüfung) | `SP/usp_WMS_SD_WARE_CheckSerialNoInfo.sql:37-55`; `OrderMoveInViewModel.cs:310` | B-S08 |
| WR-S36 | Scannen, Zwischenspeichern, Abschliessen und Abbrechen darf nur, wer die Etappe angenommen hat (Prüfung bei jeder Anfrage über Teil 1); heute prüft keine der Prozeduren die Sperre | `SP/usp_WMS_SD_ORDE_SaveTrtOrderTask.sql:175-207`; Suche `intStatusTransfer` in `SP/usp_WMS_SD_*.sql` (nur Freigabe `SaveMoveOutOrder.sql:571`, `SaveMoveInOrder.sql:553`) | B-S12 (VF-S18) |
| WR-S37 | Auftrag Einlagern: «Zwischenspeichern» (Rückfrage wie heute) verlangt einen gescannten Platz und mindestens eine offene Zeile; die offenen Zeilen erhalten das Fach und eine Nummer und werden grün; «Einlagern» verlangt mindestens eine zwischengespeicherte Zeile und **keine** offene Zeile ohne Fach («n Zeilen ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen») | `OrderMoveInViewModel.cs:99-132`, `:185-208`, `:269-272` (heute gehen offene Zeilen still verloren) | B-S13 (VF-S08) |
| WR-S38 | «Löschen» (Abbrechen) mit Rückfrage «Möchten Sie den aktuellen Auftrag wirklich abbrechen und alle erfassten Daten löschen?»: Liste verworfen, Sperre und Bearbeitungsstand über Teil 1 zurückgesetzt | `OrderMoveOutViewModel.cs:215-228`; `SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:85-121` | [Beobachtet] |
| WR-S39 | Der Bearbeitungsstand des Scanners (15/21/25) ist nicht der Auftragsstatus; Teil 3 setzt keinen Auftragsstatus (Teil 1 E-3) | `GL` 3.2 Folge 1 | Teil 1 |

### 4.5 Freie Funktionen und Lagerinformation

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S40 | **Hinzufügen**: Lagerkunde (nur mit Kürzel), Gruppe, Artikel wählen oder Artikelnummer scannen (WR-S12); die Artikelliste zeigt nur aktive Artikel mit Seriennummern (Filter in der Abfrage vor der Grenze von 500, A-159). Ein Wechsel des Artikels leert die Liste; ein Wechsel von Lagerkunde oder Gruppe wählt nur den Lagerkunden (`SelectScannerItem` ohne Artikel): Artikel und Seriennummern fallen weg, ein Scan der Artikelnummer erkennt danach den Artikel dieses Lagerkunden (wie heute, A-153); Seriennummern scannen; «Hinzufügen» mit Rückfrage. Schon erfasste Nummern (nicht gelöscht, über alle Lagerkunden) kommen je Zeile als «bereits erfasst» zurück, die übrigen werden angelegt (Teil 1) | `AddViewModel.cs:212-244`, `:351-387`, `:383-398`; `SP/usp_WMS_SD_WARE_GetClientGroupItem.sql:28-34`; `SP/usp_WMS_SD_WARE_SaveItemSerialNumber.sql:50-76` | [Beobachtet]; Meldung neu |
| WR-S41 | **Einlagern**: nur Codes, die nicht an Lager sind (Teil 1); Platz nach WR-S25; Rückfrage «Möchten Sie die aktuellen Artikel wirklich einlagern?» | `MoveInViewModel.cs:180-204`, `:232-243` | [Beobachtet] |
| WR-S42 | **Entsorgen**: nur Codes an einem Fach (Mengenartikel aus dem einzigen bzw. gewählten Fach, WR-S29); kein Platz; Bild des Artikels beim Aufklappen; Rückfrage «Möchten Sie die Entsorgung wirklich bestätigen?». Die feste Wartezeit von 5 Sekunden entfällt | `MoveOutViewModel.cs:100-199`; `GetData.cs:592-594` | [Beobachtet]; W-S07 |
| WR-S43 | **Umlagern**: Ausgang wie Entsorgen (Fachwahl WR-S29), Ergebnis Zustand «in Umlagerung»; Eingang nimmt nur Codes in Umlagerung an (heute meldet die Prüfung keinen Zustand, `GetMoveInInfo` Flag 2) und verlangt einen Platz. Die Anzeige der eigenen offenen Ausgänge auf der Seite «Eingang» entfällt (C-097, ohne Fundstelle im Gerät; Route `GET transfers/open-count` gestrichen, A-153) | `SP/usp_WMS_SD_WARE_SaveRelocateOut.sql:150-157`; `…SaveRelocateIn.sql:130-131`; `…GetMoveInInfo.sql:69-80` | [Beobachtet]; B-S02 |
| WR-S44 | **Lagerinformation**: Code → Bild, Seriennummer, Artikel-Nr., Artikel, Lagerkunde, B/L/H, Farbe, Material, Lagerort (Platzcode; bei einem Mengen-Code die Fächer mit Bestand, nur Fächer eines Lagerhauses, höchstens 200, A-159); Platz → Artikel im Fach mit Bild, Anzahl und Seriennummern (Zustand an Lager), Mengenartikel mit Menge; Tipp → Artikeldetail. Unbekannt: «Seriennummer wurde noch nicht erfasst» | `WarehouseInfoViewModel.cs:116-149`; `SP/usp_WMS_SD_WARE_GetItemInfo.sql:27-66`; `…GetBinInfo.sql:39-75` | [Beobachtet] |
| WR-S45 | Ohne Bild zeigt die App ein Platzhaltersymbol (heute liefert die Prozedur die Zeichenfolge «0xFFD8FFE00010» als Bytes, kein Bild) | `SP/usp_WMS_SD_WARE_GetItemPicture.sql:24` | VF-S20 |

### 4.6 Betrieb, Fehler, Version, Umgebung

| Nr. | Regel | Beleg Original | Art |
|---|---|---|---|
| WR-S50 | Fehler kommen als `ProblemDetails` mit Code und deutschem Text; die App zeigt den Text. «Keine Verbindung» nur bei echtem Netzfehler; dann wird derselbe Scan bzw. Abschluss einmal mit derselben Kennung wiederholt (WR-S23, WR-S27). Heute wird jede Ausnahme zu `null` und «Timeout» | `WebClient.cs:41-56`; `GetData.cs:182` | B-S14 (VF-S03) |
| WR-S51 | Läuft die Sitzung ab, fragt die App PIN (gleiche Personal-Nr.) bzw. neue Anmeldung; die Scanliste liegt auf dem Server und wird danach fortgesetzt | neu | neu |
| WR-S52 | Version: Die App vergleicht beim Seitenwechsel und alle 10 Minuten den Namen ihres Einstiegsskripts mit dem aktuellen `scanner.html`; weicht er ab, lädt sie nach der laufenden Anfrage neu («Neue Version wird geladen»). Kein APK, keine Installation | `LoginViewModel.cs:122-145`; `FileOpener.cs:15-53` | B-S15 |
| WR-S53 | Test und Produktion sind getrennte Helios-Installationen mit eigener Adresse; die Testumgebung zeigt das Band «Test» (`AuthOptions.EnvironmentLabel`) in Koralle wie heute. Ein Gerät wird je Umgebung eingerichtet | `LoginPage.cs:54-69`; `LoginViewModel.cs:105-112`; `SA/Application/Identity/Abstractions.cs:34-35` | B-S16 |
| WR-S54 | Texte fest deutsch wie heute; Artikelbezeichnungen in der Sprache der Sitzung, sonst deutsch (heute fester Sprachwert 2) | `SP/usp_WMS_SD_WARE_GetMoveInInfo.sql:35` | [Beobachtet] |

### 4.7 Reine, getestete Funktionen (Paket S1, `W/Domain/Wms/Devices/Rules/`)

`ScanText.Normalize` (WR-S10), `ScanText.StripAimPrefix` (WR-S11), `ScanText.TrySplitLocation` (WR-S11, WR-S15),
`ItemNumberRules.Match` und `.Transform` (WR-S12, WR-S14; Testfälle: `ima_12345_87001` → `12345-87`;
`uzh-4711-71x` → `4711-71`; `IMA99` → `IMA99`; `A-B` unverändert; letzter Teil mit einem Zeichen ohne Absturz),
`OrderLineRules.StateOf` (WR-S32), `OrderLineRules.NeedsConfirmation` (WR-S33, WR-S34), `DraftLimits` (WR-S22,
WR-S28); im Paket S2 `DevicePinPolicy.Validate` (WR-S02).

### 4.8 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Beleg | Folge | Vorschlag |
|---|---|---|---|---|
| VF-S01 | Die Verbindungszeichenfolge der Datenbank ist ohne Anmeldung per HTTP abrufbar | `APP/DataAccess/WebClient.cs:64-84`; `APP/Constants.cs:7-11` [Beobachtet] | wer die Adresse erreicht, erhält Datenbankzugang [Abgeleitet] | entfällt; am Stichtag die Dateien unter `/download/` löschen und das Datenbankkonto sperren (5.12) |
| VF-S02 | Fest codierte Sonder-Personalnummer öffnet die Einstellungen | `LoginViewModel.cs:66-69` [Beobachtet] | Server-Adresse durch jeden änderbar | entfällt (W-S01) |
| VF-S03 | Jede Ausnahme wird zu `null`, die App meldet «Timeout»; Methoden ohne Nullprüfung werfen | `WebClient.cs:41-56`; `GetData.cs:409`, `:589` [Beobachtet] | Ursache unsichtbar; Absturz der Seite möglich | WR-S50 |
| VF-S04 | Kamera liefert QR/DataMatrix ohne Format; die Seiten erkennen den Scan nicht | `ScannerViewModel.cs:33-46` [Beobachtet] | Kamera für Seriennummern wirkungslos [Abgeleitet] | WR-S16 |
| VF-S05 | «Hinzufügen» formt jeden Code mit drei oder mehr Teilen um, bevor es Artikel- und Seriennummer unterscheidet; `Substring(0, 2)` bei einstelligem letzten Teil | `AddViewModel.cs:297-327` [Beobachtet] | Seriennummern mit drei Teilen werden verändert gespeichert und später beim Scannen des Etiketts nicht gefunden; Ausnahme bei kurzem letzten Teil [Abgeleitet] | WR-S14; Übernahme zählt Seriennummern im Muster «x-yy» (7.3) |
| VF-S06 | Platzcode mit weniger als vier Teilen führt zu einem Indexfehler; die Prozedur bucht auch ohne gefundenen Platz | `MoveInViewModel.cs:189-191`; `TransferInViewModel.cs:186-188`; `WarehouseInfoViewModel.cs:146-147`; `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:135-147` [Beobachtet] | Absturz; Bestandszeile ohne gültiges Fach (nach A27 3.4) | WR-S15 |
| VF-S07 | Auftrag Einlagern: Positionsseite ohne Annehmen scanbar (`InProgress=true` auch ohne Annahme), ohne Serverprüfung, `OnScanned` ohne `try/catch` | `OrderViewModel.cs:114-116`; `OrderMoveInViewModel.cs:286-317`, `:385-394` [Beobachtet] | Einlagerung ohne Sperre; unbekannter Code → Ausnahme, `IsBusy` bleibt gesetzt, Seite nimmt keine Scans mehr an [Abgeleitet] | WR-S31, WR-S35 |
| VF-S08 | Abschluss Auftrag Einlagern überträgt nicht zwischengespeicherte Scans nicht | `OrderMoveInViewModel.cs:185-208` (kein `SaveAllTemp`) [Beobachtet] | gescannte Ware still nicht eingelagert | WR-S37 |
| VF-S09 | Auftragsliste wird sortiert, das Ergebnis verworfen | `OrderViewModel.cs:170-171` [Beobachtet] | Reihenfolge zufällig nach Abfrage | WR-S30 |
| VF-S10 | Wochenende über `DATENAME(dw, …) = 'Friday'`; Feiertage nicht berücksichtigt | `SP/usp_WMS_SD_ORDE_GetOrderList.sql:38-43` [Beobachtet] | bei deutscher Sitzungssprache «Freitag» → kein Sprung über das Wochenende [Abgeleitet] | an Teil 1: Wochentag kalendarisch (`WK` F-WK-29); Feiertage wie heute nicht (`WK` WR-52; Annahme bei der Abnahme) |
| VF-S11 | Rangfolge `A OR B AND C` beim Annehmen: bei freier Etappe wird «Status < 25» nicht geprüft | `SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:40-48` [Beobachtet] | eine abgeschlossene, freigegebene Etappe lässt sich erneut annehmen und auf 21 setzen [Abgeleitet] | an Teil 1 |
| VF-S12 | Abbrechen durch einen anderen Benutzer liefert keine Zeile; die App liest `Rows[0]` | `SaveOrderStatus.sql:85-121`; `GetData.cs:589` [Beobachtet] | Ausnahme (A27 O12) | Fehler «in Bearbeitung von …» |
| VF-S13 | Druckauftrag je Buchung mit vertauschten Parametern: Aufruf `usp_RPLL_SetQueue @intUserID, 1, 11, 0` (bzw. `1, 12` / `1, 1`) gegen `(@intUserID, @intInitProcedure, @intCompanyID, @IsReturnScalar)` | `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:158`, `…SaveMoveOut.sql:137`, `…SaveMoveOutOrder.sql:169`, `…SaveRelocateOut.sql:142`; `SP/usp_RPLL_SetQueue.sql:20-26`, `:35`, `:45-53` [Beobachtet] | jeder Auftrag heisst «Einlagerung», Drucker wird bei Firma 11/12 gesucht und bleibt leer [Abgeleitet] | kein Druckauftrag je Scan; Beleg auf Abruf (`LE` 8.4 L6), F-S6 |
| VF-S14 | Mengen der Zwischenstände werden in der App als Ganzzahl gelesen | `GetData.cs:343-345`, `:378` [Beobachtet] | Bruchmengen abgeschnitten [Abgeleitet] | Mengen ganzzahlig führen (WR-S22), lesen als Dezimalzahl |
| VF-S15 | «SN Löschen» entfernt alle Seriennummern des Artikels | `OrderMoveOutViewModel.cs:170-213` [Beobachtet] | einzelne Fehlscans nicht korrigierbar | WR-S26 |
| VF-S16 | Seriennummern sind nicht eindeutig gesichert; Prüfungen lesen sie als Einzelwert (`SET @x = (SELECT … WHERE strSerialNo = …)`), Buchungen mit `TOP 1` | `WRAW/unique_constraints.json` (nur `sysdiagrams`); `SP/usp_WMS_SD_WARE_CheckSerialNoInfo.sql:31-36`; `…GetMoveOutInfo.sql:27`; `…SaveMoveIn.sql:116-121` [Beobachtet] | bei Doppel Laufzeitfehler («Timeout») oder Buchung auf die falsche Nummer [Abgeleitet] | an Teil 1: eindeutiger Index; Übernahme meldet Doppel |
| VF-S17 | Ist die Personal-Nr. unbekannt, buchen die Prozeduren mit Benutzer 0 | `SP/usp_WMS_SD_WARE_SaveMoveIn.sql:51` [Beobachtet] | Buchung ohne Urheber | entfällt (Benutzer der Sitzung) |
| VF-S18 | Kein Zwischenstand- oder Abschlussaufruf prüft die Sperre | WR-S36 Beleg [Beobachtet] | fremde Benutzer können eine angenommene Etappe buchen [Abgeleitet] | WR-S36 |
| VF-S19 | Auslagern-Abschluss leert den Zwischenstand nur für verarbeitete Nummern | `SP/usp_WMS_SD_WARE_SaveMoveOutOrder.sql:134-135`, `:362-365` (nach A27 8) | Reste in `xst_trtWMSOrderTask` (1'641 Zeilen) | entfällt (Liste wird nach Erfolg ganz gelöscht) |
| VF-S20 | Ersatzbild ist die Zeichenfolge «0xFFD8FFE00010» als Bytes | `SP/usp_WMS_SD_WARE_GetItemPicture.sql:24`; `…GetItemInfo.sql:39` [Beobachtet] | kein gültiges Bild [Abgeleitet] | WR-S45 |

---

## 5. Abläufe

Alle Routen unter `api/v1/warehouse/wms/scanner/` (S1, S3, S4) bzw. `api/v1/auth/device/` (S2). Ändernde Anfragen
tragen `X-Helios-Request` (`SA/Api/SystemAdminApi.cs:24-28`).

### 5.1 Gerät einrichten (einmal je Gerät und Umgebung)

1. Geräteverwaltung (MDM) des Auftraggebers: Startadresse `https://<Helios>/scanner.html` im Browser (Vollbild),
   Zertifikat der Firma; Scanprofil «Tastatur» mit Abschluss «Enter», AIM-Kennung ein (falls möglich), Code 128,
   Code 39, QR, DataMatrix ein, Dauerlesen nach Wunsch (heute Schalter «Continious Scan»).
2. Administrator, Maske «Handgeräte» (S2): «Neu» (Name, Modell, Geräte-Nr., Bemerkung) → «Einmalcode erzeugen»
   (`POST api/v1/system/devices/{id}/enrollment-code`) zeigt 8 Zeichen, 15 Minuten gültig.
3. Am Gerät erscheint ohne Gerätecookie «Gerät einrichten»: Code eingeben → `POST api/v1/auth/device/enroll` → Cookie
   gesetzt, Anzeige «Gerät <Name> eingerichtet», weiter zur Anmeldung.

### 5.2 Anmelden, PIN, Abmelden

1. Anmeldeseite: Firma und Gerätename (aus dem Gerät), «Personal-Nr.», «PIN», «Anmelden», Band «Test» in der
   Testumgebung. `POST api/v1/auth/device/login {personnelNumber, pin}` → Sitzungs-Cookie, `SessionInfoDto` mit
   `IsDeviceSession`, `MustChangeDevicePin`.
2. Muss die PIN geändert werden: Dialog «Neue PIN» zweimal → `POST api/v1/auth/device/pin`.
3. Danach Seite «Hinzufügen» (wie heute, `LoginViewModel.cs:113`); Menü als Seitenleiste in der heutigen Reihenfolge,
   neu «PIN ändern» vor «Abmelden».
4. «Abmelden» → `POST api/v1/auth/logout`; die Anmeldeseite erscheint (heute Prozessende).

### 5.3 Aufträge – Liste und Annehmen

1. `GET orders?direction=issue` bzw. `receipt` (Reiter «Auslagern»/«Einlagern») → `ScannerOrderDto` je Etappe.
2. Zeile aufklappen → «Annehmen» → Rückfrage → `POST orders/{taskId}/accept {direction}`: Teil 1 setzt Sperre und
   Bearbeitungsstand, S3 legt die Scanliste an (eine Speicherung). Antwort `ScanDraftDto`, Sprung zur Positionsseite.
   Fehler: «Dieser Auftrag ist in Bearbeitung von <Name>», «Dieser Auftrag ist abgeschlossen».
3. Pfeil ohne Annahme → `GET orders/{taskId}/lines?direction=` (nur Ansicht, Scanfeld grau).
4. Eine eigene angenommene Etappe öffnet die bestehende Liste (Fortsetzen nach Unterbruch, Gerätewechsel möglich).

### 5.4 Auftrag Auslagern

1. Scan → `POST drafts/{id}/scans {scanId, text, symbology?, quantity?, confirm?, sourceLocationId?}`. Der Server
   erkennt (WR-S11), prüft über Teil 1 Sperre, Lagerkunde, Zustand (WR-S24, WR-S35, WR-S36) und antwortet:
   - Serienartikel auf der Etappe, Ist < Soll → aufgenommen;
   - Ist würde Soll überschreiten → `ConfirmationRequired(Overbooking)` → App fragt → bei «Ja» derselbe Scan erneut
     mit `confirm = Overbooking`;
   - Artikel nicht auf der Etappe → `ConfirmationRequired(ForeignItem)` → ebenso;
   - Mengen-Code eines Artikels in mehreren Fächern → Rückfrage «Aus welchem Fach?» (Regel `wms.scanner.source_choice`,
     Fächer in `sources`) → Fach antippen oder Fachetikett scannen → derselbe Scan erneut mit `sourceLocationId`; bei
     genau einem Fach ohne Rückfrage (WR-S29);
   - Mengen-Code → `QuantityRequired(Vorschlag)` → Mengenabfrage → erneut mit `quantity`.
   Fach, Menge und Bestätigung folgen nacheinander, immer mit derselben `scanId`.
2. Zeile löschen `DELETE drafts/{id}/lines/{lineId}`, Artikel löschen `DELETE drafts/{id}/items/{itemId}`. Die Menge
   ändert sich nur über einen erneuten Scan des Mengen-Codes (WR-S21, WR-S22); eine eigene Route dafür gibt es nicht
   (`PUT drafts/{id}/lines/{lineId}` entfällt, C-097, A-153).
3. «Auslagern» → Rückfrage → `POST drafts/{id}/complete {bookingId}` → S3-Regel baut `WmsBookingRequest(OrderIssue)`
   → Teil 1 bucht (Seriennummern Zustand 3, Tracking 30, gelieferte Menge, Fremdartikel-Position, Sperre frei) → Liste
   gelöscht → «Auftrag wurde erfolgreich ausgelagert», zurück zur Liste.
4. «Löschen» → Rückfrage → `POST orders/{taskId}/release {direction}` → Liste verworfen, Sperre frei (WR-S38).

### 5.5 Auftrag Einlagern

Scans wie 5.4 (mit Prüfung, WR-S35); Code 128 setzt den Platz (`ScanVerdict.TargetSet`); «Zwischenspeichern» →
`POST drafts/{id}/batches` (WR-S37); «Einlagern» → `POST drafts/{id}/complete {bookingId}` → Teil 1 bucht
(Zustand 2, Tracking 20, Positionen); «Löschen» wie 5.4 Schritt 4.

### 5.6 Hinzufügen

`POST drafts {function: AddSerials}` (öffnet oder setzt fort) → «Lagerkunde» (`GET clients`), «Gruppe»
(`GET clients/{id}/groups`), «Artikel» (`GET groups/{id}/items?search=`, nur Artikel mit Seriennummern, höchstens 500)
→ `PUT drafts/{id}/item {clientId, itemId?}` (ein Wechsel des Artikels leert die Liste; ohne `itemId` gilt nur der
Lagerkunde, so nach der Wahl von Lagerkunde oder Gruppe, WR-S40); oder Artikelnummer scannen (WR-S12, Antwort
`ItemSelected`). Seriennummern scannen (Antwort aufgenommen bzw. «bereits erfasst» schon beim Scan, wenn Teil 1 die
Nummer kennt). «Hinzufügen» → Rückfrage → `POST drafts/{id}/complete {bookingId}` → Teil 1 legt an; Antwort mit Anzahl
angelegt und Liste «bereits erfasst». «Löschen» → `DELETE drafts/{id}`.

### 5.7 Einlagern · 5.8 Entsorgen · 5.9 Umlagern

Gleiches Muster: `POST drafts {function}` → Scans (`POST drafts/{id}/scans`) → bei Einlagern und Umlagern-Eingang
Platz scannen → Abschluss mit Rückfrage `POST drafts/{id}/complete {bookingId}` → Teil 1 bucht → Meldung «Einlagerung
erfolgreich übermittelt» / «Entsorgung erfolgreich übermittelt» / «Auslagerung erfolgreich übermittelt». Umlagern:
Reiter «Auslagern» (Funktion 4) und «Einlagern» (Funktion 5), je eigene Liste. Entsorgen und Umlagern-Ausgang: ein
Mengenartikel in mehreren Fächern mit der Rückfrage «Aus welchem Fach?» wie 5.4 (WR-S29). Die Seite «Eingang» zeigt
keine Anzahl offener Ausgänge (WR-S43, entfällt nach C-097).

### 5.10 Lagerinformation

Scan → `GET info?code=…&symbology=…` → `ScannerInfoDto` (Code oder Fach, WR-S44); Bild `GET items/{itemId}/picture`;
Tipp → `GET items/{itemId}`. Keine Scanliste.

### 5.11 Netz, Sitzung, Version

- Zeitüberschreitung beim Scan: die App wiederholt einmal mit derselben `scanId`; scheitert auch das: «Keine
  Verbindung – bitte erneut scannen» (WR-S23, WR-S50).
- Zeitüberschreitung beim Abschluss: erneuter Abschluss mit derselben `bookingId`; ist die Liste schon gelöscht,
  fragt S1 `IWmsBookingService.FindAsync(bookingId)` und meldet das Ergebnis der ersten Buchung (WR-S27).
- Sitzung abgelaufen (401): PIN-Dialog, danach Seite und Liste weiter (WR-S51).
- Neue Version: WR-S52.

### 5.12 Stichtag (Umstellung ohne Brücke, C-079)

Vor dem Stichtag: offene Zwischenstände in XS:Lager abschliessen (Bericht `wms-scan-drafts-check`, 7.2); Geräte in
der Produktivumgebung von Helios einrichten (5.1), Start-PINs setzen, Profile prüfen. Am Stichtag: XSLagerApp von den
Geräten entfernen, Startadresse auf Helios umstellen, die Verbindungs- und Versionsdateien unter `/download/` löschen
und das Datenbankkonto der App sperren (Aufgabe des Auftraggebers; Zugangsdaten vorhanden, hier nicht gelesen).

---

## 6. Schnittstellen

### 6.1 Verträge von Teil 1, die Teil 3 aufruft (modulintern, erwartete Signaturen)

Teil 3 programmiert gegen diese Signaturen (`_auftrag-bau.md` Regel 1). Verbindlich ist `wms-kern-entwurf.md`; weicht er
in Namen oder Datensätzen ab, gleicht der Koordinator die Aufrufe in S1, S3, S4 an. Alle ändern höchstens verfolgte
Entitäten und speichern nicht (`GP` 1.1); `CancellationToken` immer zuletzt.

```csharp
// Erwartet in W/Application/Wms/<Ordner von Teil 1>/ – Namensraum nach Teil 1
public interface IWmsScanLookup
{
    Task<WmsCodeInfo?> FindCodeAsync(string code, CancellationToken cancellationToken);                       // Seriennummer oder Mengen-Code; null = unbekannt
    Task<WmsLocationInfo?> ResolveLocationCodeAsync(string code, CancellationToken cancellationToken);        // «Lager-Geschoss-Regal-Fach» über die Kürzel; null = kein Fach
    Task<WmsCodeCheck> CheckForFunctionAsync(WmsScanPurpose purpose, WmsCodeInfo code, Guid? taskId, CancellationToken cancellationToken);   // Zustandsregel je Funktion (WR-S24)
}
public enum WmsScanPurpose { Register = 1, StoreIn = 2, Dispose = 3, TransferOut = 4, TransferIn = 5, OrderIssue = 6, OrderReceipt = 7 }
public sealed record WmsCodeInfo(Guid SerialId, string Code, Guid ItemId, string ItemNumber, string ItemName, Guid ClientId, bool IsSerialItem,
    int State, Guid? LocationId, string LocationCode);
public sealed record WmsLocationInfo(Guid LocationId, string Code, string Path);
public sealed record WmsCodeCheck(bool IsAllowed, string? Rule, string Message);                        // Rule z. B. «warehouse.wms.serial.already_stored»

public interface IWmsDeviceCatalog
{
    Task<IReadOnlyList<WmsClientOption>> ListClientsAsync(CancellationToken cancellationToken);                // nur Lagerkunden mit Kürzel
    Task<IReadOnlyList<WmsGroupOption>> ListGroupsAsync(Guid clientId, string language, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsItemOption>> ListItemsAsync(Guid groupId, string? search, string language, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsItemOption>> FindByItemNumberAsync(Guid clientId, string itemNumber, string language, CancellationToken cancellationToken);
    Task<WmsItemCard?> GetItemCardAsync(Guid itemId, string language, CancellationToken cancellationToken);
    Task<WmsBinContent?> GetBinContentAsync(Guid locationId, string language, CancellationToken cancellationToken);
    Task<WmsPicture?> OpenFirstPictureAsync(Guid itemId, CancellationToken cancellationToken);                 // Ablage der Bilder: Teil 1
}
public sealed record WmsClientOption(Guid Id, string Abbreviation, string Name);
public sealed record WmsGroupOption(Guid Id, string Name);
public sealed record WmsItemOption(Guid Id, Guid GroupId, string Number, string Name, bool IsSerialItem);
public sealed record WmsItemCard(Guid ItemId, string Number, string Name, string ClientName, decimal? Width, decimal? Length, decimal? Height,
    string Color, string Material, bool HasPicture);
public sealed record WmsBinContent(Guid LocationId, string Code, IReadOnlyList<WmsBinItem> Items);
public sealed record WmsBinItem(WmsItemCard Item, decimal Quantity, IReadOnlyList<string> SerialNumbers);
public sealed record WmsPicture(Stream Content, string ContentType);

public enum WmsOrderDirection { Issue = 1, Receipt = 2 }   // Auftragstyp der Position (intOrderTyp) 1 / 2 (APP/Enums/OrderType.cs:5-6)
public interface IWmsDeviceOrders
{
    Task<IReadOnlyList<WmsDeviceOrderRow>> ListAsync(WmsOrderDirection direction, Guid userId, string siteKey, bool allDates, DateOnly today, CancellationToken cancellationToken);
    Task<WmsTaskLines?> GetLinesAsync(Guid taskId, WmsOrderDirection direction, string language, CancellationToken cancellationToken);
    Task<WmsTaskLock?> GetLockAsync(Guid taskId, WmsOrderDirection direction, CancellationToken cancellationToken);
    Task<Result<WmsTaskLock>> AcceptAsync(Guid taskId, WmsOrderDirection direction, Guid userId, CancellationToken cancellationToken);   // Sperre, Stand 21
    Task<Result> ReleaseAsync(Guid taskId, WmsOrderDirection direction, Guid userId, CancellationToken cancellationToken);              // Sperre frei, Stand 15
}
public sealed record WmsDeviceOrderRow(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, string ClientName, DateOnly Date,
    string Remarks, bool InProgress, Guid? LockedByUserId);
public sealed record WmsTaskLines(Guid TaskId, Guid OrderId, Guid ClientId, string Title, IReadOnlyList<WmsTaskLine> Lines);
public sealed record WmsTaskLine(Guid ItemId, string ItemNumber, string ItemName, bool IsSerialItem, decimal Ordered, IReadOnlyList<WmsLocationHint> Hints);
public sealed record WmsLocationHint(string LocationCode, decimal Quantity);
public sealed record WmsTaskLock(Guid TaskId, WmsOrderDirection Direction, Guid UserId, string UserName, DateTimeOffset Since);

public interface IWmsSerialRegistry
{
    Task<Result<IReadOnlyList<WmsSerialRegistration>>> RegisterAsync(Guid bookingId, Guid itemId, IReadOnlyList<string> codes, Guid userId, CancellationToken cancellationToken);
}
public sealed record WmsSerialRegistration(string Code, bool Created, string? Rule);   // Created = false: «bereits erfasst»

public interface IWmsBookingService
{
    Task<Result<WmsBookingResult>> BookAsync(WmsBookingRequest request, Guid userId, CancellationToken cancellationToken);   // alles oder nichts
    Task<WmsBookingResult?> FindAsync(Guid bookingId, CancellationToken cancellationToken);                              // Wiederholung (WR-S27)
}
public enum WmsBookingKind { StoreIn = 2, Dispose = 3, TransferOut = 4, TransferIn = 5, OrderIssue = 6, OrderReceipt = 7 }
public sealed record WmsBookingRequest(Guid BookingId, WmsBookingKind Kind, Guid? TaskId, Guid? TargetLocationId, IReadOnlyList<WmsBookingLine> Lines);
public sealed record WmsBookingLine(int LineNumber, Guid ItemId, Guid? SerialId, string Code, decimal Quantity, Guid? TargetLocationId, bool IsForeignItem);
public sealed record WmsBookingResult(Guid BookingId, bool Booked, bool AlreadyBooked, int MovementCount, IReadOnlyList<WmsBookingIssue> Issues);
public sealed record WmsBookingIssue(int LineNumber, string Rule, string Message);
```

Weitere Bedarfe an Teil 1: Standort des Lagerkunden als Vergleichswert `SiteKey` (heute Text 5 von
`tblCompanyDepartment`, `SP/usp_WMS_SD_ORDE_GetOrderList.sql:83`); Arbeitstag mit Feiertagen (VF-S10); Rangfolge
beim Annehmen (VF-S11); eindeutige Seriennummern (VF-S16); Anzahl offener Umlagerungs-Ausgänge je Benutzer (WR-S43;
entfällt nach C-097, A-153);
«Sperre aufheben» für die Lagerleitung in der Desktop-Maske (heute nur über die Datenbank möglich [Abgeleitet],
Teil 1/2). Die Sperre darf nicht in `OrderTask.TransferStatus` liegen: dort steht im ERP die Übertragung an Mobile
(`H/docs/geschaeft/auftrag-entwurf.md:304`), im WMS dieselbe Spalte als Sperre mit der Personal-Nr.
(`SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:58`) [Beobachtet].

**Abgleich 26.11.2026 (verbindlich, `WK` 6.6):**

| erwartet (Teil 3) | gilt (Teil 1) |
|---|---|
| `IWmsScanLookup.FindCodeAsync`, `ResolveLocationCodeAsync`, `CheckForFunctionAsync(WmsScanPurpose, …)` | `IWmsScanLookup` (WL) mit `CheckForPurposeAsync(WmsBookingKind, …)`; `WmsScanPurpose` entfällt (`Register` = 1 bis `ReceiveForOrder` = 7) |
| `IWmsDeviceCatalog` | `IWmsClientDirectory.ListForDevicesAsync`, Geräte-Methoden von `IWmsItemCatalog`, `IWmsScanLookup.GetBinContentAsync` |
| `IWmsDeviceOrders.ListAsync(direction, userId, siteKey, allDates, today)` | `IWmsDeviceOrders.ListAsync(WmsDirection, userId, today)`; den Standort liest Teil 1 selbst |
| `GetLinesAsync`, `GetLockAsync`, `AcceptAsync`, `ReleaseAsync` | gleichnamig (WA); Zeilen als `WmsTaskLineView`; Einlagerung mit Soll-Zeilen nur bei Tracking-Stufen 20 bis 29 |
| Abschluss Auftrag über `IWmsBookingService.BookAsync(OrderIssue/OrderReceipt)` | `IWmsDeviceOrders.CompleteAsync` (`WK` WR-53, WR-54), danach im selben Befehl `NotifyTaskStatusAsync` nach den eigenen Änderungen |
| `IWmsSerialRegistry.RegisterAsync` | `IWmsBookingEngine.BookAsync(WmsBookingKind.Register, …)` (`WK` WR-47) |
| `IWmsBookingService.BookAsync`, `FindAsync`; `WmsBookingRequest`, `WmsBookingLine` | `IWmsBookingEngine.BookAsync`, `FindAsync`; `WmsBookingInput`, `WmsBookingLineInput` (`WK` 8.6) |
| `WmsOrderDirection` | `WmsDirection` (`WK` 8.3) |
| Feiertage (VF-S10), Rangfolge (VF-S11), eindeutige Seriennummern (VF-S16), offene Umlagerungs-Ausgänge je Benutzer (WR-S43) | `WK` WR-52 (Feiertage weiter nicht beachtet), WR-51 (Stand < 25 immer geprüft), WR-20 (eindeutig je Herkunft); die Anzahl offener Umlagerungs-Ausgänge am Gerät entfällt nach C-097 (A-153; `ListOpenRelocations` mit Filter `StartedByUserId` bleibt in Teil 1) |
| Sperre aufheben in der Desktop-Maske | S5 «Offene Scanlisten» → `IWmsDeviceOrders.ReleaseAsync(…, isAdministrator: true)` mit `warehouse.wms.scannersetup.delete` (`WK` 4.9, F-S9) |
| neu | S3 setzt `IWmsTaskReleaseHook` um: Teil 1 löst die Sperre von aussen (Desktop, `CloseWmsTask`; seit 08.12.2026 auch die Handbuchung «aus Auftrag», `BookWmsDesk`, `WK` WR-93, nur nach gelungener Buchung), S3 verwirft die Scanliste der Etappe und Richtung in derselben Speicherung |
| neu (W6b, A-159) | `IWmsScanLookup.GetItemLocationsAsync` liefert nur Fächer eines Lagerhauses mit Bestand (höchstens 200, jüngster Bestand zuerst) für Fachhinweise (WR-S32), Lagerinformation (WR-S44) und Fachwahl (WR-S29); die gewählte Quelle geht über `WmsBookingLineInput.SourceLocationId` an Teil 1 (`IWmsBookingEngine`, `IWmsDeviceOrders.CompleteAsync`), der den Bestand je Fach erneut prüft (`WK` WR-43). «Hinzufügen» liest die Artikel über `IWmsItemReadStore` mit `WmsItemQuery.OnlySerialItems` |

### 6.2 Was Teil 3 anbietet (modulintern und Oberfläche)

```csharp
// W/Application/Wms/Devices/Common/ (S1) – auch für Teil 5 (Tracking-Seite)
public interface IScanClassifier
{
    Task<ScanClass> ClassifyAsync(ScanInput input, ScanContext context, CancellationToken cancellationToken);   // WR-S10 bis WR-S15
}
public sealed record ScanInput(string Text, string? Symbology);
public sealed record ScanContext(ScanFunction Function, Guid? ClientId);
public enum ScanClassKind { Empty = 0, Location = 1, KnownCode = 2, ItemNumber = 3, UnknownCode = 4 }
public sealed record ScanClass(ScanClassKind Kind, string Code, ScanSymbology? Symbology, WmsLocationInfo? Location, WmsCodeInfo? CodeInfo,
    string? ItemNumber, IReadOnlyList<WmsItemOption> Items);
// Regel je Funktion; S3 und S4 registrieren ihre Umsetzungen, Teil 5 kann eine weitere anmelden
public interface IScanFunctionPolicy
{
    ScanFunction Function { get; }
    string Permission { get; }                                                         // WR-S06
    Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken);
    Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken);
}
```

Oberfläche: Seitenregister `WEB/warehouse/wms/scanner/app/pages.ts` (`ScannerPage { key, title, permission,
component }`), Scanfeld `ScanField` (`WEB/warehouse/wms/scanner/app/ScanField.tsx`; ~~`useScanInput()`~~ entfällt,
Abgleich T3, A-153); Teil 5 meldet seine Seite als Zeile (Koordinator).

### 6.3 Zulieferung Stammdaten (Paket S2) – kein Port

Die Anmeldung am Gerät gehört zur Anmeldung des Moduls Stammdaten (E-S2); es braucht keinen Port: Stammdaten kennt das
Lager nicht, das Lager liest nur `ICurrentUser`. Einzige Kopplung ist der Rechte-Schlüssel in der Einstellung
`Helios:Auth:DeviceSignInPermission = "warehouse.wms.scanner.view"`. Signaturen in 8.4.

### 6.4 Lager (`LE`): `IStockBookingService`, `IInventoryCountWriter` – nur nach F-11

Ohne F-11 ruft Teil 3 keinen Vertrag des Lagers direkt. Verlangt F-11 Scannerbuchungen im ERP-Artikellager (heute
`XSStockSDcs`: Einlagern, Auslagerung auf Auftrag, Hilfsmaterial, Entsorgung, Umlagerung, Inventar;
`SDCS/frmMain.cs:143-184`, `SDCS/clsBusinessLogic.cs:38-455`), kommen Funktionen 11 bis 16 mit eigener Regel
`IScanFunctionPolicy` dazu, die buchen über

```csharp
// LE 8.3 (Vertrag LK, Umsetzung LB), aufgerufen mit Origin = Scanner, SkipScopeCheck = true (LE 8.4 L3)
Task<Result<StockBookingResult>> IStockBookingService.BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken ct);
// LE 6.6 (LN)
Task<Result<IReadOnlyList<Guid>>> IInventoryCountWriter.AddAsync(Guid runId, IReadOnlyList<InventoryCountInput> counts, Guid? userId, CancellationToken ct); // gebaut W4: 1 bis 200 je Aufruf, alle oder keine, Lauf aus dem Altsystem abgelehnt
```

Die Mietkonto-Buchung läuft dann in derselben Speicherung über `IRentLedger` (`GP` 3.3); die Seriennummern des
ERP-Lagers führt Teil 1 (`GL` 4.2, E-5). Das wäre ein Paket nach S6, nicht Teil dieses Plans.

### 6.5 Kundenlager (`KE`), Mietkonto (`ME`), Auftrag, Artikel, Kunde

| Gegenüber | Verbindung | Bemerkung |
|---|---|---|
| Kundenlager | keine | Kundengüter werden im Original nicht gescannt; gemeinsam ist nur der Lagerortbaum (über Teil 1) |
| Mietkonto | keine | das WMS bucht kein Mietkonto; `IRentSerialNumbers` bedient Teil 1 (`GL` 4.2) |
| Auftrag | über Teil 1 (`IWmsDeviceOrders`, `IWmsBookingService`) | Lagerauftrag = Helios-Auftrag; Fremdartikel-Position und gelieferte Menge schreibt Teil 1 |
| Artikel | über Teil 1 (`IWmsDeviceCatalog`) | Kundenartikel, Gruppen, Bilder |
| Kunde / Lagerkunde | über Teil 1 | Name, Kürzel, Standort |
| Benutzer (Namen) | `IWarehouseNames.GetUsersAsync` (`GP` 3.1, LK) | Profil- und Listenverwaltung S5 |

### 6.6 HTTP-Schnittstelle

Alle Routen angemeldet (Rückfallregel `RequireAuthenticatedUser`, `SA/Api/SystemAdminApi.cs:84-85`), ausser
`device/enroll` und `device/login` (anonym, Begrenzung `sign-in`). Antworten ohne Zwischenspeicher
(`SA/Api/SystemAdminApi.cs:158-161`). Codes nur im Anfragekörper bzw. als Abfrageparameter der Lagerinformation
(Seriennummern sind keine Personendaten); PIN nie in Adresse, Protokoll oder Fehlermeldung.

| Methode, Route | Befehl / Abfrage | Recht | Paket |
|---|---|---|---|
| `POST api/v1/auth/device/enroll` | `EnrollSignInDevice` | anonym | S2 |
| `POST api/v1/auth/device/login` | `SignInWithPin` | anonym | S2 |
| `POST api/v1/auth/device/pin` | `ChangeDevicePin` | angemeldet | S2 |
| `GET/POST/PUT api/v1/system/devices…` | Geräteverwaltung (8.4) | `system.devices.*` | S2 |
| `PUT`/`DELETE api/v1/system/users/{id}/device-pin` | `SetStartDevicePin`, `ClearDevicePin` | Administrator | S2 |
| `GET context` | `GetScannerContext` (Benutzer, Standort, Rechte, Umgebung, offene Listen) | `wms.scanner.view` | S1 |
| `POST drafts`, `GET drafts/{id}` | `OpenScanDraft`, `GetScanDraft` | `.view` / Recht der Funktion | S1 |
| `POST drafts/{id}/scans` | `SubmitScan` (Körper `{scanId, text, symbology, quantity, confirm, sourceLocationId}`, WR-S29) | Recht der Funktion | S1 |
| `DELETE drafts/{id}/lines/{lineId}`, `DELETE drafts/{id}/items/{itemId}` | `RemoveScanLine`, `RemoveScanItem` | Recht der Funktion | S1 |
| `POST drafts/{id}/complete`, `DELETE drafts/{id}` | `CompleteScanDraft`, `DiscardScanDraft` | Recht der Funktion | S1 |
| `GET orders`, `GET orders/{taskId}/lines` | `ListScannerOrders`, `GetScannerOrderLines` | `.view` | S3 |
| `POST orders/{taskId}/accept`, `POST orders/{taskId}/release`, `POST drafts/{id}/batches` | `AcceptScannerOrder`, `ReleaseScannerOrder`, `CommitReceiptBatch` | `.edit` | S3 |
| `GET clients`, `GET clients/{id}/groups`, `GET groups/{id}/items`, `PUT drafts/{id}/item` | `ListScannerClients`, `ListScannerGroups`, `ListScannerItems`, `SelectScannerItem` (Körper `{clientId, itemId?}`; `Guid? ItemId`, leer = nur der Lagerkunde, WR-S40) | `.edit` | S4 |
| `GET info`, `GET items/{itemId}`, `GET items/{itemId}/picture` | `LookupScannerInfo`, `GetScannerItemCard`, `GetScannerItemPicture` | `.view` | S4 |
| `GET`/`POST …/scanner/setup/rules`, `PUT …/setup/rules/{id}` (Körper mit `version`), `DELETE …/setup/rules/{id}?version=`, `POST …/setup/rules/test` | `ListBarcodeRules`, `SaveBarcodeRule`, `DeleteBarcodeRule`, `TestBarcodeRules`; veraltete oder fehlende Marke: 409 `wms.scanner.barcode_rule_changed` (A-160) | `wms.scannersetup.*` | S5 |
| `GET …/setup/clients`, `GET …/setup/drafts`, `DELETE …/setup/drafts/{id}`, `GET …/setup/locks`, `DELETE …/setup/locks/{taskId}/{direction}` | `ListScannerSetupClients`, `ListOpenScanDrafts`, `DiscardOpenScanDraft`, `ListLockedScanTasks`, `ReleaseScanTaskLock` (8.6) | `wms.scannersetup.*` | S5 |

Entfallen nach C-097, ohne Fundstelle im Gerät (A-153): `GET drafts/mine` (`ListMyScanDrafts`; die offenen Listen
liefert `GET context`, WR-S20), `PUT drafts/{id}/lines/{lineId}` (`SetScanLineQuantity`; Menge nur über erneuten
Scan, WR-S21) und `GET transfers/open-count` (WR-S43). `…/setup/profiles` entfällt ebenfalls: den Reiter
«Scanner-Benutzer» bedient `api/v1/warehouse/wms/users` von Teil 1.

---

## 7. Übernahme der WMS-Daten

### 7.1 Tabellen, Mengen, Ziel

| Quelle (Zeilen, `INV`/`WRAW`) | Ziel | Befehl | Bemerkung |
|---|---|---|---|
| `tblUser` (184), `tblUserCompany` (182): `intUserID`, `intAbacusID`, `strOccupation`, `dbStatus` | – (nur Bericht; den Standort übernimmt Teil 1 mit `wms-clients`, `WK` 7.1) | `wms-scanner-users` | Zuordnung über Personal-Nr. zum Helios-Benutzer (`User.AbacusNumber`, aus der ERP-Übernahme `identity`); keine Passwörter, keine Mobilkonten (`strMobileUser`, `strMobilePsw`: Zugangsdaten vorhanden, nicht exportiert) |
| `tblItemSerialNoJournal` (80'382), Zeilen mit «von Scanner» | – (nur Bericht) | `wms-scanner-users` | aktive Scanner-Benutzer je `intCreatedBy` mit letztem Datum: wer braucht Rolle und Start-PIN (A27 O6) |
| die vier Kennungen aus `AddViewModel.cs:328` | `wms_barcode_rules` | `wms-barcode-rules` | ohne Export; vier allgemeine Regeln mit Umformung 1, aktiv (gleiches Verhalten wie heute), danach Zuordnung zu Lagerkunden in der Maske (F-S5) |
| `xst_trtWMSOrderTask` (1'641), `xst_trtWMSOrderTaskMoveIn` (1) | – | `wms-scan-drafts-check` | nur Bericht: Etappen mit offenem Zwischenstand und Sperre; vor dem Stichtag in XS:Lager abschliessen (`GL` 5, Annahme); Reste abgeschlossener Etappen (VF-S19) werden gezählt, nicht übernommen |
| `xst_trtWarehouseDetailDelete` (8'216), `xst_trtWarehouseMappingDelete` (8'217), `xst_PrintServiceQueue` (19'452), `xst_TriggerExecution` (40) | – | – | nicht übernommen (`GL` 3.3) |
| Geräte, PINs, Sitzungen | – | – | neu; es gibt heute keine |

### 7.2 Exporte (nur lesend über `EXP`) und Befehle

Exporte laufen nur lesend über das Exportskript des Koordinators, **mit der WMS-Datenbank**:
`python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only <befehl>` im Projektstamm `XS Analyzer/`. Das
Skript benennt die Ausgabe nach dem mittleren Teil des Dateinamens und schreibt alle Datenbanken in denselben Ordner
(`EXP:86-92`, `:98`; Vorgabe `--db XS_ERP_V250_Welti`, `:71`); WMS-Exporte tragen deshalb das Präfix `WMS_`, sonst
überschriebe `tblUser.json` aus dem WMS einen gleichnamigen ERP-Export (Muster G-W05, `GP` 2.3) [Abgeleitet] – gilt
für alle WMS-Teile. Feste Spaltenlisten (das Skript lehnt `SELECT *` und Passwortspalten ab, `EXP:33-41`, `:55`).

`IMP/exports/wms-scanner-users.WMS_ScannerUsers.sql` (eigener Name: `WMS_tblUser.json` schreibt Teil 1 mit anderen Spalten;
wie alle WMS-Exporte zusätzlich `DB_NAME() AS strSourceDb` und Filter `WHERE DB_NAME() = N'XS_WMS_DATA_Welti'`, `WK` 7.2):

```sql
SELECT U.intUserID, U.intAbacusID, U.strOccupation, U.dbStatus,
       (SELECT COUNT(*) FROM tblUserCompany UC WHERE UC.intUserID = U.intUserID AND UC.dbStatus <> 'D') AS intCompanyLinks
FROM tblUser U
```

`IMP/exports/wms-scanner-users.WMS_ScannerUsage.sql`:

```sql
SELECT J.intCreatedBy AS intUserID, COUNT(*) AS intRows, MAX(J.dtmCreatedDate) AS dtmLast
FROM tblItemSerialNoJournal J
WHERE J.strRemarks LIKE '%von Scanner%'
GROUP BY J.intCreatedBy
```

(Texte «Einlagerung von Scanner», «Auslagerung von Scanner (Entsorgung)», «Umlagerung von Scanner (Ausgang)» usw. in
`SP/usp_WMS_SD_WARE_*.sql`; Spalten `TBL/tblItemSerialNoJournal.sql:6-27`.)

`IMP/exports/wms-scan-drafts-check.WMS_trtWMSOrderTask.sql` (und analog `…WMS_trtWMSOrderTaskMoveIn.sql` mit
`xst_trtWMSOrderTaskMoveIn`):

```sql
SELECT W.intOrderTaskID, COUNT(*) AS intLines, SUM(CASE WHEN W.IsDone = 0 THEN 1 ELSE 0 END) AS intOpenLines,
       MAX(W.dtmUpdatedDate) AS dtmLast,
       (SELECT ISNULL(OT.intStatusTransfer, 0) FROM tblOrderTask OT WHERE OT.intOrderTaskID = W.intOrderTaskID) AS intLockedBy,
       (SELECT MAX(OD.intStatus) FROM tblOrderDetail OD WHERE OD.intOrderTaskID = W.intOrderTaskID AND OD.dbStatus <> 'D') AS intMaxStatus
FROM xst_trtWMSOrderTask W
GROUP BY W.intOrderTaskID
```

Befehle (`Helios.LegacyImport <befehl> --dir <Export-Ordner> --tenant <Guid> [--report]`, je zuerst mit
`--dry-run --report`, wiederholbar; `GP` 5):

| Schritt | nach | Befehl | Voraussetzung | schreibt |
|---|---|---|---|---|
| 0 | `GP` 5 Schritt 0 | – | `identity` (Benutzer mit `AbacusNumber`) | – |
| W4 | Teil 1 | Übernahmen von Teil 1 (`wms-clients` …; Standort der Benutzer) | – | Teil 1 |
| 6.1 | W5 | `wms-scanner-users` | `identity`, `wms-clients` | nichts (Bericht) |
| 6.2 | W5 | `wms-barcode-rules` | – (Lagerkunden erst bei der Zuordnung) | vier Regeln, wenn noch keine Regel besteht (auch keine gelöschte; Abgleich T3) |
| 6.3 | vor dem Stichtag, wiederholt | `wms-scan-drafts-check` | – | nichts (Bericht) |

**Bericht** (nur alte Schlüssel und Zahlen, `GP` 5): WMS-Benutzer gesamt / mit Personal-Nr. / zugeordnet / ohne
Helios-Benutzer / Personal-Nr. bei mehreren Helios-Benutzern (WR-S01 verlangt eindeutig) / Standortwerte und Anzahl /
aktive Scanner-Benutzer ohne Recht `warehouse.wms.scanner.view`; offene Zwischenstände je Etappe.

### 7.3 Prüfungen vor der Einführung

- Seriennummern im Muster «x-yy» ohne Etikett-Gegenstück zählen (Folge von VF-S05; Abfrage gehört zum Export von
  Teil 1, hier als Bedarf genannt).
- Doppelte Seriennummern zählen (VF-S16, Teil 1).
- Je Gerät eine Testbuchung aller sechs Funktionen in der Testumgebung (Abnahme S6).

---

## 8. Baupakete

### 8.0 Zuschnitt und Abgleich

Welle **W5** (`GL` 7, verzahnt), nach Teil 1 (W4); S2 hängt nicht von Teil 1 ab und läuft in **W4**, nach der Vorarbeit
V-P1 von Teil 4 (Passwort- und Token-Hilfen in `Helios.Shared`; S2 benutzt sie für PIN und Gerätegeheimnis). Ordner nach `GP` 1.2
mit Unterordner `Wms/Devices` (`GL` 4.1); kein Ordner wird mit Teil 1 (`Wms/Clients`, `Wms/Items`, `Wms/Serials`,
`Wms/Orders`, `Wms/Bookings`, `Wms/Pricing`, `Wms/History`, `Wms/Migration`), Teil 2 (`Wms/Reports`,
`WEB/warehouse/wms/*` ausser `scanner/`), Teil 4 (`Wms/Portal`), Teil 5 (`Wms/Tracking`) oder W1 bis W4 geteilt.
Gemeinsame Dateien nur der Koordinator (8.8). Teil 4 ändert in W5 dieselben Stammdaten-Dateien nicht (die
Portalkonten sind keine internen Benutzer, `GL` 4.5); falls doch, legt der Koordinator S2 und Teil 4 nacheinander.

| Paket | Inhalt | Ordner (nur diese) | Voraussetzung |
|---|---|---|---|
| **S1** Scanner-Kern | Domäne (Scanliste, Regeln, Barcode-Regel; kein Profil), Persistenz, Erkennung `IScanClassifier`, Scanlisten-Befehle, Kontext; `AddWmsScannerFoundation()` | `W/Domain/Wms/Devices/**`; `W/Application/Wms/Devices/Common/**`, `W/Application/Wms/Devices/Drafts/**`; `W/Infrastructure/Persistence/Wms/Devices/**`; `W/Api/Wms/Devices/Drafts/**`; Tests `TW/Wms/Devices/Domain/**`, `TW/Wms/Devices/Persistence/**`, `TW/Wms/Devices/Drafts/**` | Signaturen Teil 1 (6.1) |
| **S2** Anmeldung am Gerät (Zulieferung Stammdaten) | Geräte, Einmalcode, Gerätecookie, PIN, PIN-Anmeldung, Gerätesitzung, Maske «Handgeräte», «PIN setzen» | `SA/Domain/Identity/Devices/**`; `SA/Application/Identity/Devices/**`; `SA/Infrastructure/Persistence/Devices/**`; `SA/Api/DeviceAuthController.cs`, `SA/Api/DevicesController.cs`, `SA/Api/UserDevicePinController.cs` (neu); benannt `SA/Domain/Identity/User.cs`, `SA/Domain/Identity/Session.cs`, `SA/Application/Identity/Abstractions.cs`, `SA/Application/Identity/SessionAuthenticator.cs`, `SA/Application/Identity/SignIn.cs` (nur `SessionInfoDto`), `SA/Infrastructure/Persistence/IdentityStore.cs`, `UserConfiguration.cs`, `SessionConfiguration.cs`, `SA/Api/SessionAuthentication.cs` (Klasse `DeviceCookie`); `WEB/systemadmin/devices/**`, `WEB/systemadmin/users/SetDevicePinDialog.tsx` (neu), benannt `WEB/systemadmin/users/UsersPage.tsx`; Tests `TSA/Devices/**` | – |
| **S3** Aufträge (Server) | Auftragsliste, Positionen, Annehmen, Freigeben, Zwischenspeichern, Regeln Auslagern und Einlagern, Umsetzung `IWmsTaskReleaseHook` | `W/Application/Wms/Devices/Orders/**`; `W/Api/Wms/Devices/Orders/**`; Tests `TW/Wms/Devices/Orders/**` | S1, Signaturen Teil 1 |
| **S4** Freie Funktionen und Lagerinformation (Server) | Hinzufügen, Einlagern, Entsorgen, Umlagern Aus-/Eingang, Listen, Lagerinformation, Bild | `W/Application/Wms/Devices/Functions/**`, `W/Application/Wms/Devices/Info/**`; `W/Api/Wms/Devices/Functions/**`, `W/Api/Wms/Devices/Info/**`; Tests `TW/Wms/Devices/Functions/**`, `TW/Wms/Devices/Info/**` | S1, Signaturen Teil 1 |
| **S5** Verwaltung und Übernahme | Barcode-Regeln, Reiter «Scanner-Benutzer» (über Teil 1), offene Scanlisten (Server und Maske «Handscanner»), Übernahme und Berichte | `W/Application/Wms/Devices/Setup/**`; `W/Infrastructure/Wms/Devices/Setup/**`; `W/Api/Wms/Devices/Setup/**`; `WEB/warehouse/wms/scanner/admin/**`; `IMP/WmsScannerUserCheck.cs`, `IMP/WmsBarcodeRuleImport.cs`, `IMP/WmsScanDraftCheck.cs`, `IMP/exports/wms-scanner-users.*.sql`, `IMP/exports/wms-scan-drafts-check.*.sql`; Tests `TW/Wms/Devices/Setup/**`, `TW/Wms/Devices/Import/**` | S1 |
| **S6** Scanner-Oberfläche | App für Handscanner (Einstieg, Rahmen, sechs Funktionen, Anmeldung, Scanfeld, Kamera, Version), Betriebsanleitung | `WEB/warehouse/wms/scanner/app/**`; `H/web/scanner.html` (neu); `H/docs/betrieb/handscanner.md` (neu) | Signaturen S1 bis S4, S2 (Routen) |

Zusammenführung: S2 in W4; in W5 S1 zuerst (Migration), dann S3, S4, S5, S6.

### 8.1 Signaturen S1 – Domäne (`W/Domain/Wms/Devices/`)

```csharp
// Namensraum Helios.Modules.Warehouse.Domain.Wms.Devices
public enum ScanFunction { AddSerials = 1, StoreIn = 2, Dispose = 3, TransferOut = 4, TransferIn = 5, OrderIssue = 6, OrderReceipt = 7 }
public enum ScanSymbology { Code128 = 1, Code39 = 2, QrCode = 3, DataMatrix = 4, Other = 9 }
public enum ScanVerdict { Added = 1, QuantityRequired = 2, ConfirmationRequired = 3, TargetSet = 4, ItemSelected = 5, Duplicate = 6, Rejected = 7 }
public enum ScanConfirmation { None = 0, Overbooking = 1, ForeignItem = 2 }
public enum OrderLineState { Open = 1, Complete = 2, Over = 3, Foreign = 4, Committed = 5 }

public readonly record struct ScanDraftId(Guid Value) : IGuidStronglyTypedId<ScanDraftId>;
public sealed class ScanDraft : AggregateRoot<ScanDraftId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    public Guid UserId { get; } public ScanFunction Function { get; } public Guid? OrderId { get; } public Guid? TaskId { get; }
    public Guid? ClientId { get; } public Guid? ItemId { get; } public Guid? TargetLocationId { get; } public string TargetCode { get; }
    public IReadOnlyList<ScanDraftLine> Lines { get; } public uint Version { get; }
    public static ScanDraft OpenFree(ScanDraftId id, Guid userId, ScanFunction function);                         // 1–5
    public static ScanDraft OpenForTask(ScanDraftId id, Guid userId, ScanFunction function, Guid orderId, Guid taskId);   // 6, 7
    public bool SelectItem(Guid clientId, Guid itemId);                                  // nur AddSerials; ein Wechsel leert die Liste (WR-S40)
    public bool SelectClient(Guid clientId);                                             // nur AddSerials; nur der Lagerkunde, Artikel und Liste fallen weg (WR-S40)
    public bool HasScan(Guid scanId);
    public bool HasSerial(string code);
    public ScanDraftLine? FindQuantityCode(string code, Guid? sourceLocationId);         // WR-S21 je Quellfach (WR-S29)
    public ScanDraftLine AddLine(Guid scanId, string code, Guid? serialId, Guid itemId, bool isSerial, decimal quantity,
        bool isForeign, bool overbookingConfirmed, DateTimeOffset at, int maxLines,
        Guid? sourceLocationId = null, string? sourceCode = null);                       // WR-S21, WR-S28, WR-S29
    public void AssignSource(Guid lineId, Guid sourceLocationId, string? sourceCode);    // Zeile ohne Quelle erhält das gewählte Fach (WR-S29)
    public void SetQuantity(Guid lineId, decimal quantity);                              // WR-S21, WR-S22: nur beim erneuten Scan, keine eigene Route (C-097)
    public void RemoveLine(Guid lineId);
    public void RemoveItem(Guid itemId);                                                 // WR-S26
    public void SetTarget(Guid locationId, string code);                                 // WR-S25
    public int CommitBatch();                                                            // WR-S37; Anzahl der zugeordneten Zeilen
    public int UncommittedCount { get; }
    public decimal ScannedQuantity(Guid itemId);
}
public sealed class ScanDraftLine : Entity<Guid>, ITenantScoped, ITenantStamp
{
    public ScanDraftId DraftId { get; } public int LineNumber { get; } public Guid ScanId { get; } public string Code { get; }
    public Guid? SerialId { get; } public Guid ItemId { get; } public bool IsSerial { get; } public decimal Quantity { get; }
    public bool IsForeign { get; } public bool OverbookingConfirmed { get; } public Guid? TargetLocationId { get; } public string TargetCode { get; }
    public Guid? SourceLocationId { get; } public string SourceCode { get; }           // Quellfach (WR-S29); SourceCode leer ohne Quelle, langer Pfad vorne gekürzt
    public int? BatchNumber { get; } public DateTimeOffset ScannedAt { get; }
}

public enum BarcodeMatchKind { Contains = 1, LastSegmentStartsWith = 2 }
public enum BarcodeTransform { None = 0, SecondSegmentAndTwo = 1 }
public sealed class BarcodeRule : AuditableEntity<Guid>, ITenantScoped, ITenantStamp
{
    public Guid? ClientId { get; } public int SortOrder { get; } public BarcodeMatchKind MatchKind { get; } public string Pattern { get; }
    public BarcodeTransform Transform { get; } public bool IsActive { get; } public string Note { get; }
    public static BarcodeRule Create(Guid id, Guid? clientId, int sortOrder, BarcodeMatchKind kind, string pattern, BarcodeTransform transform, string note);
    public void Change(Guid? clientId, int sortOrder, BarcodeMatchKind kind, string pattern, BarcodeTransform transform, bool isActive, string note);
}
// ScannerProfile entfällt (Abgleich 26.11.2026): Standort in WmsUserSetting von Teil 1 (WK 3.12), gelesen über IWmsUserSettings

// Rules/ (rein, ohne Datenzugriff; 4.7)
public sealed record LocationCodeParts(string Warehouse, string Floor, string Rack, string Bin);
public sealed record BarcodeRuleData(Guid Id, Guid? ClientId, int SortOrder, BarcodeMatchKind MatchKind, string Pattern, BarcodeTransform Transform);
public static class ScanText
{
    public const int MaxLength = 200;
    public static string Normalize(string raw, bool removeAllWhitespace);                                   // WR-S10
    public static (string Text, ScanSymbology? Symbology) StripAimPrefix(string text);                      // WR-S11
    public static bool TrySplitLocation(string text, out LocationCodeParts parts);                          // WR-S11, WR-S15
}
public static class ItemNumberRules
{
    public static string? Match(string code, IReadOnlyList<BarcodeRuleData> rules);                         // WR-S12; null = keine Regel
    public static string Transform(string code, BarcodeTransform transform);                                // WR-S12, WR-S14
}
public static class OrderLineRules
{
    public static OrderLineState StateOf(decimal ordered, decimal scanned, bool isForeign);                 // WR-S32
    public static ScanConfirmation NeedsConfirmation(bool isSerial, bool onTask, decimal ordered, decimal scannedBefore,
        decimal scannedAfter, bool overbookingAlreadyConfirmed, bool foreignAlreadyConfirmed);             // WR-S33, WR-S34
}
public static class DraftLimits { public const decimal MinQuantity = 1, MaxQuantity = 9999; public const int MaxLines = 2000; public static bool IsValidQuantity(decimal q); }
```

### 8.2 Signaturen S1 – Anwendung, Persistenz, Routen

```csharp
// W/Application/Wms/Devices/Common/
public static class WmsScannerPermissions
{
    public const string View = "warehouse.wms.scanner.view", Edit = "warehouse.wms.scanner.edit", Delete = "warehouse.wms.scanner.delete";
    public const string SetupView = "warehouse.wms.scannersetup.view", SetupEdit = "warehouse.wms.scannersetup.edit", SetupDelete = "warehouse.wms.scannersetup.delete";
    public static string ForFunction(ScanFunction function);   // 3 → Delete; 1, 2, 4–7 → Edit (WR-S06)
}
public sealed class WmsScannerSettings   // Abschnitt Helios:Warehouse:Wms:Scanner
{
    public int MaxLinesPerDraft { get; set; } = 2000; public int MaxQuantity { get; set; } = 9999; public bool AcceptAimPrefix { get; set; } = true;
    public int OpenDraftNoticeDays { get; set; } = 3;
}
public interface IScanDraftRepository
{
    Task<ScanDraft?> GetAsync(ScanDraftId id, CancellationToken ct = default);
    Task<ScanDraft?> FindOpenAsync(Guid userId, ScanFunction function, CancellationToken ct = default);       // freie Funktionen
    Task<ScanDraft?> FindForTaskAsync(Guid taskId, ScanFunction function, CancellationToken ct = default);   // Aufträge
    Task<(IReadOnlyList<ScanDraft> Items, int Total)> SearchOpenAsync(ScanFunction? function, Guid? userId, int skip, int take, CancellationToken ct = default);
    void Add(ScanDraft draft); void Remove(ScanDraft draft);
}
public interface IBarcodeRuleRepository { Task<IReadOnlyList<BarcodeRuleData>> ListActiveAsync(Guid? clientId, CancellationToken ct = default);
    Task<IReadOnlyList<BarcodeRule>> ListAllAsync(CancellationToken ct = default); Task<BarcodeRule?> GetAsync(Guid id, CancellationToken ct = default);
    void Add(BarcodeRule rule); void Remove(BarcodeRule rule); }
// IScannerProfileRepository entfällt (IWmsUserSettings von Teil 1, WK 6.6)
// IScanClassifier, ScanInput, ScanContext, ScanClass, IScanFunctionPolicy: 6.2
public sealed record ScanRequest(Guid ScanId, string Text, string? Symbology, decimal? Quantity, ScanConfirmation Confirm,
    Guid? SourceLocationId = null);                                                    // gewähltes Quellfach nach «Aus welchem Fach?» (WR-S29)
public sealed record ScanDecision(ScanVerdict Verdict, string? Rule, string Message, ScanConfirmation Confirmation, decimal? SuggestedQuantity,
    ScanLinePlan? Line = null, ScanTargetPlan? Target = null, IReadOnlyList<ScanSourceDto>? Sources = null);
    // NeedsSource(message, sources): ConfirmationRequired ohne Art der Bestätigung, Regel ScanSourceChoice.Rule = "wms.scanner.source_choice" (WR-S29)
// ScanSourceChoice (Common/): Rule "wms.scanner.source_choice", SourceWithoutStock "wms.scanner.source_without_stock", MaxSources = 200

// W/Application/Wms/Devices/Drafts/  (Routen W/Api/Wms/Devices/Drafts/ScannerDraftsController.cs, [Route("api/v1/warehouse/wms/scanner")])
public sealed record ScanDraftDto(Guid Id, ScanFunction Function, Guid? TaskId, string Title, Guid? ClientId, string ClientName, Guid? ItemId, string ItemName,
    string TargetCode, IReadOnlyList<ScanDraftItemDto> Items, bool CanComplete, int UncommittedCount, DateTimeOffset UpdatedAt, uint Version);
public sealed record ScanDraftItemDto(Guid ItemId, string ItemNumber, string ItemName, bool IsSerial, decimal? Ordered, decimal Scanned, OrderLineState State,
    IReadOnlyList<string> LocationHints, string Dimensions, string Color, string Material, IReadOnlyList<ScanDraftLineDto> Lines);
public sealed record ScanDraftLineDto(Guid Id, string Code, decimal Quantity, string TargetCode, bool IsCommitted) { public string SourceCode { get; init; } }   // «aus Fach …» (WR-S29)
public sealed record ScanResultDto(ScanVerdict Verdict, string? Rule, string Message, ScanConfirmation Confirmation, decimal? SuggestedQuantity, ScanDraftDto Draft)
    { public IReadOnlyList<ScanSourceDto> Sources { get; init; } }                     // Fächer der Rückfrage, höchstens 200, sonst leer (WR-S29)
public sealed record ScanSourceDto(Guid LocationId, string Code, decimal Quantity);    // Fach, Platzcode (sonst Pfad), Bestand
public sealed record ScanCompletionDto(Guid BookingId, bool Booked, bool AlreadyBooked, int MovementCount, int Created, IReadOnlyList<ScanIssueDto> Issues);
public sealed record ScanIssueDto(int LineNumber, string Code, string ItemNumber, string Rule, string Message);
public sealed record ScannerContextDto(string DisplayName, int? PersonnelNumber, string OrderGroup /* Standort, Teil 1 */, IReadOnlyList<string> Permissions,
    string EnvironmentLabel, IReadOnlyList<ScanDraftSummaryDto> OpenDrafts);
public sealed record ScanDraftSummaryDto(Guid Id, ScanFunction Function, Guid? TaskId, int LineCount, DateTimeOffset UpdatedAt);

GetScannerContext : IQuery<ScannerContextDto>                                                              // GET context
OpenScanDraft(ScanFunction Function) : ICommand<ScanDraftDto>                                              // POST drafts (nur 1–5)
GetScanDraft(Guid DraftId) : IQuery<ScanDraftDto>                                                          // GET drafts/{id} (nur eigene)
SubmitScan(Guid DraftId, Guid ScanId, string Text, string? Symbology, decimal? Quantity, ScanConfirmation Confirm,
    Guid? SourceLocationId = null) : ICommand<ScanResultDto>                                               // POST drafts/{id}/scans (WR-S29)
// entfallen nach C-097 (A-153): ListMyScanDrafts (GET drafts/mine; offene Listen in GET context), SetScanLineQuantity (PUT drafts/{id}/lines/{lineId}; Menge nur über erneuten Scan)
RemoveScanLine(Guid DraftId, Guid LineId) : ICommand<ScanDraftDto>                                         // DELETE drafts/{id}/lines/{lineId}
RemoveScanItem(Guid DraftId, Guid ItemId) : ICommand<ScanDraftDto>                                         // DELETE drafts/{id}/items/{itemId}
CompleteScanDraft(Guid DraftId, Guid BookingId) : ICommand<ScanCompletionDto>                              // POST drafts/{id}/complete
DiscardScanDraft(Guid DraftId) : ICommand                                                                  // DELETE drafts/{id} (Aufträge: über ReleaseScannerOrder)
// Ablauf SubmitScan: Recht der Funktion → eigene Liste → HasScan (WR-S23) → IScanClassifier → IScanFunctionPolicy.EvaluateAsync → AddLine/SetTarget → eine Speicherung
// Ablauf CompleteScanDraft: IScanFunctionPolicy.CompleteAsync (Teil 1 bucht, speichert nicht) → Remove(draft) → eine Speicherung; Issues ≠ leer → nichts gespeichert, Liste bleibt
// Persistenz: W/Infrastructure/Persistence/Wms/Devices/ ScanDraftConfiguration, ScanDraftLineConfiguration, BarcodeRuleConfiguration (Indizes 3.2),
//   Repositories, ScanClassifier : IScanClassifier; Registrierung AddWmsScannerFoundation() (Repositories, Klassifizierer, Einstellungen)
```

### 8.3 Signaturen S3 und S4

```csharp
// S3 – W/Application/Wms/Devices/Orders/   (Controller W/Api/Wms/Devices/Orders/ScannerOrdersController.cs)
public sealed record ScannerOrderDto(Guid TaskId, Guid OrderId, string OrderNumber /* «<Nr>-M<Etappe>» */, string ClientName, DateOnly Date, string Remarks,
    bool InProgress, bool IsMine, string? LockedByName);
public sealed record ScannerOrderLinesDto(Guid TaskId, string Title, bool IsMine, IReadOnlyList<ScanDraftItemDto> Items);
ListScannerOrders(WmsOrderDirection Direction) : IQuery<IReadOnlyList<ScannerOrderDto>>                    // GET orders?direction=; IWmsDeviceOrders.ListAsync (Standort liest Teil 1); WR-S30
GetScannerOrderLines(Guid TaskId, WmsOrderDirection Direction) : IQuery<ScannerOrderLinesDto>              // GET orders/{taskId}/lines?direction=
AcceptScannerOrder(Guid TaskId, WmsOrderDirection Direction) : ICommand<ScanDraftDto>                     // POST orders/{taskId}/accept; IWmsDeviceOrders.AcceptAsync + ScanDraft.OpenForTask, eine Speicherung (WR-S31)
ReleaseScannerOrder(Guid TaskId, WmsOrderDirection Direction) : ICommand                                  // POST orders/{taskId}/release; Liste verwerfen + ReleaseAsync (WR-S38)
CommitReceiptBatch(Guid DraftId) : ICommand<ScanDraftDto>                                                 // POST drafts/{id}/batches (WR-S37)
internal sealed class OrderIssuePolicy : IScanFunctionPolicy     // Function = OrderIssue; WR-S29, WR-S32 bis WR-S36; Abschluss → WmsBookingKind.OrderIssue
internal sealed class OrderReceiptPolicy : IScanFunctionPolicy   // Function = OrderReceipt; WR-S34 bis WR-S37; Abschluss → WmsBookingKind.OrderReceipt
// Registrierung AddWmsScannerOrders()

// S4 – W/Application/Wms/Devices/Functions/ und …/Info/   (Controller W/Api/Wms/Devices/Functions/ScannerFunctionsController.cs, …/Info/ScannerInfoController.cs)
public sealed record ScannerOptionDto(Guid Id, string Label);
public sealed record ScannerInfoDto(string Kind /* code, bin, unknown */, string Message, ScannerItemCardDto? Item, string? SerialNumber, string? LocationCode,
    IReadOnlyList<ScannerBinItemDto> BinItems);
public sealed record ScannerItemCardDto(Guid ItemId, string Number, string Name, string ClientName, string Dimensions /* B/L/H */, string Color, string Material, bool HasPicture);
public sealed record ScannerBinItemDto(ScannerItemCardDto Item, decimal Quantity, IReadOnlyList<string> SerialNumbers);
ListScannerClients : IQuery<IReadOnlyList<ScannerOptionDto>>                                              // GET clients
ListScannerGroups(Guid ClientId) : IQuery<IReadOnlyList<ScannerOptionDto>>                                // GET clients/{id}/groups
ListScannerItems(Guid GroupId, string? Search) : IQuery<IReadOnlyList<ScannerOptionDto>>                  // GET groups/{id}/items?search=; nur mit Seriennummern, höchstens 500 (A-159)
SelectScannerItem(Guid DraftId, Guid ClientId, Guid? ItemId) : ICommand<ScanDraftDto>                     // PUT drafts/{id}/item (WR-S40); ItemId leer = nur der Lagerkunde (SelectClient), Guid.Empty abgelehnt
LookupScannerInfo(string Code, string? Symbology) : IQuery<ScannerInfoDto>                                // GET info?code=&symbology= (WR-S44)
GetScannerItemCard(Guid ItemId) : IQuery<ScannerItemCardDto>                                              // GET items/{itemId}
GetScannerItemPicture(Guid ItemId) : IQuery<ScannerPictureResult>                                         // GET items/{itemId}/picture (Datei, 404 ohne Bild)
internal sealed class AddSerialsPolicy : IScanFunctionPolicy      // WR-S12 bis WR-S15, WR-S40; Abschluss → IWmsSerialRegistry.RegisterAsync
internal sealed class StoreInPolicy, DisposePolicy, TransferOutPolicy, TransferInPolicy : IScanFunctionPolicy   // WR-S41 bis WR-S43, WR-S29 (Entsorgen, Umlagern Ausgang); Abschluss → IWmsBookingService
// entfällt nach C-097 (A-153): Anzahl der eigenen offenen Umlagerungs-Ausgänge (GET transfers/open-count, WR-S43)
// Registrierung AddWmsScannerFunctions()
```

### 8.4 Signaturen S2 (Stammdaten)

```csharp
// SA/Domain/Identity/Devices/SignInDevice.cs   Namensraum Helios.Modules.SystemAdmin.Domain.Identity.Devices
public readonly record struct SignInDeviceId(Guid Value) : IGuidStronglyTypedId<SignInDeviceId>;
public sealed class SignInDevice : Entity<SignInDeviceId>   // über Firmen gelesen wie Session; TenantId ausdrücklich
{
    public Guid TenantId { get; } public string Name { get; } public string Model { get; } public string SerialNumber { get; } public string Note { get; }
    public string? SecretHash { get; } public string? EnrollmentCodeHash { get; } public DateTimeOffset? EnrollmentExpiresAt { get; }
    public DateTimeOffset? EnrolledAt { get; } public bool IsBlocked { get; } public DateTimeOffset? LastSeenAt { get; } public UserId? LastUserId { get; }
    public static SignInDevice Create(SignInDeviceId id, TenantId tenantId, string name, string model, string serialNumber, string note, DateTimeOffset now);
    public void Change(string name, string model, string serialNumber, string note);
    public void IssueEnrollmentCode(string codeHash, DateTimeOffset expiresAt);        // ersetzt ein altes Geheimnis erst beim Einrichten
    public bool CanEnroll(string codeHash, DateTimeOffset now);
    public void Enroll(string secretHash, DateTimeOffset now);                          // Code verbraucht
    public void Block(DateTimeOffset now); public void Unblock();
    public void RecordSignIn(UserId userId, DateTimeOffset now);
}
// benannt User.cs:   string? DevicePinHash; DateTimeOffset? DevicePinSetAt; bool DevicePinMustChange; bool HasDevicePin;
//   void SetDevicePin(string pinHash, bool mustChange, DateTimeOffset now); void ClearDevicePin(); bool MaySignInWithPin(DateTimeOffset now, TimeSpan startPinValidity);
// benannt Session.cs: SignInDeviceId? DeviceId; static Session StartOnDevice(SessionId id, UserId userId, TenantId tenantId, string tokenHash, DateTimeOffset now,
//   TimeSpan absoluteLifetime, SignInDeviceId deviceId, string? clientAddress, string? userAgent); SessionEndReason.DeviceBlocked = "device_blocked", PinChanged = "pin_changed"
// benannt Abstractions.cs: AuthOptions + DeviceSessionIdleMinutes = 60, DeviceSessionAbsoluteHours = 12, DevicePinLength = 6, StartPinValidDays = 7,
//   EnrollmentCodeMinutes = 15, RequireRegisteredDevice = true, DeviceSignInPermission = "warehouse.wms.scanner.view";
//   IIdentityStore + FindUsersByAbacusNumberAsync(int number, CancellationToken), FindDeviceBySecretHashAsync(string hash, CancellationToken),
//   FindDeviceByEnrollmentHashAsync(string hash, CancellationToken), GetDeviceAsync(SignInDeviceId id, TenantId companyId, CancellationToken),
//   ListDevicesAsync(TenantId companyId, CancellationToken), AddDeviceAsync(SignInDevice device, CancellationToken), ListOpenSessionsOfDeviceAsync(SignInDeviceId id, CancellationToken)
// benannt SessionAuthenticator.cs: Untätigkeitsgrenze je Sitzung (DeviceId gesetzt → DeviceSessionIdleTimeout)
// benannt SignIn.cs: SessionInfoDto + bool IsDeviceSession, bool MustChangeDevicePin, string DeviceName
// benannt SessionAuthentication.cs: public static class DeviceCookie { Name(bool secure) «__Host-helios_device» / «helios_device»; Append(HttpResponse, string secret, bool secure); string? Read(HttpRequest, bool secure) }

// SA/Application/Identity/Devices/
public static class DevicePinPolicy { public static string? Validate(string pin, int length, int? personnelNumber); }   // WR-S02; null = gültig, sonst Regelname
public sealed record DeviceEnrollmentResult(string DeviceSecret /* nur für das Cookie, nie gespeichert */, string DeviceName, string CompanyName, string EnvironmentLabel);
public sealed record DeviceSignInResult(string SessionToken, SessionInfoDto Session, string RefreshedDeviceSecret);
public sealed record SignInDeviceDto(Guid Id, string Name, string Model, string SerialNumber, string Note, bool IsEnrolled, bool IsBlocked,
    DateTimeOffset? LastSeenAt, string LastUserName, DateTimeOffset? EnrollmentExpiresAt);
public sealed record EnrollmentCodeDto(string Code, DateTimeOffset ExpiresAt);
EnrollSignInDevice(string Code, string? UserAgent) : ICommand<DeviceEnrollmentResult>                         // anonym; POST api/v1/auth/device/enroll
SignInWithPin(int PersonnelNumber, string Pin, string? DeviceSecret, string? ClientAddress, string? UserAgent) : ICommand<DeviceSignInResult>   // anonym; POST api/v1/auth/device/login; WR-S01 bis WR-S06
ChangeDevicePin(string CurrentPin, string NewPin) : ICommand                                                  // POST api/v1/auth/device/pin; beendet andere Gerätesitzungen
SetStartDevicePin(Guid UserId, string NewPin) : ICommand                                                      // Administrator, nicht eigenes Konto; PUT api/v1/system/users/{id}/device-pin
ClearDevicePin(Guid UserId) : ICommand                                                                        // Administrator; DELETE api/v1/system/users/{id}/device-pin
ListSignInDevices : IQuery<IReadOnlyList<SignInDeviceDto>>                                                    // system.devices.view; GET api/v1/system/devices
CreateSignInDevice(string Name, string Model, string SerialNumber, string Note) : ICommand<Guid>               // system.devices.edit; POST api/v1/system/devices
UpdateSignInDevice(Guid Id, string Name, string Model, string SerialNumber, string Note) : ICommand          // PUT api/v1/system/devices/{id}
IssueDeviceEnrollmentCode(Guid Id) : ICommand<EnrollmentCodeDto>                                              // POST api/v1/system/devices/{id}/enrollment-code
BlockSignInDevice(Guid Id) : ICommand · UnblockSignInDevice(Guid Id) : ICommand                              // system.devices.delete; POST …/{id}/block, …/{id}/unblock; Sperren beendet die Sitzungen
// Oberfläche WEB/systemadmin/devices/: Maske «Handgeräte» (Liste: Name, Modell, Geräte-Nr., eingerichtet, gesperrt, zuletzt, Benutzer; Neu, Ändern, Einmalcode, Sperren/Entsperren)
// WEB/systemadmin/users/SetDevicePinDialog.tsx + Knopf «PIN setzen» / «PIN löschen» neben «Passwort setzen» in UsersPage.tsx (nur Administrator)
```

### 8.5 Oberfläche S6 (`WEB/warehouse/wms/scanner/app/`, Einstieg `H/web/scanner.html`)

- **Technik:** React wie die übrige Oberfläche, eigene Wurzel `main.tsx`, gemeinsame Werte aus `web/src/index.css`
  (Farben der Firma, Bordeaux-Akzent), API-Hilfe `web/src/lib/api.ts` (Kopfzeile `X-Helios-Request`,
  `web/src/lib/api.ts:132-144`); keine neuen Pakete. Kamera über die Barcode-Erkennung des Browsers, Töne über
  Web Audio, Vibration über die Geräte-Schnittstelle des Browsers – je nur, wenn vorhanden.
- **Rahmen:** Kopfzeile mit Seitentitel, Benutzername und Band «Test»; Seitenleiste wie heute (Aufträge, Hinzufügen,
  Einlagern, Entsorgen, Umlagern, Lagerinformation, PIN ändern, Abmelden); nur Einträge mit Recht. Untere Leiste mit
  den Knöpfen der Seite in der heutigen Reihenfolge (z. B. «Auslagern» | «Löschen»). Touch-Ziele mindestens 48 px,
  einspaltig, schmale Geräte (360 px).
- **Scanfeld** `ScanField` (gemeinsam für alle Seiten; `useScanInput()` entfällt, Abgleich T3): immer fokussiert, `inputmode="none"` (keine Bildschirmtastatur),
  Abschluss mit Enter oder Tab, erzeugt je Scan eine `scanId`; Symbol «Tastatur» für Eingabe von Hand, Symbol
  «Kamera»; während einer Rückfrage wird ein Scan abgewiesen («Bitte zuerst die Frage beantworten», wie heute
  `IsBusy`, `OrderMoveOutViewModel.cs:302-306`).
- **Seiten:** Gerät einrichten · Anmeldung · Aufträge (Reiter, Liste, aufklappen, Annehmen) · Auftrag Auslagern ·
  Auftrag Einlagern (mit «Zwischenspeichern») · Hinzufügen (Auswahllisten mit Suche) · Einlagern · Entsorgen · Umlagern
  (Reiter) · Lagerinformation · Seriennummern einer Zeile · Artikeldetail. Felder, Beschriftungen, Rückfragen und
  Meldungen nach 2.3 und 4 («Mandant» heisst «Lagerkunde», `GL` 3.3).
- **Version** WR-S52, **Sitzung** WR-S51, **Netz** WR-S50.
- **Betriebsanleitung** `H/docs/betrieb/handscanner.md`: Geräteprofil Zebra und Datalogic (Tastatur, Enter,
  AIM-Kennung, Symbologien), Startadresse, Zertifikat, Einrichten, Stichtag (5.12).

### 8.6 Signaturen S5 (Verwaltung, `W/Application/Wms/Devices/Setup/`, Maske «Handscanner» in `WEB/warehouse/wms/scanner/admin/`)

```csharp
public sealed record BarcodeRuleDto(Guid Id, Guid? ClientId, string ClientName, int SortOrder, BarcodeMatchKind MatchKind, string Pattern,
    BarcodeTransform Transform, bool IsActive, string Note, uint Version);           // Version = xmin des gelesenen Stands (A-160)
// ScannerProfileDto entfällt; Reiter «Scanner-Benutzer» über ListWmsUserSettings und SetWmsUserOrderGroup von Teil 1 (WK 8.4)
public sealed record OpenScanDraftDto(Guid Id, ScanFunction Function, string UserName, string? OrderNumber, int LineCount, DateTimeOffset UpdatedAt, bool IsStale);
ListBarcodeRules : IQuery<IReadOnlyList<BarcodeRuleDto>> · SaveBarcodeRule(Guid? Id, Guid? ClientId, int SortOrder, BarcodeMatchKind MatchKind, string Pattern,
    BarcodeTransform Transform, bool IsActive, string Note, uint ExpectedVersion = ScannerSetupLimits.NoVersion) : ICommand<Guid>
    · DeleteBarcodeRule(Guid Id, uint ExpectedVersion) : ICommand    // Löschen weich
// Versionsmarke (A-160): beim Ändern und Löschen Pflicht (Validator, NoVersion = 0 heisst «keine Marke»), der Handler vergleicht streng;
//   abweichend oder fehlend → 409 ScannerSetupRuleNames.RuleChanged = "wms.scanner.barcode_rule_changed", Text «Die Regel wurde inzwischen
//   geändert. Bitte neu laden.»; beim Anlegen ohne Bedeutung. PUT rules/{id} mit «version» im Körper (BarcodeRuleRequest.Version), DELETE rules/{id}?version=
TestBarcodeRules(string Code, Guid? ClientId) : IQuery<string?>          // zeigt das Ergebnis von ItemNumberRules.Match für einen Beispielcode
ListOpenScanDrafts(ScanFunction? Function, int Page, int PageSize) : IQuery<PagedResult<OpenScanDraftDto>> · DiscardOpenScanDraft(Guid Id) : ICommand   // Aufträge: Sperre frei über Teil 1
ListScannerSetupClients : IQuery<IReadOnlyList<WmsClientOption>> · ListLockedScanTasks(int Page, int PageSize) : IQuery<PagedResult<LockedScanTaskDto>>
    · ReleaseScanTaskLock(Guid TaskId, WmsDirection Direction) : ICommand   // gesperrte Etappen ohne Scanliste freigeben (F-S9)
// Routen api/v1/warehouse/wms/scanner/setup/: rules (GET, POST), rules/{id} (PUT, DELETE ?version=), rules/test (POST), clients (GET), drafts (GET),
//   drafts/{id} (DELETE), locks (GET), locks/{taskId}/{direction} (DELETE); …/setup/profiles entfällt; Rechte warehouse.wms.scannersetup.view/.edit/.delete
// Maske «Handscanner»: Reiter «Barcode-Regeln», «Scanner-Benutzer» (Benutzerauswahl der Stammdaten, Standort über Teil 1), «Offene Scanlisten»;
//   Barcode-Regeln: bei 409 (oder 404) schliesst der Dialog, die Maske meldet es, lädt neu und sperrt Ändern und Löschen bis zur frischen Liste (A-160)
// Übernahme: IMP/WmsScannerUserCheck.cs (wms-scanner-users, nur Bericht), IMP/WmsBarcodeRuleImport.cs (wms-barcode-rules), IMP/WmsScanDraftCheck.cs (wms-scan-drafts-check)
```

### 8.7 Tests (Pflicht je Paket)

S1: reine Regeln 4.7, Scanliste (Dubletten, Grenzen, Zwischenspeichern), Wiederholung mit `ScanId`, Abschluss alles
oder nichts mit Ersatz-Umsetzungen der Teil-1-Verträge. S2: PIN-Regeln, Sperre nach Fehlversuchen gemeinsam mit
dem Passwort, Gerät nicht eingerichtet/gesperrt, Einmalcode abgelaufen/verbraucht, Untätigkeitsgrenze der
Gerätesitzung, Personal-Nr. doppelt. S3: Überbuchen (Serien- und Mengenartikel), Fremdartikel, fremde Sperre,
Einlagern ohne Fach. S4: Zustände je Funktion (über Teil-1-Ersatz), Artikelnummer-Regeln in «Hinzufügen». S5:
Übernahme mit Bericht. S6: Typprüfung (`npx --no-install tsc --noEmit`).

### 8.8 Was der Koordinator zusammenführt (W4: S2; W5: übrige)

- Nach W5 eine Migration des `WarehouseDbContext` zusammen mit Teil 4 (drei Tabellen von S1: `wms_scan_drafts`,
  `wms_scan_draft_lines`, `wms_barcode_rules`; `GL` 7.3); nach W4 die Migration im `SystemAdminDbContext` `DeviceSignIn`
  (Tabelle, drei Spalten, `device_id` mit Index; S2).
- `W/Infrastructure/DependencyInjection.cs`: `AddWmsScannerFoundation()`, `AddWmsScannerOrders()`,
  `AddWmsScannerFunctions()`, `AddWmsScannerSetup()`; Einstellungen `Helios:Warehouse:Wms:Scanner` und neue Werte in
  `Helios:Auth` in `src/Helios.Api/appsettings.json`.
- `MenuCatalog.cs` und `menu.json`: `["WmsScanner"] = "warehouse.wms.scanner"` (kein Menüeintrag am Desktop, nur
  Rechte), `["WmsScannerSetup"] = "warehouse.wms.scannersetup"`, `["SignInDevices"] = "system.devices"`; `screens.tsx`:
  `WmsScannerSetup`, `SignInDevices`.
- `H/web/vite.config.ts`: zweiter Einstieg `scanner.html` (`build.rollupOptions.input`); Auslieferung `scanner.html`
  ohne Zwischenspeicher.
- `IMP/Program.cs`: drei Befehle aus 7.2 (`wms-scanner-users`, `wms-barcode-rules`, `wms-scan-drafts-check`). Projektverweise: keine neuen.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Was | Begründung | Beleg |
|---|---|---|---|
| W-S01 | Einstellungsseite mit Sonder-Personalnummer, Eingabe der Server-Adresse, `url.txt` | Adresse kommt aus Geräteverwaltung/Lesezeichen; Sicherheitslücke | `LoginViewModel.cs:66-69`; `SettingsPage.cs:55-112`; `APP/App.cs:24-33` |
| W-S02 | Download der Verbindungszeichenfolge, `SqlConnection` auf dem Gerät | ersetzt durch die HTTP-Schnittstelle | `WebClient.cs:16-84` |
| W-S03 | Schalter «Test/Produktiv Datenbank» auf der Anmeldeseite | getrennte Installationen (WR-S53) | `LoginPage.cs:54-69` |
| W-S04 | APK-Versionsdatei, Download und Installation, zwei Pakete je Hersteller | Web-App (WR-S52) | `LoginViewModel.cs:122-145`; `FileOpener.cs:15-63` |
| W-S05 | Verfügbarkeit, Lagerumstrukturierung (Holmen hinzufügen, Höhe, entfernen), Palette, `RemovePage`, `WarehousePromptPage`, `AlertPage`; Prozeduren `…GetWarehouseFloorRackBin`, `…SaveWarehouseFloorRackBin` | versteckt oder ohne Logik; Fächer anlegen bauen Teil 1/2 (Fachgenerator) | `APP/AppShell.cs:1122-1132`; nach A27 2 |
| W-S06 | Vorlagenreste `AboutPage`, `ItemsPage`, `NewItemPage`, `MockDataStore`; leere Offline-Hüllen `DataUtil` | ohne Funktion | nach A27 2, 4 |
| W-S07 | feste Wartezeit 5 s vor dem Entsorgen | ohne Zweck erkennbar | `GetData.cs:594` |
| W-S08 | Druckauftrag «Lager\Smart Device Journal» je Buchung | heute vermutlich ohne Drucker (VF-S13); Beleg auf Abruf; F-S6 | `SP/usp_RPLL_SetQueue.sql:38-53` |
| W-S09 | Schalter «Continious Scan» in der App | Einstellung des Geräteprofils | `SettingsPage.cs:49-53`; `ScannerService.cs:221-251` |
| W-S10 | Abschalten des Triggers über `xst_TriggerExecution` | keine Trigger in Helios | `SP/usp_WMS_SD_ORDE_SaveOrderStatus.sql:31-33`, `:123` |
| W-S11 | `usp_WMS_SD_ORDE_DeleteOrderStatus` | kein Aufrufer | `COV` (`uncoveredNames`) |
| W-S12 | Anlage-Nr. (`@strAssetNo`) am Scanner | in der Datenbank vorbereitet, von der App nie übergeben; das Feld hält Teil 1 | `SP/usp_WMS_SD_ORDE_SaveTrtOrderTask.sql:27-28`; `GetData.cs:412-446` |
| W-S13 | doppelter Anmeldeaufruf bei Misserfolg | ohne Wirkung | `LoginViewModel.cs:84-92` |
| W-S14 | Befehl «Menge ändern» (`ChangeAmountCommand`) | in keiner Seite gebunden; die Menge ändert sich nur über einen erneuten Scan (WR-S21); Route `PUT drafts/{id}/lines/{lineId}` entfällt (C-097, A-153) | `OrderMoveOutViewModel.cs:132-141`; `MoveInViewModel.cs:125-135` |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Original | Nachbau | Regel |
|---|---|---|---|
| B-S01 | Scanlisten nur im Speicher; Auftrag erst beim Verlassen gespeichert | jeder Scan sofort auf dem Server | WR-S20 |
| B-S02 | Meldungen fassen Ursachen zusammen («bereits an Lager» auch bei unbekannt) | Meldung je Ursache | WR-S24 |
| B-S03 | ungültige Zeilen still verworfen, `success` | alles oder nichts, Fehler je Zeile, Vorgangsschlüssel | WR-S27 |
| B-S04 | Platzcode ohne Prüfung, Absturz bei kurzem Code | Fach muss auflösen | WR-S15 |
| B-S05 | Umformung trifft auch Seriennummern | nur Artikelnummern | WR-S14 |
| B-S06 | `ima`/`uzh` fest im Code, auf Buchungsseiten still verworfen | Regeln als Daten je Lagerkunde, Ändern und Löschen mit Versionsmarke (A-160); bekannte Codes gehen vor | WR-S12, WR-S13 |
| B-S07 | Kamera erkennt QR/DataMatrix nicht | alle vier Formate mit Symbologie | WR-S16 |
| B-S08 | Einlagern auf Auftrag ohne Annehmen und ohne Prüfung | wie Auslagern | WR-S31, WR-S35 |
| B-S09 | «SN Löschen» nur ganzer Artikel | Zeile oder Artikel | WR-S26 |
| B-S10 | Auftragsliste unsortiert | nach Datum und Nummer | WR-S30 |
| B-S11 | Fremdartikel beim Einlagern ohne Rückfrage | mit Rückfrage | WR-S34 |
| B-S12 | keine Prüfung der Sperre beim Buchen | nur der Sperrinhaber | WR-S36 |
| B-S13 | nicht zwischengespeicherte Einlager-Scans gehen verloren | Abschluss erst ohne offene Zeilen | WR-S37 |
| B-S14 | jede Ausnahme «Timeout» | Fehler mit Ursache, Wiederholung mit Kennung | WR-S50 |
| B-S15 | APK-Update vom eigenen Server ohne Prüfsumme | Web-App lädt sich neu | WR-S52 |
| B-S16 | Test/Produktiv per Schalter | getrennte Installationen | WR-S53 |
| B-S17 | Anmeldung mit Personal-Nr. ohne Passwort, Sitzung ohne Ende | Personal-Nr. + PIN auf registriertem Gerät, Sitzung mit Ende | WR-S01 bis WR-S05 |
| B-S18 | keine Rechte | drei Rechte am Gerät | WR-S06 |
| B-S19 | Ort eines Mengenartikels aus der Artikelcode-Zeile (`intMappingID`) | Fach am Gerät gewählt («Aus welchem Fach?»), Menge je Fach geprüft, der Abschluss bucht genau daraus (A-159) | WR-S29 |

Vorschlag für das Register: B-S17/B-S18 als A-Eintrag «Anmeldung am Handscanner», W-S01 bis W-S13 als D-Einträge,
F-S1 bis F-S9 als C-Einträge (nach dem Entscheid).

---

## 10. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; je mit vorläufiger Annahme, nach Wichtigkeit.

| Nr. | Frage | Warum | Vorläufige Annahme |
|---|---|---|---|
| F-S1 (= `GL` F-3) | Ist eine **Web-App im Browser** des Handgeräts recht (Scan als Tastatureingabe, Kamera als Ersatz), oder wird eine installierte Android-App verlangt? | Umsetzung, Verteilung | Web-App (E-S1) |
| F-S2 (= `GL` F-4) | **Geräte:** Wie viele Zebra- und Datalogic-Geräte welcher Modelle und Android-Versionen sind im Einsatz, gibt es eine Geräteverwaltung (MDM), und sind Windows-CE-Geräte (Psion mit RFID) noch in Gebrauch? | Scanprofil, Test, Einrichtung | nur Android-Geräte beider Hersteller, Einrichtung über deren Werkzeuge; keine Windows-CE-Geräte, kein RFID |
| F-S3 (= `GL` F-5) | **Anmeldung:** Genügt Personal-Nr. plus 6-stellige PIN (Start-PIN vom Administrator, bei der ersten Anmeldung zu ändern), Sitzung 60 Minuten ohne Aktivität, höchstens 12 Stunden? Gibt es Personalausweise mit Strichcode, die statt der Eingabe gescannt werden könnten? | heute bucht, wer die Nummer kennt | ja; ohne Ausweis-Scan |
| F-S4 | **Gerätebindung:** Dürfen nur vom Administrator eingerichtete Geräte buchen (einmal je Gerät ein Code)? | zweiter Schutz neben der PIN; Aufwand bei der Einführung | ja (`RequireRegisteredDevice = true`) |
| F-S5 | **Etiketten-Sonderregeln:** Welche Lagerkunden haben Etiketten mit «ima», «uzh» oder Endung «87…»/«71…» (Artikelnummer statt Seriennummer)? | Zuordnung der Regeln (A27 O5) | Regeln gelten wie heute für alle Lagerkunden, bis sie zugeordnet sind |
| F-S6 | **Druck je Scannerbuchung:** Wird der Ausdruck «Smart Device Journal» heute benutzt? Nach dem Code erhält er vermutlich keinen Drucker (VF-S13). | Druckwarteschlange 19'452 Zeilen | kein automatischer Druck; Beleg je Buchung auf Abruf in Helios |
| F-S7 | **Standort der Scanner-Benutzer:** Heute steht er im WMS im Benutzerfeld «Kaderstufe» und filtert die Auftragsliste; der Wert «IET» zeigt alle Daten. Bleibt das so (Standort je Benutzer), und wofür steht «IET»? | Auftragsliste | Standort je Benutzer wie heute (`wms_user_settings` von Teil 1); «IET» bleibt ein Standort ohne Datumsgrenze (`WK` WR-52) |
| F-S8 (= `GL` F-11) | **ERP-Handscanner:** Wird Mietmaterial des ERP-Lagers heute noch gescannt (`XSStockSD`, `SDsp2_*`)? | widerspricht möglicherweise C-080 | nein; Erweiterung über `IStockBookingService` vorbereitet (6.4) |
| F-S9 | **Sperre lösen:** Wer darf eine angenommene Etappe freigeben, wenn der Bearbeiter fehlt (heute nur über die Datenbank möglich)? | Betrieb | Lagerleitung in der Desktop-Maske (Recht «Löschen» der Maske «Handscanner») |

Annahmen, die nicht gefragt werden (bei der Abnahme zu bestätigen): Auftrags-Einlagerung erst nach «Annehmen»
(B-S08); Abschluss alles oder nichts (B-S03); offene Zwischenstände werden vor dem Stichtag in XS:Lager abgeschlossen
(`GL` 5); Verfügbarkeit, Lagerumstrukturierung und Palette werden nicht gebaut (W-S05); Texte bleiben deutsch.

---

## Quellen

Für diesen Entwurf gelesen: `GL` vollständig; `GP` vollständig; `KE` Kopf, Gliederung, 6.6; `LE` 6.6, 8.3, 8.4
(Signaturen); `ME` Fundstellen `IRentSerialNumbers`; `_auftrag-bau.md` (Welle 8, Lager-Wellen, Muster für Ports, harte
Regeln); `V` Fundstellen S-3; `Reg.` A-010 bis A-017, C-006, C-009, C-070 bis C-089, D-Einträge; `A27` vollständig.
`APP/`: `App.cs`, `Constants.cs`, `AppShell.cs` (Menü), `DataAccess/GetData.cs`, `WebClient.cs`, `DataValues.cs`,
`Enums/*`, `ViewModels/LoginViewModel.cs`, `OrderViewModel.cs`, `OrderMoveOutViewModel.cs`, `OrderMoveInViewModel.cs`,
`AddViewModel.cs`, `MoveInViewModel.cs`, `ScannerViewModel.cs`; Fundstellen in `MoveOutViewModel.cs`,
`TransferOutViewModel.cs`, `TransferInViewModel.cs`, `WarehouseInfoViewModel.cs`, `SearchViewModel.cs`,
`ItemDetailViewModel.cs`; Beschriftungen der `Views/*`. `DROID/Services/ScannerService.cs`. `SP/`:
`SDsp_SYST_Authenticate`, `usp_WMS_SD_ORDE_GetOrderList`, `…SaveOrderStatus`, `…DeleteOrderStatus`,
`…GetOrderDetailList`, `…SaveTrtOrderTask`, `usp_WMS_SD_WARE_CheckSerialNoInfo`, `…GetItemID`, `…GetMoveInInfo`,
`…GetMoveOutInfo`, `…GetItemPicture`, `…GetItemInfo`, `…GetBinInfo`, `…GetClientGroupItem`, `…SaveItemSerialNumber`,
`…SaveMoveIn` (Ausschnitte), Fundstellen in `…SaveMoveOutOrder`, `…SaveMoveInOrder`, `…SaveRelocate*`, `usp_RPLL_SetQueue`.
`TBL/`: `tblItemSerialNo`, `tblItemSerialNoJournal`, `xst_trtWMSOrderTask`, `xst_trtWMSOrderTaskMoveIn`, `tblUser`
(Kopf). `TRG/utr_ORDE_UpdOrderTask` (Fundstellen). `WRAW/index_size_stats.json`, `unique_constraints.json`,
`foreign_keys.json`; `COV`. `SDCS/clsBusinessLogic.cs`, `frmMain.cs` (Fundstellen). `EXP`. Helios: `SA/Api/SystemAdminApi.cs`,
`SA/Api/AuthController.cs` (Routen), `SA/Api/SessionAuthentication.cs` (Fundstellen), `SA/Domain/Identity/Session.cs`,
`User.cs` (Mitglieder), `SA/Application/Identity/Abstractions.cs`, `SignIn.cs` (Kopf), `SA/Application/Navigation/MenuCatalog.cs`
(Rechte), `src/Helios.Api/Program.cs`, `W/**` (nur Gerüst), `src/Helios.Shared/Helios.Shared.Domain/Abstractions/ICurrentUser.cs`,
`web/package.json`, `web/vite.config.ts`, `web/src/App.tsx`, `web/src/lib/api.ts` (Fundstelle), `IMP/IdentityImporter.cs`
(Fundstellen).

Nicht geöffnet: `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`,
`output/sys/**/applications.json`, `APP/DataAccess/ConnectionString.cs` und die Verbindungsdateien der App.
