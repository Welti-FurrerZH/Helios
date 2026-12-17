# Gliederung «WMS» (XS:Lager): Erhebung und Zuschnitt der Baupläne

Stand: 26.11.2026 (Erhebung; zuletzt nachgeführt 17.12.2026, § 7.7). Erhebung für den Bereich `Wms` des Moduls `Helios.Modules.Warehouse`
(`docs/geschaeft/warehouse-gesamtplan.md` 1.2, Zeilen 81-84). Nur gelesen: Datenbank-Exporte, Masken-Exporte,
dekompilierter Code, Analysen und Helios-Code; keine Datenbank, kein Netzwerk, keine Netzlaufwerke. Am selben Tag
gegengeprüft gegen die fünf Teilentwürfe und `GP` (§ 7 Bauwellen, § 8 Fragen, § 9 Änderungen an den Entwürfen).

**Vorrang.** Der Gesamtplan Lager (`GP`) geht dieser Gliederung vor (Aufbau des Moduls, Eigentum der Tabellen,
Ports). Verbindlich sind die Entscheide im Register: C-079 (das WMS wird vor der Einführung in Helios gebaut,
XS:Lager läuft bis zum Stichtag unverändert gegen XS:Dispo, keine Übergangsbrücke), C-080 (gescannt wird im WMS,
die Scanner gehören zum WMS), C-081 (Kundenlager ganz übernehmen) (`H/docs/abweichungen-vom-original.md:231-233`).
Ziel des Auftraggebers: alles in einem System; Helios ersetzt am Stichtag XS:Dispo **und** XS:Lager, die Daten
beider Datenbanken gehen in die eine PostgreSQL-Datenbank von Helios.

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen;
[Unbekannt] = aus dem Material nicht entscheidbar; «nach A25 3.2» = aus der Analyse übernommen, hier nicht erneut
gelesen. Zeilenzahlen stammen aus `INV` (Feld `table_row_counts`); die Kopfzeilen der Tabellenexporte
(`WSQL/tables/<Tabelle>.sql:2`) weichen teils um wenige Zeilen ab (zweite Momentaufnahme, nach A27 8).
**Zugangsdaten:** Konfigurationen, die Anwendungsbeschreibung der SYS-Datenbank, die Datei `p` des Clients, die
Spalten `tblCompanyDepartment.strToken` und `tblUser.strMobilePsw` sowie die heruntergeladene
Verbindungszeichenfolge der App enthalten Zugangsdaten; sie wurden nicht geöffnet bzw. nicht wiedergegeben
(Zugangsdaten vorhanden).

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `WSQL/`, `ESQL/` | `output/db/XS_WMS_DATA_Welti/sql/`, `output/db/XS_ERP_V250_Welti/sql/` |
| `WRAW/` | `output/db/XS_WMS_DATA_Welti/raw/` (Spalten `columns.json`, Grössen `index_size_stats.json`) |
| `WCTX/<Maske>`, `DCTX/<Maske>` | `output/sys/XS_WMS_SYS_Welti/contexts/<Maske>.resolved.xml`, `output/sys/XS_SYS_V250_Welti/contexts/<Maske>.resolved.xml` |
| `WIDX`, `DIDX`, `WCMD` | `output/sys/XS_WMS_SYS_Welti/context_index.json`, `output/sys/XS_SYS_V250_Welti/context_index.json`, `output/sys/XS_WMS_SYS_Welti/commands.json` |
| `CMP`, `COV`, `XLS` | `output/analysis/db_comparison.json` (Vergleich ERP ↔ WMS = `diffs[4]`), `output/analysis/sp_coverage_XS_WMS_DATA_Welti.json`, `output/analysis/excel_connections.json` |
| `INV`, `EINV`, `BINV`, `JOBS` | `output/inventory/XS_WMS_DATA_Welti.json`, `…/XS_ERP_V250_Welti.json`, `…/XS_BOX_DATA.json`, `…/sql_agent_jobs.json` |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `DX/` | `decompiled_x/` |
| `H/` | `helios-erp-v2/` |
| `GP`, `LE`, `KE`, `ME`, `MS`, `Reg.` | `H/docs/geschaeft/warehouse-gesamtplan.md`, `lager-entwurf.md`, `kundenlager-entwurf.md`, `mietkonto-entwurf.md`, `materialschein-entwurf.md`, `H/docs/abweichungen-vom-original.md` |

Inhalt: Kurzfassung · 1 Was XS:Lager ist und wer es benutzt · 2 Funktionen (Masken, Tabellen, Prozeduren) ·
3 Was das WMS mit dem ERP teilt, Kopplung heute, Ziel in Helios · 4 Gliederung in fünf Teile ·
5 Fragen an den Auftraggeber (Erhebung) · 6 Quellen · 7 Bauwellen WMS · 8 Fragen an den Auftraggeber (zusammengeführt) ·
9 Abgleich der Teilentwürfe.

---

## Kurzfassung

- XS:Lager ist ein **Kontraktlager für externe Lagerkunden** («Mandant», 11 Zeilen): 6 Lagerhäuser mit 3'393
  Fächern, 3'453 Artikel, 37'677 Seriennummern, 6'321 Lageraufträge, 126 Portalkonten [Beobachtet] (`INV`).
- Technisch ist es eine zweite Ausprägung von XS:Dispo: gleicher Startcode, gleiche Anwendungskennung, älterer
  Build ohne eigene Quelldatei; das «WMS» steckt in einer eigenen Masken-Datenbank (75 Masken, 4 nur im WMS) und
  einer eigenen Datenbank (205 Tabellen, davon 46 nur im WMS; 673 Prozeduren, davon 133 nur im WMS; 13 Trigger)
  [Beobachtet] (nach A25 Kurzfassung; `CMP` `diffs[4]`).
- Benutzt wird es über **sechs Wege**: Desktop-Client XSWMS, Kundenportal über die Web-API `wmsapi`, Android-App
  `XSLagerApp` (direkte SQL-Verbindung), Tracking-Schnittstelle, 16 Excel-Mappen, ein nächtlicher Job. Daneben
  liegen ältere Handscanner-Programme (ERP-Lager, Fine Art, RFID) und das eigenständige Box-Tracking mit eigener
  Datenbank `XS_BOX_DATA` (325'641 Zeilen) vor.
- Die Kopplung ans ERP ist einseitig und direkt: 16 Maskenbefehle lesen die ERP-Datenbank, 7 Trigger schreiben
  Aufträge, Etappen, Positionen, Adressen, Funktionen und Dokumente per dynamischem SQL hinein, Schnellerfassung
  und Portal legen Aufträge zuerst im ERP an (`usp_WMS_ORDE_CreateOrder`, `usp_WMS_ORDE_SaveOrder`)
  [Beobachtet] (§ 3.2).
- In Helios entfällt diese Kopplung: Ein Lagerauftrag **ist** ein Helios-Auftrag. Die ERP-Gegenstücke der
  WMS-Aufträge sind mit den ERP-Aufträgen bereits übernommen; aus dem WMS kommen nur die WMS-eigenen Teile dazu
  (Lagerkunden, Kundenartikel, Seriennummern, Kundenartikel-Positionen, Lagerstruktur, Bestände, Portal, Historie)
  [Abgeleitet] (§ 3.3).
- Neu gefunden und für die Entwürfe wichtig: (a) Kundenartikel-Positionen (Artikelgruppen der Art 1) erreichen das
  ERP nie (`WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82`); (b) der Scanner setzt Status 21 «in Bearbeitung»
  und 25 «abgeschlossen», die im ERP «Lagerausgang gebucht» und «disponiert» bedeuten
  (`WSQL/triggers/utr_ORDE_UpdOrderTask.sql:110`); (c) beide Datenbanken liefern Altschlüssel aus demselben
  Zahlenraum (Lagerorte, Artikel, Benutzer), Helios erlaubt je Mandant aber nur einen
  (`H/src/Modules/Helios.Modules.Item/Helios.Modules.Item.Infrastructure/Persistence/Items/ItemConfiguration.cs:85-88`);
  (d) die Seriennummern des ERP-Lagers (104'522, Journal 3,3 Mio.) gehören laut `LE` zum Scanner-Paket und damit
  nach C-080 zum WMS (`LE:765`).
- Gliederung in **fünf Teile**: 1 WMS-Kern (Daten, Buchungen, Lageraufträge, Übernahme), 2 WMS-Masken und
  Auswertungen, 3 Scanner-App, 4 Kundenportal-Schnittstelle, 5 Sendungsverfolgung und Box-Tracking (§ 4).
- Zwölf Fragen an den Auftraggeber, je mit vorläufiger Annahme (§ 5); die wichtigsten: Portal-Frontend
  (wer betreibt es, darf die Schnittstelle neu sein), Erreichbarkeit aus dem Internet, Geräte und Anmeldung der
  Scanner, Abrechnung der Lagerkunden.
- **Abgleich 26.11.2026:** Die fünf Entwürfe sind gegeneinander und gegen `GP` geprüft und berichtigt (§ 9): eine
  Quelle je Tabelle und je Übernahme, Verträge von Teil 1 für die Teile 2 bis 5 (Teil 1 6.6), Rechte nur über Masken,
  einheitliche Exportnamen `WMS_…`. Bauwellen (Stand 08.12.2026, § 7.6): Teil 1 mit WH, TRK, OX und S2 in **W5**; Teil 2,
  3 und 4 in W6; Teil 5 und die Portal-Oberfläche in W7 (die Lager-Welle W4 lief ohne WMS-Pakete). 47 Einträge zu 36
  Fragen zusammengeführt, davon 2 neu (§ 8); Entscheide der Gruppe A vom 08.12.2026 in § 8.

---

## 1. Was XS:Lager ist und wer es benutzt

### 1.1 Einordnung

| Befund | Beleg | Art |
|---|---|---|
| Der Hersteller nennt die Produkte «XS:Dispo» und «XS:Lager»; die ERP-Prozedur für Portalaufträge heisst «Save order in XS:Dispo from XS:Lager» | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:18`; nach A25 2.1 | [Beobachtet] |
| `XSWMS.exe` («XS:Lager», Version 3.4.2935.327) ist das Dispo-Startprogramm mit anderem Namensraum; gleiche `ApplicationKey`, drei Framework-DLLs eines älteren Builds, 0 eigene Quelldateien | nach A25 1.1, 1.3 | [Beobachtet]/[Abgeleitet] |
| Drei Verbindungen: `System` (Masken-Datenbank `XS_WMS_SYS_Welti`), `Data` (`XS_WMS_DATA_Welti`), `ERP` (`XS_ERP_V250_Welti`) | nach A25 1.1 Schritt 6, 1.2 | [Beobachtet] |
| Die WMS-Datenbank ist eine Kopie des ERP-Schemas vom 2022-02-01 mit Erweiterungen: 159 gemeinsame Tabellen, 540 gemeinsame Prozeduren (187 davon abweichend) | `CMP` `diffs[4]`; nach A25 4.1 | [Beobachtet] |
| «Mandant» = Lagerkunde: Maske `CompanyDepartment` heisst im WMS «Mandant», im ERP «Bereich»; `tblCompanyDepartment` 11 Zeilen, Standorte `tblCompanyDepartmentBranch` 12 | `WIDX` (Eintrag `CompanyDepartment`); `WCTX/Dispo:112`; `INV` | [Beobachtet] |
| Der Lagerkunde verweist auf einen ERP-Kunden (`intCustomerID`, Auswahl über die ERP-Verbindung) und trägt die Nummer `intDepNumber` = Kundennummer `intSesamID` = Rollenname im Portal | `WSQL/tables/tblCompanyDepartment.sql:8`, `:26`; `WCTX/CompanyDepartment:100`; `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:195` | [Beobachtet] |
| Gepflegt bis 2026: Prozeduren 2023 (49), 2024 (42), 2025 (6), 2026 (6) geändert; alle 13 Trigger am 2026-02-06 | nach A25 2.2, 5.4 | [Beobachtet] |
| 3'146'064 Zeilen in 205 Tabellen, 83 mit Daten, 122 leer; ohne Bestandshistorie rund 623'000 Nutzzeilen | `INV`; nach A25 2.2 | [Beobachtet]/[Abgeleitet] |

### 1.2 Wer es benutzt (Programme, Wege, Benutzer)

| Weg | Wer | Was | Technik | Umfang / Nutzungsindiz | Beleg |
|---|---|---|---|---|---|
| **Desktop-Client XSWMS** | Innendienst und Lagerleitung | Lagerkunden, Kundenartikel mit Bildern und Seriennummern, Lageraufträge, Schnellerfassung, Lagerstruktur, Preismodell, Portalrechte | WinForms .NET 4.8, Maskenmaschine XS2, SQL Server direkt | 75 Masken, 266 Befehle; Menü `WCTX/Dispo:110-191` | nach A25 1.1, 3.1 |
| **Kundenportal über Web-API `wmsapi`** | Lagerkunden (externe Benutzer) | Benutzer, Adressen, Artikel mit Fotos, Preise, Aufträge anlegen/ändern/löschen, Kostenstellen | ASP.NET Web API 2, OAuth-Passwort-Token, 28 Aktionen in 6 Controllern; ein Auftrag schreibt zuerst ins ERP | `AspNetUsers` 126, `xst_WMSContextAccess` 1'564; das Frontend liegt **nicht** vor | `A24` Kurzfassung, 2.1-2.5, 7 |
| **Android-App `XSLagerApp`** | Lagermitarbeitende | Aufträge aus-/einlagern, Seriennummern erfassen, Einlagern, Entsorgen, Umlagern, Lagerinformation | Xamarin.Forms; lädt eine Verbindungszeichenfolge per HTTP und ruft 23 `usp_WMS_SD_*` direkt über `SqlConnection` auf; Anmeldung mit Personal-Nr. ohne Passwort; Zebra (dekompiliert) und Datalogic (nur Paket) | Seriennummer-Journal 80'382, Lagerjournal 29'159, Löschprotokolle 8'216 (schreiben nur Scannerprozeduren) | `A27` Kurzfassung, 3.1, 5, 8 |
| **Tracking** | unbekannt (vermutlich beim Verladen und Ausliefern) [Abgeleitet] | Sendungsverfolgung je Seriennummer und Auftrag in Stufen | Fassade `clsWMSTrackingApi` (6 `usp_WEBAPI_TR_SD_*`) ohne Controller in `wmsapi`; Host «WMSTracking» nur in der Client-Konfiguration genannt | `tblItemSerialTrackingJournal` 10'665 | `DX/wmsapi/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMSTrackingApi.cs:138-310`; `A24` 7 |
| **Excel-Mappen** | Lagerleitung, Abrechnung [Abgeleitet] | 16 Auswertungen im Ordner `XS_Lager`: Abrechnungsliste, Anzahl Paletten (4), Artikel-Anzahl, Ein-/Auslagerungen, Entsorgung, falsche Umbuchungen, Lagerumschlag, Seriennummern (3), Lagerplatz-Information, reservierte Artikel | direkte Datenbankverbindung, 15 `usp_WMS_*` | – | `XLS:146-241` |
| **Nachtlauf** | – | «WMS save inventory history»: täglich 23:00 Bestand je Lagerkunde, Artikel und Platz festhalten | SQL-Agent-Job, `EXEC usp_WMS_WARE_SaveInventoryHistory` | `xst_trtWMSStockHistoryDetail` 2'522'570, `…Total` 11'268 | `JOBS:115-129` |
| **Druck** | – | Druckauftrag «Smart Device Journal» je Scannerbuchung, Lieferschein WMS (`MaterialscheinWMS.lst`), Etiketten (Seriennummer, Artikelnummer), Infoblatt | Druckwarteschlange, List & Label | `xst_PrintServiceQueue` 19'452 | nach A27 3.4, Konsequenz 11; `A24` 5; `DX/XSWMS/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMS.cs:28-55` |
| **Box-Tracking `XSBoxTracking`** | unbekannt | Gebäude, Mitarbeiter, Aufträge, Boxen verfolgen; Druck von Auftrags- und Box-Berichten | eigenes Programm (2020, mit ConfuserEx verschleiert; nur Methodennamen lesbar), eigene Datenbank `XS_BOX_DATA` (11 Tabellen, 33 Prozeduren, Objekte 2010-2014, Prozeduren zuletzt 2020-02-05); in WMS- und ERP-Prozeduren nirgends genannt | `tblOrderBoxTrace` 318'904, `tblOrder` 2'321, `tblBuilding` 503, `tblEmployee` 369 | `DX/XSBoxTracking/XS/Properties/AssemblyInfo.cs:9`, `:18`; `DX/XSBoxTracking/XSBoxTracking.BusinessLogic/XSBoxTracking/BusinessLogic/clsMasters.cs:18-144`; `BINV` (`objects`, `table_row_counts`) |
| Ältere Handscanner (ERP-Lager) | Lager ERP (Mietmaterial) | Einlagern, Auslagern auf Auftrag, Hilfsmaterial, Entsorgung, Umlagerung, Inventur | `XSStockSD` (2010) und `XSStockSDcs` (2015), WinForms .NET 3.5 (vermutlich Compact Framework für Handgeräte [Abgeleitet]); 15 Prozeduren `SDsp_*`/`usp_WARE_*` der ERP-Datenbank | ERP `xst_trtScannerMove` 69'258 (1,08 GB); `SDsp2_*` bis 2025-01-06 geändert, Aufrufer unbekannt | `DX/Scanner_XSStockSD/XSStockSD/Properties/AssemblyInfo.cs:6`; `DX/Scanner_XSStockSDcs/XSStockSDcs/Properties/AssemblyInfo.cs:11`; `ESQL/tables/xst_trtScannerMove.sql:2`; `ESQL/procedures/SDsp2_WARE_SaveMoveIn.sql:2`; `LE` 6.6 |
| Fine-Art-Scanner `FAWarehouse` | Fine Art | Kundengüter buchen, Inventur | WinForms .NET 3.5; 6 `FAsp_ORDE_*` (nur ERP) | – | `DX/Scanner_FAWarehouse/FAWarehouse/Properties/AssemblyInfo.cs:9`; Fine Art ist ausser Umfang (Entscheid vom 11.11.2026) |
| RFID-Leser `XSCAEN_Reader` | – | Bibliothek für einen CAEN-RFID-Leser am Handgerät Psion WorkAbout Pro | Windows-CE-Bibliothek, keine Prozedur | – | `DX/Scanner_XSCAEN/XSCAEN_Reader/XSStockSD/CAENReader.cs:4-5`; `…/Properties/AssemblyInfo.cs:10` |

[Abgeleitet] Für Helios sind die ersten sieben Zeilen der Umfang des WMS. Box-Tracking, ERP-Handscanner und
RFID-Leser sind ältere oder eigenständige Bestände; ihr Einsatz ist zu klären (Fragen F-4, F-7, F-11). Fine Art
bleibt draussen.

---

## 2. Funktionen

### 2.1 WMS-spezifische Masken

75 Masken in `XS_WMS_SYS_Welti` (150 Dateien = je `*.context.xml` und `*.resolved.xml`). Vergleich mit dem ERP
nach Grösse des Masken-XML: 31 gleich gross, 40 verschieden, 4 nur im WMS; 9 gibt es nur im ERP
[Beobachtet] (`WIDX`, `DIDX`; A25 3.1 zählt nach Inhalt 27 gleich und 44 verschieden). Die meisten Unterschiede
sind Versionsdrift zwischen zwei Ständen derselben Masken; Helios hat die ERP-Fassung gebaut bzw. entworfen
(nach A25, Konsequenz «Maskenstände»). WMS-spezifisch sind:

| Maske (Titel) | Stand | Was nur im WMS ist | Zweck | Daten | Helios |
|---|---|---|---|---|---|
| `CompanyDepartment` («Mandant», im ERP «Bereich») | 2024-09-23 | Speichern als Methode `SaveCompanyDepartment` (legt über die Web-API das Master-Konto des Lagerkunden an und holt ein Token), Kundenliste über ERP, Felder `intDepNumber`, `intCustomerID`, `strToken`, Knopf «Token erzeugen» | Lagerkunden verwalten | 11 Lagerkunden, 12 Standorte | Teil 2 (Maske «Lagerkunde»), Konto Teil 4 |
| `Item` («Artikel») | 2024-05-13 | Mandantenfilter, Register «Artikel Seriennummern», Suche nach Seriennummer, neue Seriennummer, Gruppe «Bilder», Felder `IsAsset`, `IsFIFOItem`, `IsLotItem`, Farbe, Material, Eigentümer, Menge je Box, Länge/Breite/Höhe; Methode `PrintItemLists` (Seriennummer-Etikett, Artikelnummer-Etikett, Infoblatt, Bild umwandeln) | Kundenartikel pflegen | 3'453 Artikel, 2'267 Bilder | Teil 2 |
| `ItemGroup`, `ItemCategory` | 2022-08-28, 2024-02-22 | Mandantenbezug (`GetCompanyDepartmentList`) | Gruppen und Kategorien je Lagerkunde | 156 / 61; Hersteller 74 | Teil 2 |
| `ItemPriceModel` («Artikel-Preismodell», nur WMS) | 2024-06-07 | ganze Maske: Preismodell, Stufen je Auftragstyp, Distanzen, Gruppen, Preis je Kategorie × Distanz × Stufe (Pivot) | Preise für Portalaufträge und Schrittkosten | 4 / 32 / 29 / 20 / 5 Zeilen | Teil 2 (Maske), Teil 1 (Regel) |
| `OrderAdd` («Auftrag Schnellerfassung», nur WMS) | 2022-08-30 | ganze Maske: Lagerauftrag in ERP **und** WMS anlegen (`SaveAddNewOrder`, 5 Befehle auf `ERP`) | schnelle Erfassung eines Lagerauftrags | – | Teil 2 (ein Befehl in Helios) |
| `Order` («Auftrag») | 2024-05-07 | 9 Befehle über die Verbindung `ERP` (Verfügbarkeit Mitarbeiter/Fahrzeuge, Funktionen, Adressformat, Länder, Kunden, Währungen, ERP-Artikel `GetItemListExtERP`); Lieferschein WMS mit Ablage im ERP | Lageraufträge bearbeiten | 6'321 Aufträge, 23'924 Positionen | Helios-Maske «Auftrag» gebaut; WMS-Teil (Kundenartikel, Seriennummern, Lieferschein WMS) Teil 2 |
| `Warehouse` («Lager») | 2024-05-07 | Befehl `CloseWarehouseOrderTask` (`usp_WARE_CloseOrderTask`) in der Aktion `Request`; Kürzel und Masse am Fach liegen in der Datenbank | Lagerstruktur; offene Lagerpositionen einer Etappe abschliessen | 6 Lager, 15 Stockwerke, 29 Regale, 3'393 Fächer | Maske «Lager» aus `LE`; WMS-Zusatz Teil 2 (`LE` 6.7) |
| `ContextAccessWeb` («Zugriffsberechtigung Web», nur WMS) | 2024-04-25 | ganze Maske: Methodenrechte des Portals je Rolle und Lagerkunde | Portalrechte | 22 Methoden, 1'564 Rechte | Teil 4 |
| `User` («Benutzer»), `Role` («Rolle») | 2024-09-25, 2022-07-11 | Spalten `strUserId` (Verweis auf das Portalkonto), `strMobileUser`, `strMobilePsw` (Zugangsdaten vorhanden), `tblRole.IsWebAPI`; die Steuerung `xsUsertManager` legt Portal- und Mobilkonten über die Web-API an | interne, mobile und Portal-Benutzer | 184 Benutzer, 8 Rollen | Teil 3 (Anmeldung Scanner), Teil 4 (Portal) |
| `Project` («Dossier») | 2023-05-14 | Kundenliste über ERP, Methode `PrintProjectLists` | Monatsdossiers der Lageraufträge | 226 Dossiers | Helios-Maske «Dossier» gebaut; Listen in Teil 2 prüfen |
| `ItemBooking` («Materialschein verbuchen», nur WMS) | 2021-09-07 | Rückgaben zu Auftragsschritten, Ein-/Ausbuchen, Mietkonto | – | Zieltabellen `xst_trtOrderTaskReturned*` leer | **nicht bauen** (nach A25 3.2) |
| `Scheduling` («Disposition») | 2022-08-12 | `GetOrderTaskResourceEmployeeTablet`, `SendNotification` (Push an Tablets, `DX/XSWMS/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsMobile.cs:126-177`) | – | `tblEmployeeTablet` 0, `tblOrderTaskResource` 12 | **nicht bauen**; disponiert wird heute im ERP an den gespiegelten Etappen [Abgeleitet] |
| `Customer`, `PostOrder`, `Invoice`, `InvoiceSeries`, `Quotation`, `Address`, `CustomerWarehouse` u. a. | 2021-2023 | Altstände (Inkasso-, Transportfelder) bzw. Drift; `Address.intBuildingNo` (Gebäude-Nr. der Portaladressen) | – | `tblCustomer`, `tblInvoice`, `tblQuotation`, `tblCustRentGoods` im WMS leer | Helios-Masken gelten; Gebäude-Nr. Teil 4 |

Belege: `WCMD` (27 Befehle, die es nur im WMS gibt, darunter `xsp_WMS_SYST_GetWMSContext`, `usp_ITEM_GetItemPicture`,
`usp_ITEM_GetItemSerialNo`, `usp_ITEM_NewItemSerialNo`, `usp_ITEM_AddPriceModel`, `SaveAddNewOrder`,
`SaveCompanyDepartment`, `PrintItemLists`, `PrintProjectLists`, `SendNotification`); `WCTX/Order:1013-1034`,
`WCTX/OrderAdd:114-118`, `WCTX/CompanyDepartment:100`, `WCTX/Project:738` (Befehle mit `connection="ERP"`);
`WCTX/ItemPriceModel:144-155`; `WCTX/ContextAccessWeb:53-57`; Menü `WCTX/Dispo:112`, `:142`, `:153`, `:168`,
`:174`, `:186`; Stände `WIDX`; Spalten `WRAW/columns.json` gegen `output/db/XS_ERP_V250_Welti/raw/columns.json`.

Im WMS-Menü stehen auch Offerte, Rechnung, Serienfakturierung, Mietkonto, Kundenlager, Lager Inventur,
Materialscheine und Planung (`WCTX/Dispo:152-181`); ihre Tabellen sind im WMS leer [Beobachtet] (nach A25 2.2).
[Abgeleitet] Sie werden im WMS nicht benutzt; in Helios gibt es sie ohnehin aus den ERP-Entwürfen.

### 2.2 WMS-spezifische Tabellen

**46 Tabellen nur in der WMS-Datenbank** (`CMP` `diffs[4].tables.onlyRight`), Zeilen aus `INV`:

| Fachgebiet | Tabellen (Zeilen) | Helios |
|---|---|---|
| Portal-Identität | `AspNetUsers` 126, `AspNetUserRoles` 121, `AspNetRoles` 10, `AspNetUserClaims` 0, `AspNetUserLogins` 0 | Teil 4 |
| Portal-Rechte und -Texte | `xst_WMSContext` 22, `xst_WMSContextAccess` 1'564, `xst_WMSTextKey` 0, `xst_WMSTextValue` 0 | Teil 4 (Texte entfallen) |
| Artikelbild, Tracking | `tblItemPicture` 2'267 (rund 1'226 MB), `tblItemSerialTrackingJournal` 10'665, `xst_tmpSerialNo` 0 | Teil 1 (Bilder), Teil 5 (Tracking) |
| Preismodell | `tblItemPriceModel` 4, `…Detail` 32, `…Steps` 29, `…StepsGroup` 20, `…Distance` 5 | Teil 1/2 |
| Scanner-Zwischenstand, Löschprotokolle | `xst_trtWMSOrderTask` 1'641, `xst_trtWMSOrderTaskMoveIn` 1, `xst_trtWarehouseDetailDelete` 8'216, `xst_trtWarehouseMappingDelete` 8'217 | Teil 1/3 (Protokolle nicht übernehmen) |
| Bestandshistorie | `xst_trtWMSStockHistoryDetail` 2'522'570 (rund 523 MB), `…Queue` 11'268, `…Total` 11'268 | Teil 1 (Frage F-9) |
| Einmalige Importe je Lagerkunde | `Artikelliste` 192, `Artikelliste_KTZH` 399, `ArtikellisteKTZH` 275, `ArtikellisteCS` 154, `ArtikellisteKTAG` 54, `ArtikelNovu` 64, `ArtikelTriemli` 183, `CSAddress` 367, `CSAddressFilter` 202, `InselAdressen` 0 | nicht übernehmen (Importreste) |
| Rapport, Tablet, Rückgaben (leer) | `tblChecklistQuestions`, `tblOrderTaskChecklistAnswers`, `tblOrderTaskDamageDescription`, `tblOrderTaskDamagePicture`, `tblEmployeeTablet`, `xst_trtOrderTaskTransferTablet`, `xst_trtOrderTaskReturned`, `xst_trtOrderTaskReturnedDetail`: je 0 | entfallen |
| Kran, Ablage Therefore (leer) | `tblCraneQueue` 0, `tblCraneQueueContainer` 0, `tblThereforeDocument` 0 | entfallen |
| System | `xst_SystemSettings` 1 (Name der ERP-Datenbank) | entfällt |

**Gemeinsame Tabellen mit WMS-eigenen Spalten** (Spaltenvergleich `WRAW/columns.json` gegen die ERP-Spalten, hier
für alle 159 gemeinsamen Tabellen; A25 4.1 hatte sechs belegt) [Beobachtet]:

| Tabelle (Zeilen WMS) | nur im WMS | nur im ERP |
|---|---|---|
| `tblItem` (3'453) | `IsAsset`, `IsFIFOItem`, `IsLotItem`, `decHeight`, `decLength`, `decWidth`, `decQtyInBox`, `decQtyMax`, `decQtyMin`, `intType`, `strColor`, `strMaterial`, `strOwner` | `decMinQty` |
| `tblItemGroup` (156), `tblItemCategory` (61), `tblItemManufacturer` (74) | `intCompDepID` (Lagerkunde); Hersteller zusätzlich `strWeb` | – |
| `tblItemSerialNo` (37'677) | `intOrderDID`, `intStatusTracking` | – |
| `tblItemSerialNoJournal` (80'382) | `intStatusTracking`, `strAssetNo` | – |
| `tblWarehouse` (6), `tblWarehouseFloor` (15) | `strAbbr` (Kürzel für den Platzcode) | – |
| `tblWarehouseRack` (29) | `strAbbr`, `intQtyPalette` | – |
| `tblWarehouseBin` (3'393) | `strAbbr`, `decLength`, `decWidth`, `decHeight` | – |
| `tblCompanyDepartment` (11) | `intCustomerID`, `strToken` (Zugangsdaten vorhanden) | – |
| `tblUser` (184) | `strUserId`, `strMobileUser`, `strMobilePsw` (Zugangsdaten vorhanden) | – |
| `tblRole` (8) | `IsWebAPI` | – |
| `tblAddress` (811) | `intBuildingNo` | `strStreet`, `strHouseNumber`, `IsAddressCorrected` |
| `tblDocument` (5'826; rund 1'960 MB) | `intCompDepID`, `intReferenceDocID` | `Id`, `intDocumentGroupID` |
| `tblProject` (226) | – | `IsWMS` |
| weitere (im WMS leer) | `tblEmployee`, `tblVehicle` (`decCostPerHour`), `tblEmpVehFunction.IsTablet`, `tblPostOrderTask` (`binSignature*`), `tblQuotation.dtmSurveyTime` | in `tblMailText`, `tblOrderCarrier`, `tblQuotationCarrier`, `tblEmployeeAddress`, `xst_trtOrderTaskResource` |

**Gemeinsame Tabellen, die das WMS mit eigenen Daten füllt** (Zeilen WMS / ERP, `INV` / `EINV`):
Lagerstruktur `tblWarehouse` 6 / 17, `tblWarehouseFloor` 15 / 41, `tblWarehouseRack` 29 / 114, `tblWarehouseBin`
3'393 / 756, `tblWarehouseMapping` 6'388 / 1'875; Bestand `tblWarehouseDetail` 2'919 / 859, `tblWarehouseJournal`
29'159 / 1'948'842; Seriennummern `tblItemSerialNo` 37'677 / 104'522, `tblItemSerialNoJournal` 80'382 / 3'327'989;
Aufträge `tblOrder` 6'321 / 165'552, `tblOrderTask` 6'383 / 444'405, `tblOrderDetail` 23'924 / 1'389'213,
`tblOrderAddress` 13'529 / 834'845, `tblOrderTaskFunctionLicense` 3'645 / 594'806; Dossiers `tblProject` 226 / 73'408,
`tblProjectDetail` 6'328, `tblProjectDetailStep` 12'647; Texte `tblTextDetail` 221'953, `tblTextKey` 76'783;
Benutzer `tblUser` 184 / 690, `tblUserCompany` 182 / 643, `xst_ContextAccess` 345; Druck `xst_PrintServiceQueue`
19'452; Mietkonto `tblCustRentAccount` 21 (Positionen 0). Grössen: `WRAW/index_size_stats.json` (Summe je Tabelle).

### 2.3 WMS-spezifische Prozeduren nach Präfix

**133 Prozeduren nur in der WMS-Datenbank** (`CMP` `diffs[4].procedures.onlyRight`); Aufrufer nach `COV` und A25 4.3:

| Präfix | Anzahl | Inhalt | Aufrufer | Teil |
|---|---|---|---|---|
| `usp_WMS_SD_WARE_*` | 17 | Scanner: Platz-, Artikel-, Fachinfo, Bild, Ein-/Auslagern frei und auf Auftrag, Umlagern Aus-/Eingang, Seriennummer erfassen und prüfen, Etage/Regal/Fach anlegen | `XSLagerApp` (alle), 3 auch `clsWMSTrackingApi` | 1 (Regeln), 3 (Schnittstelle) |
| `usp_WMS_SD_ORDE_*` | 7 | Scanner: Auftragsliste, Positionen (aus/ein), Annehmen/Abbrechen mit Sperre, Zwischenstände; `…DeleteOrderStatus` ohne Aufrufer | `XSLagerApp` | 1, 3 |
| `usp_WMS_WARE_*` | 14 | Fächer generieren/löschen, Platzinhalt, «Paletten» je Lagerkunde/Datum/Lagerort (drei mit `_OldWJ`-Variante), Fehlumlagerungen, Verlauf je Artikel, Historie speichern | Excel (6), Job (1), BL-DLL (1), 6 ohne Fundstelle | 1 (Historie, Generator), 2 (Listen) |
| `usp_WMS_ITEM_*` | 7 | Lagerumschlag, Ein-/Ausgänge, Entsorgung, Seriennummernlisten | Excel (alle) | 2 |
| `usp_WMS_ORDE_*` | 5 | reservierte Artikel, Kosten je Auftragsschritt (allgemein, Gebäude, Institut, `_Save`) | Excel (2), 3 ohne Fundstelle | 1 (Schrittkosten), 2 (Listen) |
| `usp_WEBAPI_ITEM_*` | 15 | Portal: Artikel, Gruppen, Kategorien, Hersteller, Preise; 6 Excel-/Bildimporte | `wmsapi` (9), Importe ohne Fundstelle | 4 |
| `usp_WEBAPI_ORDE_*` | 7 | Portal: Aufträge lesen/speichern, ERP-Auftrags-Id, Etappen-Id, Kostenstellen, Mail des Lagerkunden; `…GetOrder_New` ohne Aufrufer | `wmsapi` | 4 |
| `usp_WEBAPI_COMM_*`, `_USER_*`, `_ADDR_*` | 14 | Portal: Rollen, Rechte, Beschriftungen, Typen, Benutzer, Adressen, 3 Adressimporte | `wmsapi` (11) | 4 |
| `usp_WEBAPI_TR_SD_*` | 6 | Tracking: Auftrag, Positionen, Tracking-Journal, Seriennummer prüfen, Artikelinfo, Benutzername | `clsWMSTrackingApi` | 5 |
| `usp_ITEM_*` | 15 | Preismodell (8), Seriennummern lesen/neu/erzeugen, Bild, Etiketten (Seriennummer, Artikelnummer), Infoblatt | Masken `ItemPriceModel`, `Item`; `clsWMS` | 1, 2 |
| `usp_ORDE_*` | 14 | Positionen aus dem ERP lesen, Lieferschein WMS (`usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS`), Rückgaben, Tablet, Rapport | Masken `Order`, `ItemBooking`, `Scheduling`; `wmsapi` | 1/2 (Lieferschein); Rest entfällt |
| `usp_COMM_*`, `usp_EMPL_*`, `usp_CHECK_*`, `Esp_EXCEL_Tracking`, `xsp_*` | 12 | Lagerkunde speichern, Adressformat, Therefore, Tablet-Mitarbeiter, Checkliste, Excel «Tracking», Portal-Contexts, Abgleich Seriennummer/Journal | gemischt | 2, 4, 5; Rest entfällt |

Dazu in beiden Datenbanken 14 `SDsp_*` (Kopien der ERP-Scannerprozeduren; im WMS nutzt die App nur
`SDsp_SYST_Authenticate`) [Beobachtet] (`WSQL/procedures/SDsp_*.sql`; nach A27 3.1). Nur im ERP, aber mit
WMS-Bezug: `usp_WMS_ORDE_SaveOrder`, `SDsp2_*` (5), `FAsp_ORDE_*` (6, Fine Art), `usp_WEBAPI_INVOv2_*`,
`usp_WEBAPI_EMPL_*`, `usp_WEBAPI_ITEM_GetItemList` (`CMP` `diffs[4].procedures.onlyLeft`); `usp_WMS_ORDE_CreateOrder`
gibt es in beiden mit verschiedenem Inhalt (nach A25 5.3).

### 2.4 Trigger, Sichten, Funktionen

- **13 Trigger** [Beobachtet] (`WSQL/triggers/`): sieben schreiben ins ERP (§ 3.2); sechs arbeiten nur im WMS auf
  dort leeren oder kaum genutzten Tabellen (`utr_ADDR_InsUpdAddressJournal`, `utr_CUST_InsUpdCustRentGoods`,
  `utr_CUST_InsUpdCustRentGoodsJournal`, `utr_EMPL_InsTempResource`, `utr_EMPL_InsUpdEmployeeAddress`,
  `utr_ORDE_UpdOrderClaim`) → entfallen.
- **3 Sichten** `vw_ITEM_ItemNoDescr`, `…Cat`, `…Text`, auch im ERP, Definition abweichend (`CMP` `diffs[4].views`) →
  Abfragen des Teils 1.
- **54 Funktionen**, 12 nur im WMS: Feiertage/Ostern/Schaltjahr, Base64, `udf_ITEM_GetItemReserved*`,
  `udf_WARE_GetWarehouseMappingPathBinContainer`, `udf_WEBAPI_ITEM_GetItemPrice`, `…GetAllItemPrices`,
  `udf_EMPL_DriverLicense`, `udf_VEHI_Name` (`CMP` `diffs[4].functions.onlyRight`) → Regeln in Teil 1 (Reservierung,
  Platzpfad, Preis), Rest entfällt.

---

## 3. Was das WMS mit dem ERP teilt, wie die Kopplung heute läuft, wohin die Daten in Helios gehören

### 3.1 Gemeinsam, doppelt oder getrennt

| Gegenstand | ERP | WMS | Verhältnis heute | Beleg |
|---|---|---|---|---|
| Kunden | `tblCustomer` (Quelle) | `tblCustomer` leer | WMS liest Kunden über die Verbindung `ERP`; Lagerkunde → ERP-Kunde über `intCustomerID`; Portal → Kunde über `intSesamID = intDepNumber` | `WCTX/CompanyDepartment:100`; `WSQL/tables/tblCompanyDepartment.sql:26`; `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:195` |
| Lagerkunde («Mandant») und Bereich | `tblCompanyDepartment` 28 = Bereiche | dieselbe Tabelle, 11 Zeilen = Lagerkunden | gleiche Tabelle, andere Bedeutung | `WIDX`; `INV`, `EINV` |
| Adressen | 74'320 | 811 (mit Gebäude-Nr.) | Auftragsadressen spiegelt ein Trigger; das Adressbuch des Lagerkunden (Portal, Importe) bleibt im WMS | `WSQL/triggers/utr_ORDE_UpdOrderAddress.sql:55`; `A24` 2.3 |
| Artikel | 840 | 3'453 (13 WMS-Spalten), Gruppen/Kategorien/Hersteller je Lagerkunde | Kopie von 2022 plus Kundenartikel; das Portal legt Gruppen mit der Art 1 an; Leistungsartikel liest das WMS bei Bedarf aus dem ERP (`GetItemListExtERP`) | `WSQL/procedures/usp_WEBAPI_ITEM_SaveItemGroup.sql:118`; `WSQL/procedures/usp_WEBAPI_ITEM_Import.sql:61`; `WCTX/Order:1034` |
| Aufträge, Etappen, Positionen, Adressen, Funktionen, Dokumente | alle Aufträge | 6'321 Lageraufträge | doppelt geführt: das WMS ist führend, Trigger spiegeln ins ERP; Verweis `tblOrder.intReferenceOrderID`, `tblOrderTask.intReferenceOrderTaskID` | `WSQL/tables/tblOrder.sql:10`; `WSQL/tables/tblOrderTask.sql:10`; § 3.2 |
| Positionen mit Kundenartikeln | – | in `tblOrderDetail` | **nur im WMS**: Positionen, deren Artikelgruppe die Art 1 hat, spiegelt der Trigger nicht | `WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82` |
| Dossiers | alle; Kennzeichen `IsWMS` | 226 Monatsdossiers | ERP-Dossier mit `IsWMS = 1` aus dem Portal; WMS-Monatsdossier je Lagerkunde und Branche, Monat ohne Jahr verglichen | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:327`; nach A25 5.3 |
| Lagerorte | 17 / 41 / 114 / 756 | 6 / 15 / 29 / 3'393 | getrennt, gleiche Struktur; WMS mit Kürzeln, Massen, Paletten je Regal | § 2.2 |
| Bestände und Lagerjournal | 859 / 1'948'842 | 2'919 / 29'159 | getrennt | `INV`, `EINV` |
| Seriennummern und Journal | 104'522 / 3'327'989 (Mietmaterial) | 37'677 / 80'382 (Kundenartikel) | getrennt, gleiche Struktur; WMS mit Tracking und Anlage-Nr. | § 2.2 |
| Kundengüter, Mietkonto | 125'880 Güter, 15'910 Konten | 0 Güter, 21 Kontenköpfe ohne Positionen | nur ERP; kein Abgleich nötig | `KE` 3.2 Punkt 4 |
| Benutzer | 690 | 184 (mit Mobil- und Portalbezug) | getrennt; die App meldet sich mit der Personal-Nr. (`intAbacusID`) an | nach A27 5 |
| Mitarbeiter, Fahrzeuge, Funktionen | Quelle | leer | das WMS liest Verfügbarkeiten und Funktionen über `ERP` | `WCTX/Order:1013-1015` |
| Länder, Währungen, Typen | Quelle | Kopie | Länder und Währungen über `ERP`, Typen lokal | `WCTX/Order:1019`, `:1023` |

### 3.2 Kopplung heute (alle Wege gehen vom WMS aus)

| Nr. | Weg | Technik | Beleg | Ersatz in Helios |
|---|---|---|---|---|
| 1 | Stammdaten lesen | 16 Maskenbefehle auf der Verbindung `ERP` (13 ERP-Prozeduren: Kunden, Bereiche, Dossiers, Checklisten, Benutzer, Verfügbarkeiten, Funktionen, Adressformat, Länder, Währungen, Artikel) | `WCTX/Order:1013-1034`, `WCTX/OrderAdd:114-118`, `WCTX/CompanyDepartment:100`, `WCTX/Project:738` | Ports bzw. Abfragen der gebauten Module (Kunde, Dossier, Stammdaten, Artikel) |
| 2 | Schnellerfassung | `SaveAddNewOrder`: `usp_WMS_ORDE_CreateOrder` zuerst im ERP, Ergebnis als XML an die WMS-Fassung; keine gemeinsame Transaktion, Fehler verschluckt | `WCTX/OrderAdd:122`; nach A25 5.3 | ein Befehl: Auftrag, Etappe und Monatsdossier über die Ports zu Auftrag und Dossier, WMS-Teil in derselben Anfrage |
| 3 | Auftragsänderungen spiegeln | 7 Trigger mit dynamischem SQL `<ERP>..tblX`, je Auslösung eine Zeile, je Benutzer über `xst_TriggerExecution` abschaltbar: `utr_ORDE_UpdOrder`, `…UpdOrderTask` (mit Texten und **Status**), `…UpdOrderDetail` (ohne Art 1, Preis aus der ERP-Preisliste), `…UpdOrderAddress`, `…UpdOrderTaskFunctionLicense`, `…UpdDocument`, `…DelDocument` | `WSQL/triggers/utr_ORDE_UpdOrder.sql:11`, `:45`, `:52`; `…UpdOrderTask.sql:73`, `:110`; `…UpdOrderDetail.sql:62`, `:80-82`; `…UpdOrderAddress.sql:55`; `…UpdOrderTaskFunctionLicense.sql:42`; `…UpdDocument.sql:43`; `…DelDocument.sql:39` | entfällt: eine Datenbank, ein Auftrag |
| 4 | ERP-Daten in WMS-Prozeduren | 6 Prozeduren lesen dynamisch (`tblItem`, `tblAddress`, `tblCustomer`, `tblProject`, Funktionen), eine nennt die ERP-Datenbank fest (`usp_PROJ_GetProjectList`) | nach A25 5.4 | Abfragen über Ports |
| 5 | Lieferschein-PDF | `clsOrder.SaveDeliverNoteInERP`: `usp_COMM_SaveDocument` an der ERP-Etappe, feste Benutzer- und Firmenwerte | nach A25 5.3 | Dokumentablage der Etappe (vorgesehen für das Tablet-Paket, Reg. C-073) |
| 6 | Portalauftrag | `usp_WMS_ORDE_SaveOrder` im ERP (Kunde über `intSesamID`, Dossier mit `IsWMS`, Auftrag, Etappe, Adressen, Positionen, Dokumente; feste Benutzernummer), danach `usp_WEBAPI_ORDE_SaveOrder` im WMS; Löschen zuerst im ERP; nicht transaktional | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:8`, `:194-195`, `:327`; `A24` 5 | ein Befehl in Helios (Teil 4 über Teil 1) |
| 7 | Scannerbuchungen | die App schreibt nur ins WMS; Status von Etappe und Positionen erreichen das ERP über Weg 3 | nach A27 3.1; `WSQL/procedures/usp_WMS_SD_ORDE_SaveOrderStatus.sql:51`, `:91`; `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveOutOrder.sql:428` | Buchungsdienst des Teils 1 |
| 8 | Nachtlauf | nur im WMS | `JOBS:115-129` | Lauf im Bereich `Wms` |

[Abgeleitet] Zwei Folgen für Helios:

1. **Status-Kollision.** Der Scanner setzt an Etappe und Position 21 («in Bearbeitung») und 25 («abgeschlossen»)
   (`WSQL/procedures/usp_WMS_SD_ORDE_SaveOrderStatus.sql:51`, `:57`; `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveOutOrder.sql:428`);
   der Trigger übernimmt den Etappenstatus ins ERP (`WSQL/triggers/utr_ORDE_UpdOrderTask.sql:110`), wo 21
   «Lagerausgang gebucht» und 25 «disponiert» heisst (`H/docs/geschaeft/auftrag-entwurf.md:444-446`). Der
   Bearbeitungsstand des Scanners gehört in Helios in ein eigenes Feld des Bereichs `Wms`, nicht in den
   Auftragsstatus.
2. **Kundenartikel-Positionen gibt es nur im WMS.** Das ERP kennt von einem Lagerauftrag nur die
   Leistungspositionen und fakturiert nur diese [Abgeleitet aus `utr_ORDE_UpdOrderDetail.sql:80-82` und
   `usp_WEBAPI_ITEM_SaveItemGroup.sql:118`]. In Helios müssen die Kundenartikel-Positionen aus dem WMS dazukommen,
   ohne fakturiert zu werden.

[Unbekannt] Wie viele WMS-Aufträge kein ERP-Gegenstück haben (`intReferenceOrderID` leer, z. B. direkt in der
WMS-Maske «Auftrag» erfasst). A25 5.3 belegt das Gegenstück nur für Schnellerfassung und Portal. Vor der Übernahme
zählen (Export des Teils 1).

### 3.3 Ziel in Helios: welche WMS-Daten wohin gehören

Abgleich 26.11.2026: Ziele unten nach den Entwürfen berichtigt (E-1 bis E-3 entschieden, Portal-Adressbuch und
Portal-Felder bei Teil 4, Standort der Benutzer bei Teil 1).

Grundsatz: Was es in Helios schon gibt oder was ein bestehender Entwurf besitzt, wird **erweitert**, nicht
verdoppelt; neu sind nur Tabellen des Bereichs `Wms` im Schema `warehouse` (`GP` 1.2). Namen: Der WMS-«Mandant»
heisst in Helios **«Lagerkunde»**, weil «Mandant» in Helios den Mandanten der Firma (`tenant_id`) bezeichnet
(`KE` 3.3) und «Bereich» die `Department` des Moduls Stammdaten
(`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Domain/Departments/Department.cs:32-33`).

| WMS-Quelle (Zeilen) | Ziel in Helios | Eigentümer | Art | Bemerkung |
|---|---|---|---|---|
| `tblCompanyDepartment` (11), `…Branch` (12) | `warehouse.wms_clients`, `wms_client_branches` | Teil 1 | neu | Nummer, Kürzel, Name, E-Mail, `CustomerId`, Bereich und Sparte; kein Token; die Portal-Felder (Bestätigung, «alle Preise») führt Teil 4 in `wms_portal_client_settings` |
| ERP-Kunde des Lagerkunden | Modul Kunde (gebaut; Kundennummer = `intSesamID`, `H/tools/Helios.LegacyImport/CustomerImport.cs:38`) | Kunde | bestehend | nur Verweis `CustomerId` |
| `tblItem` (3'453): Kopien der ERP-Artikel | bestehende Artikel des Moduls Artikel | Artikel | bestehend | über Nummer bzw. alten Schlüssel zuordnen |
| `tblItem`: Kundenartikel; `tblItemGroup` (156), `tblItemCategory` (61) | `warehouse.wms_items`, `wms_item_groups`, `wms_item_categories` (eigener Stamm) | Teil 1 | neu | E-1 entschieden (Teil 1 3.2, A-WK-01); Altschlüssel E-4 |
| `tblItemManufacturer` (74) | `warehouse.wms_manufacturers` | Teil 1 | neu | Helios-Artikel führen den Hersteller nur als Text |
| `tblItemPicture` (2'267, rund 1,2 GB) | `warehouse.wms_item_pictures` + Dateiablage | Teil 1 | neu | Bilder nicht in der Datenbank |
| `tblItemSerialNo` / `…Journal` WMS (37'677 / 80'382) **und ERP** (104'522 / 3'327'989) | `warehouse.serial_numbers`, `serial_number_journal` | Teil 1 | neu | eine Tabelle für beide; bedient `IRentSerialNumbers` (`ME` 8.4; `GP:259` «keiner (WMS, später)»); `LE:765` weist sie dem Scanner-Paket zu |
| `tblItemSerialTrackingJournal` (10'665) | `warehouse.wms_tracking_entries` | Teil 5 | neu | Stufen 20-39 |
| `tblWarehouse`/`Floor`/`Rack`/`Bin`/`Mapping` (6 / 15 / 29 / 3'393 / 6'388) | `warehouse.storage_locations` (`LE` 3.1) | Lagerkern LK | Erweiterung | neue Spalten: Kürzel je Ebene, Länge/Breite/Höhe am Fach, Paletten je Regal (`KE` 3.2 Punkt 2), Kennzeichen «WMS-Lagerhaus» (Teil 1 3.7) |
| `tblWarehouseDetail` (2'919) | `warehouse.stock_balances` (`LE` 3.2) | LK | bestehend | nur über `IStockBookingService` bzw. die Übernahme |
| `tblWarehouseJournal` (29'159) | `warehouse.stock_movements` (`LE` 3.3) | LK | bestehend | alle Jahre (klein) |
| `xst_trtWarehouseDetailDelete`, `…MappingDelete` (8'216 / 8'217) | – | – | nicht übernehmen | Protokoll; das Journal genügt |
| `tblOrder`, `tblOrderTask` und Leistungspositionen (6'321 / 6'383 / …) | Modul Auftrag (gebaut; ERP-Gegenstücke übernommen, `OrderEntry.LegacyId`, `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderEntry.cs:146`) | Auftrag | bestehend | Zuordnung über `intReferenceOrderID` / `intReferenceOrderTaskID` |
| Kundenartikel-Positionen (Art 1) in `tblOrderDetail` | `warehouse.wms_order_lines` | Teil 1 | neu | E-2 entschieden (eigene Zeilen, A-WK-02); gelieferte Menge schreibt das Lager (`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderPosition.cs:65-66`) |
| Bearbeitungsstand des Scanners (Status 15/21/25, Sperre `intStatusTransfer`, Bearbeiter) | `warehouse.wms_orders`, `wms_tasks` (Sperre), `wms_order_lines` (Stand je Zeile) | Teil 1 | neu | E-3 |
| `xst_trtWMSOrderTask` (1'641), `…MoveIn` (1) | `warehouse.wms_scan_drafts` | Teil 3 | neu | offene Stände vor dem Stichtag abschliessen, nicht übernehmen |
| `tblProject` (226), `tblProjectDetail`/`…Step` | Modul Dossier (gebaut, `IsWarehouseDossier`, `H/src/Modules/Helios.Modules.Project/Helios.Modules.Project.Domain/Dossiers/Dossier.cs:201-202`) | Dossier | bestehend | Monatsdossier über das ERP-Dossier des Auftrags |
| `tblOrderAddress` (13'529) | Auftragsadressen (gebaut) | Auftrag | bestehend | gespiegelt, schon im ERP |
| `tblDocument` (5'826, rund 1'960 MB) | Dokumentablage der Etappe | Dokumente | bestehend/geplant | per Trigger ins ERP kopiert; Doppel vermeiden |
| `tblTextDetail`, `tblTextKey` | Textfelder der Zieltabellen | je Ziel | – | mehrsprachige Namen, Auftragstexte |
| `tblItemPriceModel*` (4 / 32 / 29 / 20 / 5) | `warehouse.wms_price_models`, `…_steps`, `…_distances`, `…_groups`, `…_prices` | Teil 1 | neu | Preis je Kategorie × Distanz × Stufe |
| `xst_trtWMSStockHistory*` (2'522'570 / 11'268 / 11'268) | `warehouse.wms_stock_history_runs`, `…_totals`, `…_lines` | Teil 1 | neu | Frage F-9 |
| `AspNetUsers` (126), `AspNetRoles` (10), `AspNetUserRoles` (121) | `warehouse.wms_portal_accounts`, `wms_portal_roles` (externe Konten, an den Lagerkunden gebunden) | Teil 4 | neu | Frage F-10 |
| `tblUser` (184), `tblUserCompany` (182), `tblRole` (8) | Benutzer des Moduls Stammdaten (gebaut; Personal-Nr. `AbacusNumber`, `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Domain/Identity/User.cs:131`) | Stammdaten | bestehend | WMS-Benutzer den Helios-Benutzern zuordnen; Mobilpasswörter nicht übernehmen; Standort (`strOccupation`) in `warehouse.wms_user_settings` (Teil 1); Benutzer ohne Helios-Konto: § 8 F-13 |
| `xst_WMSContext` (22), `xst_WMSContextAccess` (1'564) | `warehouse.wms_portal_access`, `wms_portal_permissions` | Teil 4 | neu | Lagerkunde × Rolle × Funktion; gewertet wird nur «berechtigt» (Teil 4 WR-P15) |
| `tblAddress` (811, Gebäude-Nr.) | `warehouse.wms_portal_addresses` (Teil 4 E-P3, nicht im Modul Adresse) | Teil 4 | neu | Adressbuch des Lagerkunden |
| `xst_PrintServiceQueue` (19'452), `xst_SystemSettings`, `xst_TriggerExecution`, Importtabellen, leere Tabellen | – | – | nicht übernehmen | |
| `XS_BOX_DATA` (325'641) | – | Teil 5 | offen | Frage F-7 |

[Abgeleitet] **Neu** sind damit: Lagerkunden, Kundenartikel-Zusätze und Bilder, Seriennummern (beider Datenbanken),
der WMS-Auftragsteil mit Bearbeitungsstand, Scanner-Zwischenstände, Preismodell, Bestandshistorie, Portalkonten und
-rechte, Tracking. Alles Übrige (Kunden, Adressen, Artikel, Aufträge, Dossiers, Dokumente, Lagerorte, Bestände,
Bewegungen, Benutzer) liegt in gebauten Modulen oder in Tabellen, die `LE` besitzt. Im Helios-Code gibt es für den
Bereich `Wms` noch nichts; das Modul Lager besteht aus dem Gerüst (`H/src/Modules/Helios.Modules.Warehouse/**`:
`WarehouseDbContext.cs`, `DependencyInjection.cs`, `AssemblyMarker.cs`) [Beobachtet].

---

## 4. Gliederung in fünf Teile

### 4.1 Übersicht

| Nr. | Teil (Datei) | Inhalt in einem Satz | baut auf | Welle (§ 7) |
|---|---|---|---|---|
| 1 | **WMS-Kern** (`wms-kern-entwurf.md`) | Datenmodell, Regeln und Server des Bereichs `Wms` ohne Oberfläche und ohne Geräte- und Portalschnittstelle, mit Übernahme | `LE` (LK, LB), `ME` (MK), Auftrag, Dossier, Kunde, Artikel | W4 (verzahnt) |
| 2 | **WMS-Masken und Auswertungen** (`wms-masken-entwurf.md`) | Desktop-Funktionen von XS:Lager als Helios-Oberfläche samt Druck und den 16 Excel-Auswertungen | Teil 1 | W5 (OX in W4) |
| 3 | **Scanner-App** (`wms-scanner-entwurf.md`) | Ablösung der Android-App: Geräteschnittstelle, Anmeldung, sechs Funktionen, Oberfläche für Handscanner | Teil 1 | W5 (S2 in W4) |
| 4 | **Kundenportal-Schnittstelle** (`wms-portal-entwurf.md`) | Ablösung von `wmsapi`: Portalkonten, Rechte, Adressen, Artikel, Preise, Aufträge, Bestätigungen | Teil 1 | W5 (Server), W6 (Oberflächen) |
| 5 | **Sendungsverfolgung und Box-Tracking** (`wms-tracking-entwurf.md`) | Tracking-Stufen je Seriennummer und Auftrag mit Erfassung und Anzeige; Entscheid über das Box-Tracking | Teil 1, Teil 3 (Gerät), Teil 4 (Anzeige) | TRK in W4 mit Teil 1; übrige W6 |

Alle fünf Teile stehen vor dem Stichtag (C-079). Die Wellen W5 bis W7 folgen auf W1 bis W4 des `GP` (4.1); Teil 1
braucht aus W1 bis W3 den Lagerkern (LK), die Lagerbuchungen (LB, `IStockBookingService`) und den Mietkonto-Kern
(MK, Port `IRentSerialNumbers`). Ordner nach `GP` 1.2: `…/Wms/` je Schicht, `I/Warehouse/Wms/`,
`WEB/warehouse/wms/`, Rechte `warehouse.wms…`; Unterordner je Teil (Vorschlag): Teil 1 `Wms/Clients`, `Wms/Items`,
`Wms/Serials`, `Wms/Orders`, `Wms/Bookings`, `Wms/Pricing`, `Wms/History`, `Wms/Migration`; Teil 2 `Wms/Reports`
und `WEB/warehouse/wms/*`; Teil 3 `Wms/Devices` und `WEB/warehouse/wms/scanner`; Teil 4 `Wms/Portal`; Teil 5
`Wms/Tracking`. So ändern Teile derselben Welle keine gemeinsamen Ordner (`GP` 4.1, Regel). Abgleich 26.11.2026:
verbindlich sind § 7 (Wellen W4 bis W6) und die Ordner der Entwürfe (Teil 1 `Wms/Common`, `Clients`, `Items`, `Pricing`,
`Locations`, `Serials`, `History`, `Bookings`, `Orders`, ohne `Wms/Migration`; Teil 2 `Wms/Printing`, `Wms/Reports`).

### 4.2 Teil 1: WMS-Kern

**Umfang.**
- Lagerkunde mit Standorten, Verweis auf Kunde und betreuenden Bereich; Nummer = Kundennummer.
- Kundenartikel: Zusatzangaben (Masse, FIFO, Charge, Anlage-Nr., Farbe, Material, Eigentümer, Menge je Box,
  Mindest- und Höchstbestand), Bilder (Ablage), Gruppen, Kategorien und Hersteller je Lagerkunde.
- Seriennummern beider Datenbanken mit einem Zustandsmodell (WMS 0, 1, 2, 3, 4, 7; 5 und 6 klären, nach A27 3.3;
  ERP-Zustände aus `SDsp_*`), Journal, Platzbezug, Druckkennzeichen; Adapter für `IRentSerialNumbers` (`ME` 8.4).
- Lagerorte des WMS im Lagerortbaum: Erweiterung von `storage_locations` (Kürzel je Ebene, Masse am Fach,
  Paletten je Regal) als Zulieferung an LK; Fachgenerator und Löschen von Fächern im Regal
  (`usp_WMS_WARE_GenerateWarehouseBin`, `…DeleteWarehouseBinInRack`); Platzcode «Lager-Geschoss-Regal-Fach».
- Buchungsdienst WMS: Seriennummern erfassen, Einlagern, Entsorgen, Umlagern (Ausgang, Eingang, Zustand
  «unterwegs»), Auslagern und Einlagern auf Auftrag (Soll/Ist, Überbuchen, Fremdartikel, gelieferte Menge);
  jede Buchung eine Speicherung (Bestand, Bewegung, Seriennummer, Journal) über `IStockBookingService`,
  wiederholbar mit Vorgangsschlüssel, Fehler je Zeile statt stillem Verwerfen (nach A27, Konsequenzen 3-5).
- Lagerauftrag: WMS-Teil am Helios-Auftrag (Kundenartikel-Positionen, Bearbeitungsstand mit Sperre und
  Bearbeiter, Auftragsliste für Geräte mit Standort- und Datumsfilter, Sonderfall `IET`), Anlegen, Ändern und
  Löschen über Ports zu Auftrag (Etappe, Adressen, Positionen), Dossier (Monatsdossier je Lagerkunde, Monat
  **und** Jahr), Dokumente (Lieferschein), Kunde; Lagerauftrag abschliessen (`usp_WARE_CloseOrderTask`, `LE` 6.7).
- Preismodell als Daten und Regel (Preis je Kategorie × Distanz × Stufe; Kosten je Auftragsschritt).
- Nachtlauf Bestandshistorie (täglich) mit der Kennzahl «Paletten», gezählt wie bisher (Q-WK-2, 08.12.2026: zwei
  benannte Zahlen «Paletten (Seriennummern)» und «Paletten (Lagerjournal)», Kern 2.9 und 4.8).
- Abfragen für Druck und Listen (Lieferschein-Daten WMS, Etiketten-Daten), die Teil 2 und Teil 4 benutzen.
- Übernahme der WMS-Datenbank und der ERP-Seriennummern, wiederholbar, mit Herkunftskennzeichen.

**Entscheide, die der Entwurf trifft** (technisch, keine Fragen an den Auftraggeber; Abgleich 26.11.2026: Teil 1 hat E-1
als eigenen Stamm `wms_items` und E-2 als eigene Zeilen `wms_order_lines` entschieden, A-WK-01, A-WK-02, begründet in
Teil 1 3.2; E-3 bis E-5 wie vorgeschlagen):
- E-1 Kundenartikel im Modul Artikel (Vorschlag, weil Bestand, Bewegung und Auftragsposition auf `ItemId`
  bauen, `LE` 3.2, 3.3; Auswahllisten ausserhalb des WMS filtern) oder eigener Stamm im Bereich `Wms`.
- E-2 Kundenartikel-Positionen als Auftragspositionen mit Kennzeichen «nicht fakturieren» (Vorschlag: eine
  Wahrheit, der Lieferschein zeigt sie wie heute) oder eigene Zeilen `wms_order_lines` an der Etappe.
- E-3 Bearbeitungsstand des Scanners getrennt vom Auftragsstatus (§ 3.2 Folge 1); der Auftragsstatus folgt den
  Regeln des Auftrags (21 nach gebuchtem Lagerausgang, `MS` 4).
- E-4 Altschlüssel aus zwei Datenbanken: Herkunft (ERP/WMS) für Lagerorte, Bestände, Bewegungen, Artikel,
  Gruppen, Seriennummern und Benutzer; Helios erlaubt je Mandant einen `LegacyId`
  (`H/src/Modules/Helios.Modules.Item/Helios.Modules.Item.Infrastructure/Persistence/Items/ItemConfiguration.cs:85-88`;
  `LE` 3.1, eindeutiger Index auf `legacy_mapping_id`).
- E-5 Eine Seriennummern-Tabelle für ERP-Mietmaterial und Kundenartikel.

**Nicht in Teil 1:** Oberfläche (Teil 2), Geräteschnittstelle und Zwischenstände (Teil 3), Portal-API, -konten
und -rechte (Teil 4), Tracking-Stufen über 20 und 30 hinaus und die Tabelle `wms_tracking_entries` (Teil 5).
**Abgrenzung zu `LE`:** `LE` besitzt Lagerort, Bestand, Bewegung, Inventur und die Maske «Lager»; Teil 1 liefert
nur neue Spalten (über den Koordinator) und bucht ausschliesslich über `IStockBookingService`.
**Zu `KE`:** keine gemeinsamen Daten (Kundengüter nur im ERP, `KE` 3.2 Punkt 4); gemeinsam ist nur der
Lagerortbaum; `location_occupancies` bleibt dem Kundenlager. **Zu `ME`:** Das WMS bucht kein Mietkonto (im WMS
keine Positionen); Teil 1 bedient nur `IRentSerialNumbers`.
**Quellen:** `WSQL/procedures/usp_WMS_SD_*`, `usp_WMS_WARE_*`, `usp_WMS_ORDE_*`, `usp_ITEM_*`,
`usp_WMS_ORDE_CreateOrder.sql`, `usp_WARE_CloseOrderTask.sql`; `WSQL/triggers/utr_ORDE_*`; `WSQL/tables/`
(Lager, Artikel, Seriennummern, Aufträge, Preismodell, Historie); `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql`,
`SDsp_*`, `SDsp2_*`; `A25`, `A27` 3; `LE` 3, 6.6, 6.7, 7; `KE` 3.2; `ME` 8.4; `GP` 1-3, 5.

### 4.3 Teil 2: WMS-Masken und Auswertungen

**Umfang.** Masken (Anordnung nach dem Original, neues Aussehen, `_auftrag-bau.md` Regel 8):
- «Lagerkunde» (aus «Mandant», mit Standorten und Portal-Zugang des Lagerkunden; das Konto selbst legt Teil 4 an),
- «Kundenartikel» (aus dem WMS-«Artikel»: Bilder, Seriennummern, Suche nach Seriennummer, Etiketten
  Seriennummer und Artikelnummer, Infoblatt),
- Gruppen, Kategorien und Hersteller je Lagerkunde,
- «Artikel-Preismodell»,
- «Auftrag Schnellerfassung»,
- WMS-Teil der Maske «Auftrag» (Kundenartikel, Seriennummern je Position, Lieferschein WMS drucken und ablegen),
- WMS-Zusätze der Maske «Lager» (Kürzel, Masse, Paletten je Regal, Fächer generieren und löschen, Lagerauftrag
  abschliessen),
- Druckvorlagen: Lieferschein WMS (heute `MaterialscheinWMS.lst`, `MS:73`), Etiketten, Lagerplatz-Etikette,
- die 16 Auswertungen der Excel-Mappen als Listen mit Excel-Export (`XLS:146-241`; Frage F-12).
Dazu Rechte `warehouse.wms.*` und Menüeinträge.

**Nicht in Teil 2:** Regeln und Befehle (Teil 1), Maske «Zugriffsberechtigung Web» (Teil 4), Scanner-Oberfläche
(Teil 3). Nicht gebaut: «Materialschein verbuchen», Tablet/Push der Disposition, Inkasso- und Transportfelder
(§ 2.1). **Abgrenzung:** Die Maske «Lager» baut `LE` (W2, W4); Teil 2 liefert nur ihren WMS-Zusatz an der Stelle,
die `LE` 6.7 vorsieht. Die Materialschein-Masken bleiben bei `MS`.
**Quellen:** `WCTX/CompanyDepartment`, `Item`, `ItemGroup`, `ItemCategory`, `ItemPriceModel`, `OrderAdd`,
`Order`, `Warehouse`, `Project`, `Dispo` (Menü); `DX/XSWMS/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMS.cs`
(Druck, Schnellerfassung), `clsOrder.cs` (Lieferschein); `DX/XSWMS/XS2.Controller/XS2/Controller/Forms/xsCompanyDepartmentManager.cs`;
`XLS`; `WSQL/procedures/usp_WMS_ITEM_*`, `usp_WMS_WARE_GetPalette*`, `usp_ITEM_LL_*`,
`usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql`; `A25` 3.

### 4.4 Teil 3: Scanner-App

**Umfang.** Ersatz der Android-App `XSLagerApp` (und der ERP-Scanner, falls F-11 so entschieden wird):
- Geräteschnittstelle (HTTP, gesichert) statt 24 Prozeduraufrufen über eine heruntergeladene
  Verbindungszeichenfolge,
- Anmeldung (Personal-Nr. plus PIN o. ä., Frage F-5; heute ohne Passwort, nach A27 5), Sitzung, Abmeldung,
- Oberfläche für Handscanner (Fragen F-3, F-4): Aufträge (Auslagern und Einlagern, Annehmen mit Sperre,
  Zwischenstand auf dem Server, Überbuchen und Fremdartikel mit Rückfrage), Hinzufügen (Seriennummern erfassen),
  Einlagern, Entsorgen, Umlagern (Aus- und Eingang), Lagerinformation (Seriennummer, Fach),
- Barcode-Regeln (Symbologie bzw. Muster für Platz, Seriennummer, Artikelnummer; die fest codierten
  Sonderregeln `ima`, `uzh`, `87`, `71` als Stammdaten je Lagerkunde, nach A27 6.1),
- Verteilung, Versionen, getrennte Test- und Produktivumgebung.
Nicht gebaut: versteckte bzw. unfertige Seiten (Verfügbarkeit, Lagerumstrukturierung, Palette) und Vorlagenreste
(nach A27 2, Konsequenz 10).

**Nicht in Teil 3:** Buchungsregeln und Auftragslogik (Teil 1; Teil 3 ruft nur deren Befehle), Tracking-Stufen
(Teil 5 liefert seine Seite für dieselbe App). **Abgrenzung zu `LE`:** Die ERP-Maske «Lager» bucht von Hand
(C-080); Funktionen für das ERP-Artikellager nur nach F-11, dann über `IStockBookingService` und
`IInventoryCountWriter` (`GP` G-3).
**Quellen:** `DX/XSLagerApp/` (`DataAccess/GetData.cs`, `WebClient.cs`, `ViewModels/*`, `AppShell.cs`,
`XSLagerApp.Android/…/Droid/Services/ScannerService.cs`); `WSQL/procedures/usp_WMS_SD_*`,
`SDsp_SYST_Authenticate.sql`; `DX/Scanner_XSStockSD`, `DX/Scanner_XSStockSDcs` (nur für F-11); `A27`; `LE` 6.6.

### 4.5 Teil 4: Kundenportal-Schnittstelle

**Umfang.**
- Portalkonten der Lagerkunden (Anlage, Einladung, Passwort per Mail-Link, Sperre), Rollen des Portals,
  Methodenrechte je Lagerkunde × Rolle (lesen, ändern, löschen) mit der Maske «Zugriffsberechtigung Web»,
- Schnittstelle: Anmeldung, Benutzer, Adressen (mit Gebäude-Nr.), Typen, Artikel mit Bildern, Gruppen,
  Kategorien, Hersteller, Preisberechnung (Preismodell aus Teil 1), Aufträge lesen, anlegen, ändern und löschen,
  Kostenstellen,
- Bestätigungs-PDF und Mails (neu, mutiert, Reservation, gelöscht, «Sofort!»; an Lagerkunde, Kontakt, Disposition;
  nach A24 5) als Hintergrundaufträge mit Fehlerprotokoll,
- Kompatibilitätsentscheid (F-1): alte Routen und Feldnamen nachbauen oder neu definieren; Portal-Oberfläche, falls
  Helios sie selbst baut,
- Betrieb aus dem Internet (F-2), Übernahme der Portalkonten (F-10).
Nicht übernommen: die Sicherheitsmängel S1 bis S7 (anonyme Admin-Registrierung, Reset-Token in der Antwort,
Passwort im Log, fast unbefristetes Token, ableitbares Master-Passwort u. a.; `A24` 3.3), der Sonderfall Rolle
`303`, die Fassaden RAPAPI, Storganise und Absenzio ohne Controller (`A24` 7, 8).

**Nicht in Teil 4:** Auftrags- und Preisregeln (Teil 1), Tracking-Anzeige (Teil 5 liefert die Abfrage).
**Abgrenzung:** Portalkonten sind keine internen Benutzer (das Modul Stammdaten bleibt für Mitarbeitende); ein
Portalauftrag ist ein gewöhnlicher Helios-Auftrag, angelegt über Teil 1.
**Quellen:** `DX/wmsapi/XS2.WMSWebApi/XS2/AbsenzioAPI/Controllers/*.cs`, `Models/*.cs`, `Startup.cs`;
`DX/wmsapi/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMSApiAccount.cs`, `clsWMSApiv2.cs` (neuere Fassung);
`WSQL/procedures/usp_WEBAPI_*`; `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql`,
`usp_ORDE_DeleteOrderWithoutReference.sql`; `WCTX/ContextAccessWeb`; `WSQL/tables/AspNet*.sql`,
`xst_WMSContext*.sql`; `A24`.

### 4.6 Teil 5: Sendungsverfolgung und Box-Tracking

**Umfang.** Tracking-Stufen je Seriennummer und Auftrag (Einlagerung ab 20 abwärts gezählt bis 29, Auslagerung ab
30 aufwärts bis 39, Texte aus der Typgruppe 1675; `WSQL/procedures/usp_WEBAPI_TR_SD_ORDE_GetOrderDetailList.sql:28-31`,
`:103-110`, `:130`, `:142`), Erfassung am Gerät (Seite in der Scanner-App), Prüfung der Seriennummer gegen Auftrag
und Lagerkunde, Anzeige in Maske und Portal, Excel «Tracking» als Liste, Übernahme des Journals (10'665).
Box-Tracking: Bestand und Zweck der Datenbank `XS_BOX_DATA` festhalten (Gebäude, Mitarbeiter, Aufträge, Boxen;
`BINV`) und je nach F-7 ablösen, archivieren oder weglassen.

**Nicht in Teil 5:** Die Grundstufen 20 und 30 beim Ein- und Auslagern auf Auftrag schreibt der Buchungsdienst
(Teil 1; `WSQL/tables/tblItemSerialTrackingJournal.sql:5`). **Abgrenzung:** keine eigene App; Gerät = Teil 3,
Portal = Teil 4.
**Quellen:** `DX/wmsapi/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMSTrackingApi.cs`;
`WSQL/procedures/usp_WEBAPI_TR_SD_*`, `Esp_EXCEL_Tracking.sql`; `WSQL/tables/tblItemSerialTrackingJournal.sql`;
`DX/XSBoxTracking/` (verschleiert, nur Namen); `BINV`; `A24` 7.

### 4.7 Abgrenzung zu Lager, Kundenlager, Mietkonto und Materialschein (zusammengefasst)

| Gegenstand | gehört | WMS-Teile |
|---|---|---|
| Lagerort, Bestand, Bewegung, Inventur, `IStockBookingService`, Maske «Lager» | `LE` (LK, LS, LB, LD, LN) | Teil 1 liefert Spalten (Kürzel, Masse, Paletten) und bucht nur über den Dienst; Teil 2 den WMS-Zusatz der Maske |
| Kundengüter, Güterjournal, Lagermiete, Belegung | `KE` | keine; WMS-Kundenartikel sind ein anderer Stamm |
| Mietkonto beider Arten, Mietperioden | `ME` | Teil 1 bedient `IRentSerialNumbers` |
| Materialschein-Masken und -Papiere | `MS` | der Lieferschein WMS gehört zu Teil 2 (`MS:73`) |
| Seriennummern des ERP-Lagers | bisher «Scanner-Paket» (`LE:765`) | Teil 1 (C-080) |
| Scanner im ERP-Lager | entfällt als eigenes Paket (`GP` G-3) | Teil 3, nur nach F-11 |

---

## 5. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; je mit vorläufiger Annahme, nach Wichtigkeit. Stand der Erhebung; die
zusammengeführte Liste mit den Fragen der Teilentwürfe steht in § 8 (die Nummern F-1 bis F-12 bleiben).

| Nr. | Frage | Warum | Vorläufige Annahme | Teil |
|---|---|---|---|---|
| F-1 | **Kundenportal.** Wer betreibt das Portal-Frontend, das die Lagerkunden benutzen (Quellcode, Firma), und muss es am Stichtag unverändert weiterlaufen – dann baut Helios die alte Schnittstelle samt Schreibfehlern, GET mit Body und HTTP 400 bei leeren Ergebnissen nach –, oder darf Helios eine neue Schnittstelle und eine eigene Portal-Oberfläche bauen? | Das Frontend liegt nicht vor (`A24` O1); `GP` G-4 lässt das offen | Neue, gesicherte Schnittstelle; Helios baut eine eigene schlanke Portal-Oberfläche (Aufträge, Artikel, Adressen, Benutzer); die alte wird nicht nachgebaut | 4 |
| F-2 | **Erreichbarkeit.** Darf ein Teil von Helios aus dem Internet erreichbar sein (Portal, Tracking; heute eigene Hosts der Web-API)? | Lagerkunden und Fahrer greifen von aussen zu | Ja: eigener Portal-Host vor Helios, der nur die Portal- und Tracking-Endpunkte durchlässt | 4, 5 |
| F-3 | **Scanner-App.** Die heutige App kann nicht unverändert weiterlaufen (sie ruft SQL-Server-Prozeduren direkt auf). Ist eine Web-App im Browser des Handgeräts recht (Scan als Tastatureingabe), oder wird eine installierte Android-App verlangt? | Umsetzung und Verteilung | Web-App in Helios auf denselben Geräten | 3 |
| F-4 | **Geräte.** Wie viele Handscanner welcher Modelle (Zebra, Datalogic, Android-Version) sind im Einsatz, welche Etikettendrucker, und sind ältere Windows-CE-Geräte (Psion WorkAbout Pro mit RFID-Leser) noch in Gebrauch? | Tests, Scan-Einstellungen, Etikettenformate | Nur Android-Geräte beider Hersteller wie heute; keine Windows-CE-Geräte, kein RFID; Etiketten als PDF in den heutigen Formaten | 3, 2 |
| F-5 | **Anmeldung am Scanner.** Heute genügt die Personal-Nr. ohne Passwort. Genügt künftig Personal-Nr. plus persönliche PIN? | Wer die Nummer kennt, bucht heute in fremdem Namen (`A27` 5) | Personal-Nr. + PIN; Rechte «Buchen», «Aufträge», «Seriennummern erfassen» | 3 |
| F-6 | **Sendungsverfolgung.** Wer erfasst heute die Tracking-Stufen (Gerät, Programm), und muss das am Stichtag laufen? Der Client liegt nicht vor. | 10'665 Journalzeilen, Host «WMSTracking» unbekannt | Ja; als Seite der Scanner-App, Anzeige im Portal | 5 |
| F-7 | **Box-Tracking.** Wird `XSBoxTracking` mit der Datenbank `XS_BOX_DATA` (318'904 Box-Zeilen, Prozeduren zuletzt 2020) noch benutzt? | eigenständiges Programm, nirgends verknüpft | Nicht mehr in Gebrauch; nicht nachbauen, Datenbank archivieren, nicht übernehmen | 5 |
| F-8 | **Abrechnung der Lagerkunden.** Wie werden die Lagerkunden heute fakturiert: Leistungspositionen der Lageraufträge über die Rechnung, Lagergebühren nach «Anzahl Paletten» und Schrittkosten nach der Excel-«Abrechnungsliste» von Hand? Soll Helios das automatisch fakturieren? | Die WMS-Prozeduren rechnen Kosten und Paletten, erzeugen aber keine Rechnung | Wie heute: Leistungspositionen über die Helios-Rechnung, Paletten und Schrittkosten als Listen; keine automatische Rechnung | 1, 2 |
| F-9 | **Bestandshistorie.** 2,5 Mio. Tageszeilen (rund 523 MB) übernehmen? | analog C-089 (Mietverlauf nicht übernommen) | Summen (11'268 Läufe und Totale) übernehmen, Detailzeilen nicht; der Nachtlauf beginnt am Stichtag | 1 |
| F-10 | **Portalkonten.** Ist es zumutbar, dass alle 126 Portalbenutzer am Stichtag per Mail-Link ein neues Passwort setzen? | Passwörter werden aus Sicherheitsgründen nicht übernommen | Ja: Konten, Rollen und Rechte übernehmen, Passwort neu setzen | 4 |
| F-11 | **ERP-Handscanner.** C-080 hält fest, dass im WMS gescannt wird. Im ERP gibt es aber 69'258 Scannerbuchungen (`xst_trtScannerMove`) und Scannerprozeduren `SDsp2_*`, zuletzt 2025-01-06 geändert. Wird das Mietmaterial des ERP-Lagers heute noch mit einem Scanner gebucht? | Der Beleg widerspricht möglicherweise C-080 | Nein, wie C-080; die Scanner-App wird so gebaut, dass ERP-Funktionen später über `IStockBookingService` dazukommen können | 3 |
| F-12 | **Excel-Auswertungen.** Sollen die 16 Excel-Mappen im Ordner `XS_Lager` durch Listen in Helios mit Excel-Export ersetzt werden (eine direkte Verbindung von Excel zur Helios-Datenbank ist nicht vorgesehen)? | Excel greift heute direkt auf die Datenbank zu | Ja, alle 16 als Listen | 2 |

Annahmen, die nicht gefragt werden (bei der Abnahme zu bestätigen): Offene Scanner-Zwischenstände werden vor dem
Stichtag abgeschlossen; Monatsdossiers werden mit Monat und Jahr gebildet (Fehler des Originals, nach A25 5.3);
fest codierte Benutzernummern werden Einstellungen (`ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:194`);
Importtabellen, Löschprotokolle, Druckwarteschlange und leere Tabellen werden nicht übernommen.

---

## 6. Quellen

Für diese Gliederung gelesen bzw. ausgewertet:
- `H/docs/geschaeft/warehouse-gesamtplan.md` (1-140, Abschnitte 3.2, 3.7, 4.1, 5, 6), `kundenlager-entwurf.md`
  (3.1-3.3, 6.6), `lager-entwurf.md` (Kopf, 3.1-3.3, 6.6, 6.7, Fundstelle 765), `mietkonto-entwurf.md` (Fundstellen
  Seriennummern, 8.4), `materialschein-entwurf.md` (Fundstellen WMS, Status), `auftrag-entwurf.md` (Status 20-25),
  `_auftrag-bau.md` (Lager-Wellen, Regeln), `H/docs/abweichungen-vom-original.md` (C-070 bis C-089).
- `A24`, `A25`, `A27` vollständig.
- `CMP` (`databases`, `diffs[4]`), `INV`, `EINV` und `BINV` (`table_row_counts`, `objects`), `JOBS`, `XLS`
  (`XS_Lager\*`), `WIDX`, `DIDX`, `WCMD`, `WRAW/columns.json` gegen die ERP-Spalten, `WRAW/index_size_stats.json`.
- `WCTX/Dispo` (Menü 105-200), Befehle der Masken `Warehouse`, `Item`, `CompanyDepartment`, `ItemPriceModel`,
  `OrderAdd`, `ContextAccessWeb`, `ItemBooking`, `Order`, `Project`, `Scheduling`, `User`, `Role` (Vergleich mit `DCTX`).
- `WSQL/triggers/*` (Kopf, ERP-Zugriffe), `WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:40-150`;
  `WSQL/tables/tblCompanyDepartment.sql`, `tblItemSerialNo.sql`, `tblItemSerialNoJournal.sql`,
  `tblItemSerialTrackingJournal.sql`, `tblItemPriceModelDetail.sql`, `tblItemPriceModelSteps.sql`,
  `xst_trtWMSStockHistoryDetail.sql`, `tblItemGroup.sql`; Kopf und Fundstellen von `usp_WMS_ORDE_GetOrderStepsCost`,
  `usp_WEBAPI_ITEM_GetItemPrice`, `usp_WMS_WARE_SaveInventoryHistory`, `usp_WEBAPI_TR_SD_*`,
  `usp_WMS_SD_ORDE_SaveOrderStatus`, `usp_WMS_SD_WARE_SaveMoveOutOrder`, `usp_WEBAPI_ITEM_SaveItemGroup`,
  `usp_WEBAPI_ITEM_Import`; `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql` (1-25, 190-197, 327),
  `ESQL/tables/xst_trtScannerMove.sql` (Kopf), `SDsp2_*`/`SDsp_*` (Kopf).
- `DX/`: `XSBoxTracking` (Assembly-Angaben, Methodennamen), `Scanner_XSStockSD`, `Scanner_XSStockSDcs`,
  `Scanner_FAWarehouse`, `Scanner_XSCAEN` (Assembly-Angaben, Projektdatei, Prozedurnamen),
  `wmsapi/…/clsWMSTrackingApi.cs` (Methoden), `XSWMS/…/clsMobile.cs:126-177` (`SendNotification`),
  `XSWMS/…/clsWMS.cs:28-55` (`PrintItemLists`).
- Helios-Code: `src/Modules/Helios.Modules.Warehouse/**` (nur Gerüst, kein WMS-Code), `Order.Domain/Orders/OrderEntry.cs`,
  `OrderPosition.cs`, `Project.Domain/Dossiers/Dossier.cs`, `SystemAdmin.Domain/Identity/User.cs`,
  `SystemAdmin.Domain/Departments/Department.cs`, `Item.Domain/Items/ItemDefinition.cs`,
  `Item.Infrastructure/Persistence/Items/ItemConfiguration.cs`, `tools/Helios.LegacyImport/CustomerImport.cs`.

Nicht geöffnet: `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`,
`output/sys/**/applications.json`, Verbindungsdateien der dekompilierten Programme (`ConnectionString.cs`,
`clsConfig.cs`).

---

## 7. Bauwellen WMS (Abgleich 26.11.2026, verbindlich; Stand der Wellen 08.12.2026 in 7.6)

Grundlage: die Pakete der fünf Entwürfe – Teil 1 WK, WS, WL, WB, WA, WH (neu 08.12.2026: Handbuchung der Kundenartikel),
WU · Teil 2 OX, OD, OL, OM, OA, OW · Teil 3 S1 bis S6 ·
Teil 4 WP1 bis WP6 · Teil 5 TRK, TRE, TRA, TRO, TRU, TRB – und die Regel des `GP` 4.1: In einer Welle ändern keine zwei
Pakete denselben Ordner oder dieselbe Datei, gemeinsame Dateien nur der Koordinator, ein Paket programmiert gegen
Signaturen derselben oder früherer Wellen. Der Vorschlag in § 4.1 (W5 bis W7 nach W1 bis W4) ist hiermit ersetzt.

**Stand 08.12.2026:** Die Lager-Welle W4 läuft ohne WMS-Pakete; damit gilt der Rückfall aus 7.1 Begründung 7. Die
WMS-Wellen heissen jetzt **W5, W6, W7** (7.6). 7.1 bis 7.4 bleiben als Herleitung stehen; die dort genannten WMS-Wellen
«W4», «W5», «W6» sind als W5, W6, W7 zu lesen, soweit die Stelle nicht schon nachgeführt ist.

### 7.1 Entscheid: verzahnt ab W4 (26.11.2026; abgelöst durch den Rückfall, 7.6)

| Welle | Lager-Pakete (`GP` 4.1) | WMS-Pakete | Nutzbar danach |
|---|---|---|---|
| vor W4 | – | Vorarbeiten des Koordinators: V-P1 (Passwort- und Token-Hilfen nach `Helios.Shared`, Teil 4 6.6); VW-1 am gebauten LB bestätigen (`BookAsync` speichert nicht, Teil 1 8.0) | – |
| **W4** | KO, LN, PL, PO | Teil 1: **WK, WS, WL, WB, WA, WU** · Teil 5: **TRK** · Teil 2: **OX** · Teil 3: **S2** | WMS-Daten übernehmbar (Probeläufe `wms-clients` bis `wms-history`), Buchungsdienst, Lageraufträge, Preise, Nachtlauf (ohne Oberfläche); Strichcode, Bild und `.xlsx` im Druck; Handgeräte und PIN in den Stammdaten |
| **W5** | – | Teil 2: **OD, OL, OM, OA, OW** · Teil 3: **S1, S3, S4, S5, S6** · Teil 4: **WP1, WP2, WP3, WP4, WP6** | Masken, Druck und 16 Listen; Scanner-App mit sechs Funktionen; Portal-Schnittstelle mit Konten, Rechten, Aufträgen und Mails |
| **W6** | – | Teil 5: **TRE, TRA, TRO, TRU** · Teil 4: **WP5** | Tracking am Gerät, in den Masken, in der Liste und im Portal; Maske «Zugriffsberechtigung Web», Bereich «Portal», Portal-Oberfläche (oder Fassade nach F-1) |
| unabhängig, vor dem Stichtag | – | TRB (Archiv `XS_BOX_DATA` nach F-7; zuerst Schema-Auszug) | – |

Begründung:

1. Teil 1 braucht nur W1 bis W3: LK und MK (W1: Lagerort, Zähler, modulweite Ports, `IRentSerialNumbers`), LS (W2), LB
   (W3: `IStockBookingService`); für die Übernahme laufen LU und MU vorher (Teil 1 8.0) [Abgeleitet aus den
   Voraussetzungen der Pakete]. KO, LN, PL, PO brauchen nichts von Teil 1 und Teil 1 nichts von ihnen.
2. Kein Ordner und keine Datei gemeinsam mit KO, LN, PL, PO (7.2).
3. TRK muss in die Welle von Teil 1, weil der Buchungsdienst die Grundstufen über `IWmsTrackingJournal` schreibt (Teil 5
   8.0 Punkt 1). OX liegt nur in `Helios.Shared` und kommt mit, damit OD und OL in W5 Strichcode, Bild und `.xlsx`
   vorfinden; damit ist auch `PrintQrCode` (`LE` VL-5, `GP` 3.5) erledigt.
4. S2 hängt nur am Modul Stammdaten (Teil 3 8.0) und an V-P1; in W4 entlastet es W5 und lässt Zeit für die Einrichtung der
   Geräte (F-4, F-5).
5. Teil 2, 3 und 4 brauchen die Verträge von Teil 1 (Teil 1 6.6) und teilen untereinander keinen Ordner; WP4 programmiert
   gegen `IWmsOrderConfirmationDocument` von OD derselben Welle.
6. Teil 5 ausser TRK braucht Geräteanmeldung und App-Rahmen (S2, S1, S6), die Portal-Anmeldung (WP1, WP2) und die
   Einsatzstellen der Masken (OA, OM); WP5 braucht die Routen von WP2 bis WP4 und die Maske «Lagerkunde» (OM).
7. Gewinn: eine Welle weniger als in § 4.1. **Rückfall** bei zu wenig Agenten oder wenn W3 nicht stabil ist: Teil 1 mit
   TRK, OX und S2 als eigene Welle W5 nach W4; alles Übrige rückt um eine Welle (W6, W7) ohne weitere Änderung. Die
   Zusammenlegungen «bei weniger Agenten» der Entwürfe gelten weiter.
8. `GP` G-3 (Lager-Scanner) geht in Teil 3 auf, `GP` G-4 (Portal und Android-Scanner) ist mit Teil 3 und Teil 4 umgesetzt
   (neue, gesicherte Schnittstellen; F-1, F-3 als Bestätigung).

### 7.2 Ordnerprüfung (Oberordner, in denen mehrere Pakete arbeiten)

Stand 08.12.2026: Die Spalten tragen die Wellen nach 7.6. Die in der ersten Spalte genannten Lager-Pakete PL und PO
laufen schon in W4 (mit KO, LN und NZ); ihre Ordner bleiben von den WMS-Paketen getrennt.

| Oberordner | W5 (am 26.11. «W4») | W6 (am 26.11. «W5») | W7 (am 26.11. «W6») |
|---|---|---|---|
| `W/Domain/Wms/`, `W/Infrastructure/Persistence/Wms/` | WK (ohne `Devices/`, `Portal/`, `Tracking/`), TRK `Tracking/` | S1 `Devices/`, WP1 `Portal/` | – |
| `W/Application/Wms/` | WK `Common/`; WS `Clients/`, `Items/`, `Pricing/`; WL `Locations/`, `Serials/`, `History/`; WB `Bookings/`; WH `DeskBookings/` (neu 08.12.2026); WA `Orders/`; TRK `Tracking/Common/` | OD `Printing/`; OL `Reports/`; S1 `Devices/Common/`, `Devices/Drafts/`; S3 `Devices/Orders/`; S4 `Devices/Functions/`, `Devices/Info/`; S5 `Devices/Setup/`; WP1 `Portal/Common/`; WP2 `Portal/Accounts/`, `Portal/Access/`; WP3 `Portal/Catalog/`; WP4 `Portal/Orders/`, `Portal/Notifications/` | TRE `Tracking/Capture/`, TRA `Tracking/Views/` |
| `W/Infrastructure/Wms/`, `W/Api/Wms/` | WS, WL, WB, WA, WH (je eigene Unterordner; WH `DeskBookings/`) | OD, OL, S1, S3, S4, S5, WP2, WP3, WP4 (je eigene Unterordner) | TRE, TRA (`Tracking/…`); WP5 nur in Variante B `Portal/Legacy/` |
| `I/Warehouse/Wms/` | WK `Core/` und `WmsIntegrationRegistration.cs` (danach gemeinsame Datei); WA `Orders/`; TRK `Tracking/` | OD `Printing/`; WP2 `Portal/` | – |
| `O/` (Auftrag) | WA `Application/Integration/Wms/`, `Domain/Wms/`, `Infrastructure/Persistence/Wms/`; PL `PaperLists/` und benannt `Domain/Orders/OrderTask.cs` | OD `Application/Integration/WmsPrint/` | – |
| `P/` (Dossier) | WA `Application/DossierIntegration/WarehouseDossierCommands.cs`, benannt `Domain/Dossiers/Dossier.cs` | – | – |
| Dateien von LK, LB und LS | WK benannt `StorageLocation.cs`, `StorageLocationConfiguration.cs`; **keine** Datei von LB (die benannte Änderung an `BookStock` nach VW-4 ist am 08.12.2026 gestrichen; WH schützt `BookStock` mit einem eigenen vorgeschalteten Schritt in `W/Application/Wms/DeskBookings/`, Kern WR-98, 8.9; Rückfall dort genannt) | keine Datei von LB oder LS durch ein Paket; die Einsatzstellen von OA in `WEB/warehouse/structure/WarehousePage.tsx` und im Dialog von LB setzt der Koordinator (Masken 6.5) | – |
| Modul Stammdaten (`SA/`), `WEB/systemadmin/` | S2 (`Identity/Devices/`, benannte Dateien nach Teil 3 8.0) | – | – |
| `src/Helios.Shared/` | OX (`Printing/PrintCodes.cs`, `Spreadsheets/`, `Barcodes/`; benannt `PrintDocumentBuilder.cs`, `PrintDocumentChecker.cs`) | – | – |
| `WEB/warehouse/wms/` | – | OM `clients/`, `items/`, `catalog/`, `pricing/`, `shared/`; OA `orders/`, `structure/`, `desk/` (Handbuchung, neu 08.12.2026); OW `reports/`; S5 `scanner/admin/`; S6 `scanner/app/` | TRO `tracking/`; WP5 `portal-admin/` |
| `WEB/order/`, `web/` | PO `order/papers/` | OA benannt `order/orders/extensions.ts`, `order/orders/tasks/PositionGrid.tsx`; S6 `web/scanner.html` | WP5 `web/src/portal/`, `web/portal.html` |
| `IMP/` | WU (`Wms{Client,Item,Picture,Location,Stock,Serial,Order,Pricing,History,Check}…`, `WmsImportSupport.cs`, `SerialNumberImport*.cs`; Exporte der elf Befehle) | OL `XsLagerDeskCheck*`; OW `XsLagerDeskRights*`; S5 `WmsScannerUserCheck.cs`, `WmsBarcodeRuleImport.cs`, `WmsScanDraftCheck.cs`; WP6 `Portal*` (je mit eigenen Exporten) | TRU `WmsTracking*`, `exports/wms-tracking.*` |
| Tests | je Paket eigener Unterordner (`TW/Wms/<Teil>/`, `TI/Warehouse/Wms/<Teil>/`, `TO/Integration/Wms/`, `TSA/Devices/`, `TSP/…`) | dito | dito |

### 7.3 Was der Koordinator je Welle zusammenführt

Wellen nach 7.6 (Stand 08.12.2026; am 26.11. «vor W4», «nach W4», «nach W5», «nach W6»).

- **Vor W5:** V-P1 (erledigt, Commit `a4b88ad`); VW-1 am gebauten LB bestätigen; Verweise des Testprojekts bestehen
  (`GP` G-W24). Neu 08.12.2026 (Kern 8.0): VW-4 ist gestrichen; **VW-5** (festgelegt in der Nachbesserung
  08.12.2026, Kern 8.0) – die Inventur verbucht keine Korrektur auf einen Kundenartikel mit Seriennummern: Regel
  `warehouse.inventory.wms_serial_item`, geprüft im vorgeschalteten Schritt `BookInventoryWmsItemGuard` von WH vor
  `BookInventoryCorrections`; an LN geht jetzt nur: Befehl und `InventoryCorrectionInput` bleiben öffentlich mit `ItemId`
  je Korrektur, und die Maske der Inventur zeigt die Meldungen eines Ergebnisses ohne Bewegung je Zeile; **VW-6**
  (geändert in der Nachbesserung) – Maske der Rechte `WmsDeskBooking` mit Präfix `warehouse.wms.deskbookings` in
  `MenuCatalog.cs` `PermissionPrefixes` und unter `screens` in `menu.json`, ohne Menüknoten, statt eines Zusatzrechts an
  der Maske «Lager»; Entscheid, ob die vorgeschalteten Schritte `BookStockWmsItemGuard` und `BookInventoryWmsItemGuard`
  (Pipeline-Schritte für einen einzelnen Befehl, im Code neu) recht sind oder je der Rückfall gilt (Kern 8.9).
- **Nach W5:** je Kontext eine Migration (`GP` 1.2): `WarehouseWms` (Tabellen von WK 3.3 bis 3.12, Spalten und Index an
  `storage_locations` 3.7, `wms_tracking_entries` von TRK), im Auftrag `OrderWarehouseRequests` (WA), im
  `SystemAdminDbContext` `DeviceSignIn` (S2). `W/Infrastructure/DependencyInjection.cs`: `AddWmsFoundation()`,
  `AddWmsMasterData()`, `AddWmsSerials()` (nach `AddRentalPersistence()`), `AddWmsBookings()`, `AddWmsOrders()`,
  `AddWmsDeskBookings()` (WH, nach der Anmeldung der Buchungen von LB und der Inventur von LN; meldet auch
  `BookStockWmsItemGuard` und `BookInventoryWmsItemGuard` an),
  `AddWmsTrackingFoundation()`; Masken-Katalog: Maske der Rechte `WmsDeskBooking` (`warehouse.wms.deskbookings`, ohne Menüknoten; VW-6, Nachbesserung 08.12.2026); am Ende von `AddHeliosWarehouseIntegration`: `services.AddWarehouseWmsIntegration(configuration);` (Datei
  von WK; ruft Katalog-Dekorator, Adapter von WA und `AddWarehouseWmsTrackingIntegration()`); `O/Infrastructure/DependencyInjection.cs`
  `AddOrderWms()`; `PrintingServiceCollectionExtensions.cs` `ISpreadsheetWriter` (OX); `IMP/Program.cs` elf Befehle (WU);
  `appsettings.json` `Helios:Warehouse:Wms` (WK) und `Helios:Auth` (S2); Masken-Katalog, Menü und `screens.tsx` für
  `SignInDevices` (S2).
- **Nach W6:** Migration `WarehouseWmsDevicesPortal` (S1: `wms_scan_drafts`, `wms_scan_draft_lines`, `wms_barcode_rules`;
  WP1: zehn Tabellen; erzeugt am 17.12.2026 als `20261217121858_WarehouseWmsDevicesPortal` mit 14 Tabellen – drei von
  S1, zehn von WP1 und `wms_order_portal_data` aus dem Nachzug WAP – und dem Index `(tenant_id, order_line_id)` auf
  `serial_number_journal` für L12; keine neue Migration des Auftrags); Registrierungen von OD, OL, S1, S3 bis S5, WP1 bis WP4 (die `AddWarehouseWms…Integration()`-Zeilen in
  `I/Warehouse/Wms/WmsIntegrationRegistration.cs`); `Program.cs` (WP2: Anmeldeschema, Portal-Zone); `HostCurrentUser` (V-P2);
  `vite.config.ts` (`scanner.html`); Masken-Katalog, Menü und `screens.tsx` nach OW (Teil 2), Teil 3 (`WmsScanner`,
  `WmsScannerSetup`) und Teil 4 (`ContextAccessWeb`); Einsatzstellen von OA in Auftrag und Lager, darunter neu die Hülle
  `WmsItemStorageSwitch` um den Reiter «Artikel-Lagerung» in `WEB/warehouse/structure/WarehousePage.tsx` und – Nachbesserung
  08.12.2026 – die optionale Eigenschaft `filterRow` in `WEB/warehouse/bookings/ItemStorageTab.tsx` (Datei von LB), damit die
  Zeile «Lagerkunde» am Platz des Originals steht (Masken 6.5, 8.8);
  `IMP/Program.cs` (OL, OW, S5, WP6); `appsettings.json` (`Wms:Desk`, `Wms:Scanner`, `Wms:Portal`).
- **Nach W7:** keine Migration; Einsatzstellen von TRO (Auftrag, Kundenartikel, Scanner-App, Portal) und WP5 (Bereich
  «Portal» der Maske «Lagerkunde»); `vite.config.ts` (`portal.html`); Masken-Katalog `WmsTracking`; `IMP/Program.cs`
  (`wms-tracking`).

### 7.4 Übernahme: Gesamtreihenfolge der WMS-Befehle (Schritt 6 nach `GP` 5)

Exporte nur lesend: `python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only <befehl>`. Mit der
WMS-Datenbank ist `--only` **Pflicht**: ohne liefen alle Abfragen in `IMP/exports/` gegen die WMS-Datenbank und
überschrieben die ERP-Dateien `<Tabelle>.json`, denn das Skript benennt die Ausgabe nach dem mittleren Namensteil
(`scripts/20_export_masterdata.py:71`, `:77-78`, `:87`, `:98`) [Beobachtet]. Einheitlich für alle WMS-Teile: Dateinamen
`<befehl>.WMS_<Name>.sql`; jede Abfrage liefert `DB_NAME() AS strSourceDb` und filtert `WHERE DB_NAME() =
N'XS_WMS_DATA_Welti'`, der Befehl bricht bei leerer Datei oder fremder Quelle ab (Teil 1 7.2). Gegen `XS_ERP_V250_Welti`
läuft nur `serial-numbers`. Jeder Befehl zuerst mit `--dry-run --report`. Vorschlag an den Koordinator: das Skript lehnt
`--db` ≠ ERP ohne `--only` ab (eine Zeile; bis dahin gilt die Regel).

| Schritt | Befehle in dieser Reihenfolge | Teil | braucht |
|---|---|---|---|
| 6.1 | `wms-clients` (Lagerkunden, Sparten, Standort der Benutzer, Liste 1087) | 1 | `GP` Schritt 0 (`identity`, `departments`, `customers`, `dossiers`) |
| 6.2 | `wms-items` → `wms-pictures` | 1 | 6.1; `items` |
| 6.3 | `wms-locations` → `wms-stock` | 1 | 6.2; `GP` Schritt 2 (`warehouse-locations`) |
| 6.4 | `serial-numbers --from-year 2020` (ERP) → `wms-serials` | 1 | 6.3; `GP` Schritt 1 (`rent-accounts`), Schritt 0 (`order-positions`) |
| 6.5 | `wms-orders [--create-missing]` (mit den Portaldaten aus `WMS_tblOrderAddress.json`, Nachzug W6b, A-163) → `wms-pricing` → `wms-history` | 1 | 6.4; `orders`, `order-tasks`, `order-positions`; Migration `WarehouseWmsDevicesPortal` |
| 6.6 | `portal-access` → `portal-accounts` → `portal-addresses` → `portal-settings` | 4 | 6.1 |
| 6.7 | `wms-barcode-rules`; Berichte `wms-scanner-users`, `wms-scan-drafts-check` | 3 | 6.1 |
| 6.8 | `wms-tracking` (Typ 1675 und Journal) | 5 | 6.4, 6.5 (Seriennummern, Etappen, Zeilen von Teil 1) |
| 6.9 | Prüfläufe `wms-check`, `xslager-desk-check`; Bericht `xslager-desk-rights` | 1, 2 | alles davor |

Bereinigte Doppel (§ 9): Tracking-Journal nur `wms-tracking` (nicht mehr auch `wms-serials`); Standort der Benutzer nur
`wms-clients` (nicht mehr `wms-scanner-profiles`); Portal-Felder des Lagerkunden nur `portal-settings` (nicht mehr auch
`wms-clients`); `WMS_tblUser.json` schreibt nur `wms-clients` (Teil 3 hatte denselben Namen mit anderen Spalten).

Am Stichtag (C-079, keine Brücke): XS:Lager, Scanner-App und `wmsapi` anhalten; offene Zwischenstände abschliessen
(`wms-scan-drafts-check` zeigt 0); Exporte neu ziehen; 6.1 bis 6.9 erneut (nur neue Zeilen); Abweichungen zwischen
Bestand und Seriennummern – sie stammen vor allem aus den Handbuchungen am Desktop von XS:Lager, die keine Seriennummer
ändern (Kern F-WK-31) – in dieser Reihenfolge (Kern WR-97, 7.4; Frage Q-WK-8, entschieden 15.12.2026, C-097): Liste aus
`wms-check` mit dem Fachbereich klären und falsche Bestände mit der Handbuchung berichtigen, dann `wms-align --dry-run
--report` (Vorschau mit Vorschlag) und `wms-align --selection` bzw. `AlignSerialStock`: die Angleichung richtet die
Seriennummern nach dem **Bestand** (fehlende entstehen neu, ihre Etiketten werden danach gedruckt; überzählige werden
nach Vorschau und Auswahl ausgebucht) und ändert keinen Bestand (Nachzug WN, A-148); danach Einladungen der Portalkonten (Teil 4 W-P2); Download-Ordner der App löschen und
Datenbankkonto der App sperren (Teil 3 5.12; Zugangsdaten vorhanden).

### 7.5 Bewusste Abweichungen vom Gesamtplan

- Zusatzrechte an der Maske «Lager» `warehouse.stock.wmsbins`, `.wmsbinsdelete`, `.wmsclosetask` statt eines Präfixes
  `warehouse.wms…` (`GP` 1.2): Rechte hängen nur an Masken
  (`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/MenuCatalog.cs:131-173`), die
  Funktionen liegen in der Maske «Lager» (Teil 2 3.5; Zuordnung aller Rechte in Teil 1 4.9). Das am 08.12.2026
  vorgesehene Zusatzrecht `.wmsbook` ist mit der Nachbesserung gestrichen: Ein Zusatzrecht folgt aus «Ändern» oder
  «Löschen» derselben Maske und trennt keine Benutzer innerhalb der Maske. Die Handbuchung der Kundenartikel hat deshalb
  eine **eigene Maske der Rechte ohne Menüeintrag**, `WmsDeskBooking` «Lager: Kundenartikel buchen» mit Präfix
  `warehouse.wms.deskbookings` (Muster `WmsScanner`; Kern 4.9, WR-99, VW-6; Teil 2 3.5).
- Einstiege ausserhalb `WEB/warehouse/wms/`: `web/scanner.html` (Teil 3), `web/src/portal/**`, `web/portal.html` und die
  Routen `/api/portal/v1` (Teil 4: eigener Host, eigenes Anmeldeschema).
- Zulieferungen ausserhalb des Moduls Lager: Stammdaten (S2), `Helios.Shared` (OX, V-P1), Auftrag (WA, OD), Dossier (WA).
- Für `GP` 2.1 bei der nächsten Überarbeitung: `storage_locations` schreiben auch WL und WU; `stock_balances` und
  `stock_movements` auch WU (Übernahme) und WB über `IStockBookingService`; der Adapter von `IRentSerialNumbers` ist WL
  (`GP:259`); `PrintQrCode` (VL-5) ist mit OX erledigt.

### 7.6 Stand 08.12.2026: Wellen W5 bis W7 und das neue Paket WH

Die Lager-Welle W4 (KO, LN, PL, PO und NZ) läuft ohne WMS-Pakete; gleichzeitig wurden die Entwürfe nach den Entscheiden
des Auftraggebers nachgeführt (Register C-095, § 8, § 9 «Abgleich 08.12.2026»). Damit gilt der Rückfall aus 7.1
Begründung 7: Die WMS-Pakete rücken um eine Welle, ihre Zusammensetzung bleibt.

| Welle | Lager-Pakete | WMS-Pakete | Nutzbar danach |
|---|---|---|---|
| W4 (läuft) | KO, LN, PL, PO, NZ | – | – |
| vor W5 | – | Vorarbeiten des Koordinators nach 7.3 «Vor W5»: VW-1, **VW-5** (an LN jetzt; gebaut von WH), **VW-6** (Maske der Rechte `WmsDeskBooking`), Entscheid zu den Schritten `BookStockWmsItemGuard` und `BookInventoryWmsItemGuard`; V-P1 ist erledigt | – |
| **W5** | – | Teil 1: **WK, WS, WL, WB, WA, WH, WU** · Teil 5: **TRK** · Teil 2: **OX** · Teil 3: **S2** | wie 7.1 Zeile «W4»; dazu die Handbuchung der Kundenartikel mit Seriennummern über die Route `desk-bookings` (noch ohne Oberfläche) und der Schutz von `BookStock` und der Inventur vor Kundenartikeln (mit Seriennummern) |
| **W6** | – | Teil 2: **OD, OL, OM, OA, OW** · Teil 3: **S1, S3, S4, S5, S6** · Teil 4: **WP1, WP2, WP3, WP4, WP6** | wie 7.1 Zeile «W5»; dazu die Handbuchung der Kundenartikel im Reiter «Artikel-Lagerung» der Maske «Lager» (OA) und die Palettenlisten mit beiden Zahlen (OL) |
| **W7** | – | Teil 5: **TRE, TRA, TRO, TRU** · Teil 4: **WP5** | wie 7.1 Zeile «W6» |
| unabhängig, vor dem Stichtag | – | TRB | – |

1. **WH gehört in W5** (Kern 8.1, 8.9): Das Paket braucht nur Gebautes (LB aus W3 im Stand nach NZ, LS aus W2) und die
   Signaturen von WB, WA, WS, WL derselben Welle; es hat eigene Ordner (`…/Wms/DeskBookings/` in Application,
   Infrastructure, Api und Tests) und ändert keine Datei von LB und keine von LN (Nachbesserung 08.12.2026: dazu LN aus
   W4 für den Schritt vor der Inventur, VW-5). Zusammengeführt wird in der Reihenfolge WK, WB, WA, WS,
   WL, WH, WU. Die Oberfläche der Handbuchung baut **OA in W6** (`WEB/warehouse/wms/desk/`, Masken 8.6), weil sie die
   Routen von WH und die gemeinsamen Bausteine von OM braucht.
2. **Keine neue Überschneidung:** WH teilt keinen Ordner mit WB (`…/Wms/Bookings/`) oder LB (`W/Application/Bookings/`);
   OA teilt `desk/` mit keinem Paket (7.2).
3. **Lesehilfe:** Kern, Masken- und Scanner-Entwurf tragen den Vermerk «W4 → W5, W5 → W6» im Kopf. Der Portal- und der
   Tracking-Entwurf sowie § 4, § 5 und die Kurzfassung dieser Gliederung sind **nicht** nachgeführt (ausserhalb des
   Auftrags vom 08.12.2026); dort genannte WMS-Wellen sind um eins zu erhöhen, bis der Koordinator sie nachzieht.
4. **Bestätigung durch den Koordinator:** Die Verschiebung folgt aus dem Stand von W4, nicht aus einem eigenen Entscheid
   des Auftraggebers. Sollen einzelne Pakete ohne Abhängigkeit zu Teil 1 (S2, OX) doch vorgezogen werden, ändert das an
   den Ordnern nichts (7.2).

### 7.7 Stand 15.12.2026: W6 und W7 nach den Antworten des Auftraggebers

Die Antworten vom 15.12.2026 (Register C-097, § 8) ändern die Zusammensetzung von W6 und W7, nicht die Ordner (7.2).
Verbindlich für die Aufträge der Wellen ist diese Tabelle; 7.6 bleibt als Herleitung.

| Welle | WMS-Pakete | Änderung gegen 7.6 |
|---|---|---|
| **W5** (fertig 15.12.2026) | WK, WS, WL, WB, WA, WH, WU · TRK · OX · S2 | beim Zusammenführen `Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins` = `true` (Q-WK-7 (c)); Stand im Bauauftrag «Stand nach WMS-Welle W5» |
| **W6** (fertig 17.12.2026) | Teil 2: **OD, OL, OM, OA, OW** · Teil 3: **S1, S3, S4, S5, S6** · Teil 4: **WP1, WP2, WP3, WP4, WP6** · Nachzug Teil 1: **WN** · Übernahme: **WU2** | OW: eigener Menüpunkt «WMS» auf oberster Ebene (F-WM-7; der Test der Oberpunkte zählt dann einen mehr), Masken im gewohnten Aussehen von XS:Lager; OM ohne Maske für Hersteller (F-WM-9, die Entität bleibt, das Portal pflegt sie); **WN** (neu): der Abgleich des Administrators richtet den Rest nach dem **Bestand** (Q-WK-8, Kern WR-97), nur in den Ordnern von WK |
| Nachzug 1 zu W6 (17.12.2026) | **WAP, WAZ, OWN** | Portalaufträge im Kern mit eigenen Portaldaten (A-156); Auftragszeile mit Dauer und «Verfügbar», Etappenlisten, Gruppen der Handbuchung, das Artikelnummer-Etikett entfällt (A-157); Dossierauswahl der Schnellerfassung nach Kunde und Sparte, lange Exporte, Sinnbilder der Scanner-App (A-158) |
| Nachzug W6b (17.12.2026) | **FW, BRV, WPT, WAK, KLN, WUP** | Fachwahl am Gerät für Mengenartikel (A-159); Barcode-Regeln mit Versionsmarke, zu grosse Portalanfragen 413, Controller-Tests des Portals (A-160); Kontakt, Kostenstelle und Abschlussdatum über den Auftrags-Port, Kopfänderungen in die Portaldaten (A-161); Dossiernummer, Frist des Excel-Exports, «Verfügbar» ohne Reparaturlager (A-162); Portaldaten der übernommenen Aufträge (A-163) |
| **W7** | Teil 4: **WP5** | TRE, TRA, TRO, TRU entfallen hier; dazu aus den Nachzügen zu W6: Etappe 1 aus der Maske «Auftrag» in die Portaldaten, Leseseite der Dokumente im Portal, «Verfügbar» ohne Reparaturlager in Portal-Katalog und Artikelauswahl (A-161, A-162) |
| nach dem Stichtag | Teil 5: **TRE, TRA, TRO, TRU** | Erfassung und Anzeige der Sendungsverfolgung (F-6); TRK aus W5 hält die Tabelle und die Übernahme |
| unabhängig, vor dem Stichtag | TRB | unverändert |

**Stand 17.12.2026: W6 fertig, mit Nachzug 1 und Nachzug W6b** (Register A-148 bis A-163; Kern-Entwurf Kopf
«Nachführung 17.12.2026»). Gebaut sind:
- **Kern (WN, A-148):** Angleichung der Seriennummern an den Bestand (C-097, Q-WK-8) mit Vorschau, Auswahl und Werkzeug
  `wms-align`; Übernahme-Nachzug zu W5 (WU2, A-155).
- **Masken und Auswertungen (Teil 2):** Druck WMS – Seriennummer-Etikett, Infoblatt, Lagerplatz-Etikette, Lieferschein
  (OD, A-149); Lager-Auswertungen L01 bis L16, Menü «WMS» und Rechte (OL, OW, A-150); Masken Lagerkunde, Kundenartikel,
  Gruppe, Kategorie, Artikel-Preismodell (OM, A-151); Auftrag mit Reiter «Möbel» und Lieferschein WMS, Schnellerfassung,
  Handbuchung in der Maske «Lager» (OA, A-152).
- **Scanner (Teil 3):** Scanlisten, Aufträge, freie Funktionen, Lagerinformation, Verwaltung und Oberfläche (S1, S3 bis
  S6, A-153).
- **Kundenportal (Teil 4):** Anmeldung, Konten, Rechte, Stammdaten, Aufträge, Benachrichtigungen und Übernahme (WP1 bis
  WP4, WP6, A-154); die Oberfläche WP5 folgt in W7.
- **Nachzüge:** die zwei Zeilen der Tabelle oben (A-156 bis A-163).
- **Migration:** `20261217121858_WarehouseWmsDevicesPortal` (17.12.2026; § 7.3 «Nach W6»): Tabellen von Teil 3 und
  Teil 4, `wms_order_portal_data` und der Index für L12; im Auftrag keine neue Migration.

Noch offen aus den Abgleichen (folgen mit W7, Register A-161, A-162; Zeile W7 oben): Nachführen der Etappe 1
(Adressen, Ausführungsdatum und -zeit) aus der Maske «Auftrag» in die Portaldaten, Dokumente der Etappe im Portal (bis
`IWmsDocumentArchive` eine Leseseite hat), «Verfügbar» ohne Reparaturlager auch im Portal-Katalog und in der
Artikelauswahl. Betrieb (keine Welle): Frist von IIS mindestens 10 min für den Excel-Export.

**Grundsatz für jeden Auftrag ab W6 (Auftraggeber 15.12.2026):** XS:Lager ist eine Kopie von XS:Dispo und trägt viele
Tabellen und Funktionen, die es nicht nutzt. Gebaut wird nur, was XS:Lager nachweislich nutzt (Fundstelle in den
Entwürfen, im Gerät, im Portal oder in den Daten von `wms-check`); ein Paket nennt für jede Maske, Liste und Route die
Fundstelle. Was ohne Fundstelle bleibt, entfällt und kommt ins Register (C-097).

---

## 8. Fragen an den Auftraggeber (zusammengeführt, Stand 08.12.2026)

Zusammengeführt aus § 5 (F-1 bis F-12) und den Entwürfen (Teil 1 Q-WK-1 bis Q-WK-6, Teil 2 F-WM-1 bis F-WM-9, Teil 3 F-S1
bis F-S9, Teil 4 F-1, F-2, F-10, P-F1 bis P-F3, Teil 5 F-6, F-7, F-T1 bis F-T3): 47 Einträge, 36 Fragen; Doppel stehen in
der Spalte «auch», neu aus dem Abgleich sind F-13 und F-14. Der Bau wartet auf keine Antwort: Jede vorläufige Annahme ist
im genannten Teil umgesetzt. Gruppen: **A** vor dem Bau der ersten WMS-Welle klären (**am 08.12.2026 beantwortet**, siehe Register C-095), **B** vor dem Stichtag, **C** bei der Abnahme.

**Stand 08.12.2026.** Alle elf Fragen der Gruppe A sind beantwortet; neun wie die Annahme, zwei anders (F-14, Q-WK-2).
Die Antworten sind in den Entwürfen nachgeführt: Teil 1 (Kopf «Nachführung 08.12.2026», 2.9, 2.11, 4.8, 4.12, 8.9),
Teil 2 (Kopf, 4.8, 4.9, 5.8, 8.6), Teil 3 (Kopf, nur Verweise); Teil 4 und Teil 5 betreffen nur Antworten «wie die
Annahme» und sind nicht geändert. Aus den zwei anders entschiedenen Fragen folgen **zwei neue Fragen der Gruppe B**
(Q-WK-7, Q-WK-8) und eine Ergänzung von F-WM-4; damit sind es 49 Einträge und 38 Fragen, davon 27 offen.

**Stand 15.12.2026 (Register C-097).** Alle Fragen der Gruppen B und C sind beantwortet, alle wie die Annahme ausser:
Q-WK-7 (c) ein umgelagertes Stück zählt in «Paletten (Lagerjournal)» nur am neuen Fach (`JournalPalletsRelocationAtBothBins`
= `true` ab dem Stichtag; (a) bleibt beim Fachbereich, Helios zeigt beide Zahlen); Q-WK-8 im Zweifel gilt der **Bestand**
(der Abgleich des Administrators richtet den Rest nach dem Bestand statt nach den Seriennummern; umgesetzt mit dem Nachzug
WN in W6, 17.12.2026, Register A-148, Kern WR-97 und 7.4); F-6 die Erfassung der Sendungsverfolgung ist am Stichtag nicht nötig (TRE, TRA,
TRO, TRU nach dem Stichtag; TRK bleibt in W5); F-WM-7 eigenes Menü «WMS» mit dem gewohnten Aussehen von XS:Lager (OW,
W6), im Code weiter Bereich `Wms` des Moduls Lager; F-WM-9 keine Maske für Hersteller (wie im Original pflegt sie das
Kundenportal; OM baut sie nicht). Grundsatz des Auftraggebers: nur Funktionen und Tabellen bauen, die XS:Lager wirklich
nutzt. Die Spalte «Vorläufige Annahme» der Tabelle gilt damit als Antwort, wo oben nichts anderes steht.

| Nr. | Gr. | Frage | Vorläufige Annahme | Teil | auch |
|---|---|---|---|---|---|
| F-1 | A | **Portal-Frontend:** Wer betreibt die Portal-Oberfläche der Lagerkunden (Firma, Quellcode), muss sie am Stichtag unverändert weiterlaufen, und gibt es daneben einen «Webshop»? | **Entschieden 08.12.2026:** wie Annahme. Variante A: neue, gesicherte Schnittstelle; Helios baut eine eigene Portal-Oberfläche (WP5) | 4 | Teil 4 F-1 |
| F-2 | A | **Erreichbarkeit aus dem Internet:** Darf Helios über einen eigenen Portal-Host erreichbar sein, unter welchem Namen, und wer betreibt den vorgeschalteten Server? | **Entschieden 08.12.2026:** wie Annahme. eigener Host vor Helios, der nur die Portal- und Tracking-Endpunkte durchlässt; neuer Name | 4, 5 | Teil 4 F-2 |
| F-3 | A | **Scanner als Web-App** im Browser des Handgeräts (Scan als Tastatureingabe, Kamera als Ersatz) statt installierter App? | **Entschieden 08.12.2026:** wie Annahme. ja | 3 | F-S1 |
| F-4 | A | **Geräte:** Welche und wie viele Zebra- und Datalogic-Geräte, welche Android-Version, gibt es eine Geräteverwaltung (MDM), sind Windows-CE-Geräte (Psion mit RFID) noch im Gebrauch, welche Etikettendrucker? | **Entschieden 08.12.2026:** wie Annahme. nur Android beider Hersteller, Einrichtung über deren Werkzeuge; kein Windows CE, kein RFID; Etiketten als PDF | 3, 2 | F-S2, F-WM-1 |
| F-5 | A | **Anmeldung am Scanner:** Genügt Personal-Nr. plus 6-stellige PIN (Start-PIN vom Administrator), Sitzung 60 Min. ohne Aktivität, höchstens 12 Std., nur auf eingerichteten Geräten? Gibt es Ausweise mit Strichcode? | **Entschieden 08.12.2026:** wie Annahme. ja; nur eingerichtete Geräte; ohne Ausweis-Scan | 3 | F-S3, F-S4 |
| F-13 | A | **WMS-Benutzer ohne ERP-Konto (neu):** XS:Lager hat 184, XS:Dispo 690 Benutzer; Mitarbeitende nur mit WMS-Konto brauchen in Helios ein Konto, um am Scanner zu buchen. Legt der Administrator sie nach dem Bericht von Hand an? | **Entschieden 08.12.2026:** wie Annahme. ja, von Hand nach dem Bericht von `wms-clients`; keine automatische Anlage | 1, 3 | Q-WK-6 |
| F-14 | A | **Handbuchungen im Desktop (neu):** Werden Kundenartikel in XS:Lager auch in der Maske «Lager» von Hand ein-, um- oder ausgebucht, oder nur am Scanner? | **Entschieden 08.12.2026:** **anders als die Annahme:** Kundenartikel werden auch am Desktop in der Maske «Lager» von Hand ein-, um- und ausgebucht. Die Sperre VW-4 entfällt; die Handbuchung muss für WMS-Lagerhäuser die Seriennummern mitführen. **Nachgeführt 08.12.2026:** Teil 1 2.11, 4.12 (WR-90 bis WR-99), Paket WH (8.9); Oberfläche Teil 2 4.8 (WR-M75 bis WR-M79), 5.8, Paket OA; Folgefrage Q-WK-8. Vorher: nur am Scanner; die Maske «Lager» sperrt WMS-Lagerhäuser für Handbuchungen (Teil 1 VW-4), Korrekturen über `AlignSerialStock` | 1 | Q-WK-5 |
| F-11 | A | **ERP-Handscanner:** Wird Mietmaterial des ERP-Lagers heute noch gescannt (`XSStockSD`, `SDsp2_*`, zuletzt 2025-01-06 geändert)? | **Entschieden 08.12.2026:** wie Annahme. nein (C-080); Erweiterung über `IStockBookingService` vorbereitet | 3 | F-S8 |
| F-8 | A | **Abrechnung der Lagerkunden:** Leistungspositionen über die Rechnung, Lagergebühren nach «Paletten», Schrittkosten nach der Abrechnungsliste von Hand – soll Helios das automatisch fakturieren? Werden die Auswertungen «Schrittkosten je Gebäude» und «je Institut» gebraucht (Prozeduren 2023/2024 ohne Aufrufer)? | **Entschieden 08.12.2026:** wie Annahme. wie heute, keine automatische Rechnung; die zwei Auswertungen werden nicht gebaut (Teil 1 W-WK-11) | 1, 2 | – |
| Q-WK-2 | A | **Kennzahl «Paletten»:** Darf Helios in Nachtlauf und Listen einheitlich Paare Kundenartikel × Fach mit Bestand zählen (die Zahl steigt gegenüber der Historie), und wird sie für die Lagergebühren benutzt? | **Entschieden 08.12.2026:** **anders als die Annahme:** wie bisher zählen. Helios baut die Zählweisen von XS:Lager je Stelle nach. **Nachgeführt 08.12.2026:** XS:Lager zählt auf zwei Arten; Helios führt beide mit eigenem Namen – «Paletten (Seriennummern)» für Nachtlauf, Historie, L03 und L04, «Paletten (Lagerjournal)» für L05 (Teil 1 2.9, WR-80 bis WR-83 mit Beispiel; Teil 2 WR-M82 bis WR-M85); Folgefrage Q-WK-7. Vorher: ja; die Listen zeigen zusätzlich «belegte Fächer»; der Prüflauf zeigt den Unterschied je Lagerkunde | 1, 2 | zu F-8 |
| Q-WK-4 | A | **Bereich und Sparte** der sechs WMS-Lagerhäuser und der Monatsdossiers ohne Lagerdossier? | **Entschieden 08.12.2026:** wie Annahme. Bereich 301, Sparte 3; je Lagerkunde änderbar | 1 | – |
| Q-WK-7 | B | **Zwei Palettenzahlen (neu 08.12.2026, folgt aus Q-WK-2):** XS:Lager zählt «Paletten» auf zwei Arten, die für denselben Lagerkunden und Tag verschieden ausfallen (Beispiel Teil 1 4.8: 4 gegen 5). Welche Zahl ist Grundlage der Lagergebühren – die aus den Seriennummern (Nachtlauf, «Paletten heute») oder die aus dem Lagerjournal («Anzahl Paletten am Tag»)? Ist gewollt, dass die erste Zahl Stücke im Zustand «an Lager über Auftrag» auslässt und einen Mengenartikel höchstens als eine Palette zählt? | beide Zahlen getrennt mit eigenem Namen; Helios zeigt beide, bis entschieden ist; Lücken wie bisher; Mengenartikel zählt als eine Palette, solange er Bestand hat; Umlagerungen des Desktops rechnet das Lagerjournal **bis zur Antwort wie heute nur am Ziel** (das alte Fach zählt weiter, bis das Stück dort abgeht) – die Berichtigung ist vorbereitet und abgeschaltet, der Bau wartet nicht (Nachbesserung 08.12.2026; Teil 1 WR-81) | 1, 2 | zu F-8 |
| Q-WK-8 | B | **Abweichungen aus den bisherigen Handbuchungen (neu 08.12.2026, folgt aus F-14):** Die Desktop-Maske von XS:Lager ändert den Bestand, ohne Seriennummern zu ändern. Nach der Übernahme stimmen Bestand und Seriennummern dort nicht überein, wo am Desktop gebucht wurde. Wer klärt die Abweichungsliste vor dem Stichtag, und gilt im Zweifel der Bestand oder die Seriennummer? | der Probelauf `wms-check` liefert die Liste; der Fachbereich klärt sie vor dem Stichtag in XS:Lager oder danach mit der Handbuchung; ~~den Rest gleicht der Administrator am Stichtag an die Seriennummern an~~ **Entschieden 15.12.2026 (C-097): anders als die Annahme**, im Zweifel gilt der Bestand: den Rest richtet der Administrator am Stichtag mit `AlignSerialStock` bzw. `wms-align` nach dem Bestand – fehlende Seriennummern neu, überzählige nach Vorschau und Auswahl ausgebucht, kein Bestand gebucht (umgesetzt WN, 17.12.2026, A-148; Kern WR-97, 7.4) | 1 | – |
| F-10 | B | **Portalkonten:** Ist es zumutbar, dass alle 126 Portalbenutzer am Stichtag per Mail-Link ein neues Passwort setzen, und wer informiert die Lagerkunden? | ja; der Auftraggeber informiert; Master-Konten werden deaktiviert übernommen | 4 | – |
| P-F1 | B | **Zweiter Faktor** für die Portal-Anmeldung? | nein; vorbereitet | 4 | – |
| P-F2 | B | **Mailadressen:** Adresse der Disposition, Absender; sollen Löschmeldungen auch an die Disposition gehen? | der Auftraggeber trägt Adressen ein; Löschmeldungen auch an die Disposition | 4 | – |
| P-F3 | B | **Sitzungsdauer im Portal** 60 Min. ohne Aktivität, höchstens 12 Std.? | ja, als Einstellung | 4 | – |
| F-6 | B | **Sendungsverfolgung:** Wer erfasst die Stufen 21–29 und 31–39 heute, mit welchem Gerät und welchen Texten, und muss das am Stichtag laufen? | ja, als Seite der Scanner-App; der Probelauf `wms-tracking` zeigt den Umfang | 5 | – |
| F-7 | B | **Box-Tracking** (Relocation Utility, `XSBoxTracking`, `XS_BOX_DATA`): noch in Gebrauch, wie lange aufbewahren? | nicht in Gebrauch; archivieren, nicht übernehmen | 5 | – |
| F-9 | B | **Bestandshistorie:** nur die 11'268 Tagessummen übernehmen, nicht die 2,5 Mio. Detailzeilen? | ja; Schalter `--with-lines` vorhanden | 1 | Q-WK-1 |
| Q-WK-3 | B | **ERP-Seriennummern-Journal** (3,3 Mio. Zeilen): genügen die Zeilen ab 2020, alle Zeilen offener Mietpositionen und die letzte Zeile je Seriennummer? | ja | 1 | – |
| F-12 | B | **Excel-Mappen:** die 16 Mappen und «Tracking» durch Listen mit `.xlsx`-Export ersetzen? | ja | 2, 5 | – |
| F-WM-6 | B | **Rechte** der 8 WMS-Rollen auf den neuen Masken? | der Administrator vergibt sie nach dem Bericht `xslager-desk-rights` | 2 | – |
| F-WM-7 | B | **Menü:** WMS-Masken an ihren Plätzen wie in XS:Lager oder in einem Untermenü? | an ihren Plätzen | 2 | – |
| F-S5 | B | **Barcode-Sonderregeln** «ima», «uzh», «87…», «71…»: welche Lagerkunden? | gelten für alle, bis sie zugeordnet sind | 3 | – |
| F-S7 | B | **Standort der Scanner-Benutzer** (heute «Kaderstufe»): bleibt er je Benutzer, und was bedeutet «IET»? | Standort je Benutzer wie heute (`wms_user_settings`), «IET» ohne Datumsgrenze | 1, 3 | – |
| F-S9 | B | **Sperre lösen**, wenn der Bearbeiter fehlt: wer darf? | Lagerleitung in der Maske «Handscanner» mit «Löschen» | 3 | – |
| F-WM-1 | C | **Etiketten:** PDF 100 × 50 mm mit QR-Code; Lagerplatz 200 × 65 mm mit Code 128? | ja, Formate als Einstellung (PDF mit F-4 am 08.12.2026 entschieden; offen nur die Masse) | 2 | zu F-4 |
| F-WM-2 | C | **Mengenartikel** in den Bewegungslisten mitzählen? | ja, mit Spalte «davon Seriennummern» | 2 | – |
| F-WM-3 | C | **Distanz** in der Abrechnungsliste? | Vorgabe-Distanz des Lagerkunden, im Filter wählbar | 2 | – |
| F-WM-4 | C | **Lagerauftrag** beim Auslagern automatisch abschliessen? Ergänzt 08.12.2026: Soll eine Handbuchung «aus Auftrag» die Lieferung bzw. Rücknahme der Etappe für die Kundenartikel abschliessen (wie am Scanner), oder sollen Teillieferungen in mehreren Handbuchungen möglich sein? | Positionen: nein, nur auf Knopf mit Rückfrage; Kundenartikel-Zeilen: die Handbuchung «aus Auftrag» schliesst die Richtung der Etappe nach Rückfrage ab (Teil 1 A-WK-18, Teil 2 WR-M78) | 1, 2 | zu F-14 |
| F-WM-5 | C | **Lieferschein WMS:** bei jeder Ausgabe ablegen, Status setzen? | Ablage ja (bis zur Dokumentablage in der Ersatz-Ablage von Teil 1), kein Statusvermerk | 2 | – |
| F-WM-8 | C | **Lagerplatz-Information:** fachlicher Grund für die festen Lagerkunden 4, 5, 6, 8? | nein; Auswahl oder «alle» | 2 | – |
| F-WM-9 | C | **Hersteller** in einer eigenen Maske pflegen? | ja | 2 | – |
| F-S6 | C | **Druck je Scannerbuchung** («Smart Device Journal») noch nötig? | nein, Beleg auf Abruf | 3 | – |
| F-T1 | C | **Tracking im Portal** zeigen, mit welchen Angaben? | ja, Stufe, Text, Zeitpunkt, ohne Namen | 5 | – |
| F-T2 | C | **Zurücknehmen** einer falsch erfassten Stufe? | ja, nur die aktuelle Stufe, mit «Löschen» der Liste | 5 | – |
| F-T3 | C | **Stufen über 30** vor dem Ausbuchen im Lager? | ja, mit Rückfrage | 5 | – |

Annahmen, die nicht gefragt werden (bei der Abnahme zu bestätigen; Einzelheiten in den Entwürfen): Masse an Fach und
Kundenartikel in Zentimetern; Feiertage wirken nicht auf die Geräteliste (wie heute; Teil 3 VF-S10 hatte sie
vorgeschlagen, entschieden nach Teil 1 WR-52); die Einlagerungsliste am Gerät zeigt Soll-Zeilen nur mit Tracking-Stufen
20 bis 29 (wie heute, `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderDetailListMoveIn.sql:59-79`); offene Zwischenstände werden
vor dem Stichtag in XS:Lager abgeschlossen; Monatsdossiers mit Monat und Jahr; Auftrags-Einlagerung erst nach
«Annehmen»; Abschluss alles oder nichts; «Lagerauftrag abschliessen» setzt wie heute auch nie ausgelagerte Positionen auf
30; feste Benutzer- und Lagerkunden-Nummern werden Einstellungen oder entfallen; Importtabellen, Löschprotokolle,
Druckwarteschlange und leere Tabellen werden nicht übernommen; Portal und Mails deutsch, Konten nur deaktivieren. Neu
08.12.2026 zur Handbuchung der Kundenartikel (Teil 1 4.12, Teil 2 4.8): Auslagern ohne Auftrag setzt die Seriennummer
auf «entsorgt» wie die freie Auslagerung am Scanner; unbekannte Seriennummern lassen sich beim Einlagern am Desktop in
einem Schritt neu erfassen; gebucht wird nur in Fächer der WMS-Lagerhäuser, nie ins Minus und immer mit Valuta heute;
die Handbuchung der Kundenartikel verlangt neben dem Recht der Maske «Lager» das Recht der eigenen Maske «Lager:
Kundenartikel buchen» (Nachbesserung 08.12.2026); die Inventur verbucht Kundenartikel mit Seriennummern nicht (VW-5).

---

## 9. Abgleich der Teilentwürfe (Änderungen vom 26.11.2026 und vom 08.12.2026)

Die Tabelle zeigt den Abgleich vom 26.11.2026; drei Zeilen sind durch die Entscheide vom 08.12.2026 überholt und so
gekennzeichnet. Die Änderungen vom 08.12.2026 stehen in 9.1. In den Entwürfen je mit «Abgleich 26.11.2026» vermerkt. Regelnummern: Teil 1 `WR-`, Teil 2 neu `WR-M`, Teil 3 `WR-S`,
Teil 4 `WR-P`, Teil 5 neu `WR-T` (vorher fielen WR-50 bis WR-76 von Teil 1, 2 und 5 zusammen).

| Befund | Art | Berichtigung (Datei, Stelle) |
|---|---|---|
| `wms_tracking_entries` hatten Teil 1 (WK, 3.1, 8.3) und Teil 5 (TRK) als Eigentümer; das Tracking-Journal übernahmen `wms-serials` und `wms-tracking` | zwei Eigentümer, doppelte Übernahme | Teil 5 besitzt Tabelle und Übernahme (wie § 3.3); Teil 1 schreibt nur über `IWmsTrackingJournal`, kein Tracking-Stand an der Seriennummer (Kern Kopf, 1, 3.1, 3.6, 7.1, 7.5, 8.3) |
| Standort der Scanner-Benutzer: `wms_user_settings` (Teil 1) und `wms_scanner_profiles` (Teil 3), beide aus `tblUser.strOccupation`, beide Exporte `WMS_tblUser.json` mit anderen Spalten | zwei Eigentümer, Exportdatei überschrieben | nur Teil 1; Teil 3 ohne Profil, Bericht `wms-scanner-users` mit eigener Datei (Scanner Kopf, 3.1, 3.4, 7, 8; Kern 3.12) |
| Portal-Felder des Lagerkunden in `WmsClient` (Teil 1), in der Maske (Teil 2) und in `wms_portal_client_settings` (Teil 4), zweimal übernommen | zwei Eigentümer | nur Teil 4, angezeigt im Bereich «Portal» (Kern 3.3, 8.3; Masken 2.12, 3.3; Portal Kopf, 3.2) |
| `IWmsDocumentArchive` als Port in Teil 1 und in Teil 2 (P-WD2) mit verschiedenen Signaturen und Rückfall | Port doppelt | Port von Teil 1, Vertrag `IWmsTaskDocumentStore`; P-WD2 entfällt (Masken 6.2, 8) |
| P-WL1 `IWmsOrderFacts` (Teil 2) doppelt zu `IWmsOrderGateway.GetTasksAsync` (Teil 1) | Port doppelt | entfällt; `IWmsOrderGateway` um `ListTaskIdsAsync`, `DossierNumber`, `FirstDeliveryAddressName` ergänzt (Kern 6.1, 6.4; Masken 6.2, 8) |
| Erwartete Verträge der Teile 2 bis 5 hatten in Teil 1 kein Gegenstück; Teil 1 bot nur Befehle | Widerspruch | verbindliche Verträge in Kern 6.6 mit Abbildung in Masken 6.1, Scanner 6.1, Portal 6.1, Tracking 6.2 |
| Geräte- und Buchungsrouten in Teil 1 und in Teil 3 | doppelte Schnittstelle | nur Teil 3 (Kern 6.5, 8.6, 8.7) |
| Rechte von Teil 1 (`wms.bookings`, `wms.locations`, `wms.admin`, `wms.pricing` …) ohne Maske, Teil 2 mit anderen Präfixen | Widerspruch | Zuordnungstabelle Kern 4.9 auf die Masken von Teil 2, 3, 4, 5 |
| WK beanspruchte ganz `W/Domain/Wms/**` und `…/Persistence/Wms/**`, in derselben Welle wie TRK (`…/Tracking/**`); WU beanspruchte `IMP/Wms*.cs`, `exports/wms-*.sql` mit den Dateien von Teil 3 und 5 | Ordner anderer Pakete | WK ohne `Devices/`, `Portal/`, `Tracking/`; WU mit einzeln genannten Dateien (Kern 8.1) |
| Namen der Gliederung in Teil 2 bis 5 (`wms_client_sites`, `wms_item_profiles`, Kundenartikel im Modul Artikel, `wms_task_states`) | Namen | Namen von Teil 1 (Masken 3.2, 3.3; Scanner 1.3; Portal 3.4; Tracking 3.3) |
| Liste «Standort» des Lagerkunden (Teil 2) ohne Tabelle in Teil 1 (`tblCompanyDepartmentLocation`, 0 Zeilen, ERP-Disposition) | Tabelle ohne Eigentümer | entfällt (Masken W-WM-12, Kern W-WK-12) |
| «Kennzeichen WMS-Lager», Vorschau von Fachgenerator, Fachlöschung und Abschluss, Druckkennzeichen setzen: von Teil 2 verlangt, in Teil 1 nicht vorhanden | fehlende Funktion | `is_wms_warehouse`, `DryRun`, `MarkSerialsPrinted` (Kern 3.7, 8.5, 8.7) |
| Handbuchung der Maske «Lager» (LB) könnte Kundenartikel-Bestand ohne Seriennummer ändern | fehlende Regel | am 26.11.: Sperre der WMS-Lagerhäuser und Frage F-14. **Überholt 08.12.2026:** Sperre gestrichen, Handbuchung mit Seriennummern (9.1) |
| «Paletten» in Teil 1 und Teil 2 verschieden gezählt; Reservierung (Stand < 25 gegen Etappe < 30), Nummer (> 0 gegen ≥ 0), Bildtypen, Distanz, Kürzellänge | Regeln widersprüchlich | nach Teil 1 (Masken WR-M01, WR-M07, WR-M14, WR-M27, WR-M71, WR-M81, WR-M96). «Paletten»: am 26.11. vereinheitlicht; **überholt 08.12.2026:** zwei Zählweisen wie im Original mit eigenem Namen (9.1; Masken WR-M82 bis WR-M85, FW-16) |
| Bestätigungs-PDF: Teil 4 erwartete `IWmsOrderConfirmationDocument` in `Wms/Reports`, Teil 2 bot nur die Fabrik | Widerspruch | OD bietet den Vertrag in `Wms/Printing` (Masken 6.4; Portal 6.2) |
| Tracking im Portal: Route und Recht in Teil 4 und 5 verschieden; Tracking-Export CSV statt des gemeinsamen `.xlsx` | Widerspruch | `orders/{id}/tracking` und `tracking`, Funktion `orders.read`; `.xlsx` über OX (Tracking 4.5, 4.6, 6.6, 6.7; Portal 6.2) |
| Feiertage in der Geräteliste: Teil 1 nein, Teil 3 ja | Widerspruch | wie Original nein, Annahme zur Abnahme (Scanner VF-S10) |
| Zwei Migrationen in W5 bzw. W6 (Teil 1 und TRK; Teil 3 und Teil 4) | gegen `GP` 1.2 | eine je Welle und Kontext (§ 7.3) |
| Exportnamen `WMS_…`, `Wms…`, `wms…` gemischt; Quellprüfung nur in Teil 1; `--only` nur in Teil 2 als Pflicht genannt | Übernahme | einheitlich § 7.4 (Masken 7.4, Portal 7.2, Scanner 7.2, Tracking 7.2) |
| Masken 6.6 nannte `MigraDocPdfRenderer.cs`, 8.1 `PrintDocumentBuilder.cs` | Widerspruch im Entwurf | `PrintDocumentBuilder.cs` (Baustein-Wechsel `Helios.Shared.Printing/PrintDocumentBuilder.cs:577-604`) |
| Funktionen ohne Teil: neun WMS-Prozeduren ohne Aufrufer (u. a. Schrittkosten je Gebäude und Institut, Verlauf je Artikel, `_OldWJ`), Abgleich Seriennummer gegen Journal, WMS-Dokumente ohne ERP-Gegenstück, WMS-Benutzer ohne Helios-Konto | Lücke | weggelassen mit Grund (Kern W-WK-11) bzw. Prüfung in `wms-check` (Kern 7.6) und Frage F-13 |
| Wellen der Entwürfe W5 bis W7 | Planung | am 26.11.: verzahnt W4 bis W6 (§ 7.1). **Überholt 08.12.2026:** wieder W5 bis W7 (Rückfall, § 7.6) |

### 9.1 Abgleich 08.12.2026 (Entscheide des Auftraggebers, Register C-095)

In den Entwürfen je mit «Nachführung 08.12.2026» vermerkt. Geändert sind Teil 1 (Kern), Teil 2 (Masken), Teil 3 (Scanner,
nur Verweise) und § 7 bis § 9 dieser Gliederung.

| Befund | Art | Berichtigung (Datei, Stelle) |
|---|---|---|
| F-14 anders entschieden: Kundenartikel werden auch am Desktop von Hand ein-, um- und ausgebucht. Die Entwürfe sperrten die Maske «Lager» für WMS-Lagerhäuser (Vorarbeit VW-4, Regel der Sperre in `BookStock`, A-WK-14) | Entscheid gegen die Annahme | Sperre, Regel und A-WK-14 gestrichen. Handbuchung mit Seriennummern neu entworfen: Kern 2.11 (Original), 4.12 (WR-90 bis WR-99, Fehlertexte), 5, 6.5, 8.1 und 8.9 (Paket WH: `BookWmsDesk`, Abfragen, Tests), A-WK-16 bis A-WK-19; Masken 2.8, 2.12, 4.8 (WR-M75 bis WR-M79), 5.8, 6.1, 6.5, 8.6, 8.9 (Prüfliste), A-WM-18, A-WM-19; Scanner Kopf, 1.3, 6.1 |
| Nachgelesen: Die Handbuchung von XS:Lager kennt keine Seriennummern; sie ändert nur Bestand und Lagerjournal, der Bestand darf negativ werden | neuer Befund am Original | Kern F-WK-31, Masken FW-26; Folgen für die Übernahme Kern 7.6 und WR-97, § 7.4; Frage Q-WK-8 |
| `BookStock` von LB sollte für die Sperre benannt geändert werden | Datei eines abgeschlossenen Pakets | keine Datei von LB geändert: vorgeschalteter Schritt `BookStockWmsItemGuard` von WH lehnt Kundenartikel in `BookStock` ab; geprüft wird der Artikel, nicht der Ort (Kern WR-98, 8.9; § 7.2) |
| Q-WK-2 anders entschieden: «Paletten» wie bisher zählen. Die Entwürfe zählten einheitlich aus dem Bestand und zeigten zusätzlich «belegte Fächer» | Entscheid gegen die Annahme | einheitliche Zählweise, Feld `Definition` der Historie und Spalte «belegte Fächer» gestrichen; Kern 2.9 (sechs Stellen des Originals mit Zeilenangabe), 3.11 (`LocationCount`), 4.8 (WR-80 bis WR-83 mit Beispiel), 4.11 (`PalletCount.OfSerials`, `PalletCount.OfJournal`), 6.6, 8.5 (`GetWmsPalletCounts`), A-WK-06; Masken 2.10, 4.9 (WR-M82 bis WR-M85 mit Beispiel), 7.3, 8.4, A-WM-17 |
| Das Original zählt «Paletten» an verschiedenen Stellen verschieden: Nachtlauf, Historie, L03 und L04 aus den Seriennummern im Zustand 1; L05 aus den Salden des Lagerjournals | Widerspruch im Original | zwei Zahlen getrennt mit eigenem Namen, «Paletten (Seriennummern)» und «Paletten (Lagerjournal)» (Kern WR-83); der Unterschied ist Frage Q-WK-7 |
| L05 des Originals rechnet eine Umlagerung des Desktops nur am Ziel | vermuteter Fehler, **bewusst noch nicht berichtigt** | Nachbesserung 08.12.2026: Helios rechnet bis zur Antwort auf Q-WK-7 (c) wie das Original; die Berichtigung (an der Quelle ab, am Ziel zu) ist vorbereitet und abgeschaltet (Kern WR-81, 4.11, A-WK-06 b; Masken WR-M85, FW-25, 7.3) |
| Inventur (LN, Lager-Welle W4) könnte den Bestand von Kundenartikeln mit Seriennummern ohne Seriennummer ändern | fehlende Regel ausserhalb der WMS-Entwürfe | Vorarbeit VW-5 (Kern 8.0, § 7.3), festgelegt in der Nachbesserung 08.12.2026: Regel `warehouse.inventory.wms_serial_item`, Schritt `BookInventoryWmsItemGuard` von WH, erwartetes Testergebnis in Kern 8.9; bis dahin gilt Kern WR-23 für die Inventur nicht (dort vermerkt); Kern A-WK-20 |
| Für die Handbuchung der Kundenartikel fehlte ein eigenes Recht | fehlendes Recht | Nachbesserung 08.12.2026: eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen», Präfix `warehouse.wms.deskbookings`, ohne Menüeintrag (Kern 4.9, WR-99, VW-6, A-WK-19; Masken 3.5, 8.6, 8.8, P-01, A-WM-19; § 7.5). Das zuerst vorgesehene Zusatzrecht `warehouse.stock.wmsbook` ist gestrichen: es folgte aus «Ändern» der Maske «Lager» und trennte nichts |
| Nachprüfung 08.12.2026: eine abgelehnte Handbuchung «aus Auftrag» hätte Sperre und Zustand 21 der Etappe gespeichert | Fehler im Entwurf | Kern 5 «Ablauf einer Handbuchung» Schritte 5a bis 5e, 6.6, 8.6, 8.9 (Pflichttests); Masken 5.8 E, P-21a |
| Nachprüfung 08.12.2026: `AlignSerialStock` sollte mit Herkunft 9 buchen, die der Buchungsweg von LB abweist; ohne Teilung in 200 Zeilen | Widerspruch zum gebauten LB | Kern WR-97, WR-98, 3.8, 8.3 (`WmsBookingKind.AlignStock = 9`), 8.5 (Pflichttests): Herkunft 1, zwei Durchgänge, Teile von 200 Zeilen. **Überholt 15.12.2026/17.12.2026 (C-097, A-148):** die Angleichung richtet die Seriennummern nach dem Bestand und bucht keinen Bestand mehr; Durchgänge und Teile entfallen (Kern Kopf «Nachführung 17.12.2026» (1), 3.8, 8.5) |
| Nachprüfung 08.12.2026: «Paletten (Seriennummern)» zählte Seriennummern ohne Fach als eine Palette je Kundenartikel; das Original zählt eine Gruppe mit leerem Fachbezug nicht als Palette, wohl aber in der Menge | Abweichung vom Original | Kern 2.9, WR-80, WR-83, 4.11, 7.3, 7.6, A-WK-06 e; Masken WR-M83 |
| Nachprüfung 08.12.2026: «Lagerkunde» stand im Entwurf über den Unterreitern; im Original steht «Mandant Filter» unter Unterreitern und Leiste. «Mietartikel Rücknahme» und «Menge (Rücknahme)» fehlten im Verzeichnis | «nichts wandert»; Verzeichnis | Masken 2.8, 2.12, 6.5, 8.6, 8.8 (Eigenschaft `filterRow` in `ItemStorageTab.tsx`, Koordinator), W-WM-13, A-WM-18 |
| Nachprüfung 08.12.2026: Abfragen von WH ohne Grenzen; Lagerkunden der Maske «Lager» nur mit dem Recht der Maske «Lagerkunde» lesbar | fehlende Grenzen | Kern 8.9: `WmsDeskLimits`, `ListWmsDeskClients`, zehn Routen; Kern A-WK-21; Masken 6.1, 8.6 |
| Übrige Antworten der Gruppe A (F-1 bis F-5, F-8, F-11, F-13, Q-WK-4) standen als Annahme | Stand | als entschieden vermerkt: Kern Kopf, WR-30, 7.3, W-WK-11, 10; Masken Kopf, 3.4, WR-M64, 10; Scanner Kopf; § 8. Portal- und Tracking-Entwurf unverändert (ihre Antworten sind wie die Annahme) |
| Lager-Welle W4 läuft ohne WMS-Pakete | Planung | WMS-Wellen W5 bis W7 (§ 7.6); neues Paket WH in W5, seine Oberfläche in OA (W6) |
| Stellen ausserhalb des Auftrags vom 08.12.2026, die noch den alten Stand nennen | offen, Koordinator | § 4.2 dieser Gliederung («Paletten» als belegte Fächer), § 4.1 und Kurzfassung (Wellen); `_auftrag-bau.md` («verzahnt ab W4», «36 Fragen», «Vor W4»); Portal- und Tracking-Entwurf (Wellen); `lager-entwurf.md` (Inventur, VW-5); Register (Zeilen aus Kern 9.2 und Masken 9.2) |
