# Entwurf WMS Teil 5 «Sendungsverfolgung und Box-Tracking» – Bauplan

Stand: 26.11.2026. Bauplan für Teil 5 der Gliederung `docs/geschaeft/wms-gliederung.md` (`GL` 4.6, Zeilen 484-498)
im Bereich `Wms` des Moduls `Helios.Modules.Warehouse` (`GP` 1.2, Zeilen 81-84). Nur gelesen: Datenbank- und
Masken-Exporte, dekompilierter Code, Analysen, Helios-Code und -Entwürfe; keine Datenbank, kein Netzwerk, keine
Netzlaufwerke. Gebaut wird in den Paketen TRK, TRE, TRA, TRO, TRU und TRB aus Abschnitt 8.

**Nachführung 08.12.2026 (Koordinator):** Die Lager-Welle W4 lief ohne WMS-Pakete (Rückfall nach `GL` 7.1 Begründung 7).
Die WMS-Wellen heissen deshalb W5, W6, W7 (`GL` 7.6): Wo dieser Entwurf «W4» für WMS-Pakete nennt, gilt W5; «W5» gilt
als W6, «W6» als W7. Regeln und Signaturen bleiben unverändert.

**Vorrang.** Der Gesamtplan Lager (`GP`) geht vor: ein Modul, ein Schema `warehouse`, ein `WarehouseDbContext`,
eine Speicherung je Befehl, zwischen den Bereichen keine Ports und kein `ISender`, modulinterne Verträge, die
verfolgte Entitäten ändern und nicht speichern (`GP` 1.1, 1.2, 3.3). Danach gilt die Gliederung (`GL`). Verbindlich
sind die Entscheide C-079 (das WMS wird vor der Einführung in Helios gebaut, XS:Lager läuft bis zum Stichtag
unverändert, keine Übergangsbrücke), C-080 (gescannt wird im WMS, die Scanner gehören zum WMS) und C-081
(Kundenlager ganz übernehmen) (`Reg.:231-233`). Ziel des Auftraggebers: alles in einem System; Helios ersetzt am
Stichtag XS:Dispo **und** XS:Lager, die Daten beider Datenbanken gehen in die eine PostgreSQL-Datenbank von Helios.

Festlegungen, die durchgehend gelten:

- Teil 5 baut im Bereich `Wms` nur den Unterordner **`Tracking`** in jeder Schicht (`GL:353-358`): Tracking-Journal,
  Stufenregeln, Erfassung (Server), Anzeige (Maske, Liste, Portal-Abfrage) und Übernahme. **Keine eigene App:** die
  Erfassung ist eine Seite der Scanner-App (Teil 3), die Portal-Anzeige läuft unter der Portal-Anmeldung (Teil 4),
  die Anzeige in den Masken über Einsatzstellen der WMS-Masken (Teil 2).
- **Nicht in Teil 5:** die Grundstufen 20 und 30 beim Ein- und Auslagern auf Auftrag schreibt der Buchungsdienst von
  Teil 1 (`GL:493-494`). Er ruft dafür den Vertrag `IWmsTrackingJournal` dieses Teils (6.3), in derselben Speicherung
  wie die Buchung. Tabelle und Vertrag gehören Teil 5.
- Rechte-Präfix `warehouse.wms.tracking` (`.view`, `.edit` = erfassen, `.delete` = zurücknehmen); Menüschlüssel der
  neuen Liste `WmsTracking`. Mengen `decimal(18,2)` wie im Original (`WSQL/tables/tblItemSerialTrackingJournal.sql:16`).
- Nummern dieses Teils: Regeln **WR-T51 ff.** (Abgleich 26.11.2026: vorher WR-51 ff., die mit WR-50 ff. von Teil 1 und 2
  zusammenfielen),
  vermutete Fehler **TF-xx**, Weglassungen **W-TR-xx**, Abweichungen **A-TR-xx**, neue Fragen **F-T1 ff.**; F-1 bis
  F-12 sind die Fragen der Gliederung.

**Abgleich mit Teil 1 bis 4 (26.11.2026, verbindlich).** Die Tabelle `wms_tracking_entries` legt TRK an; Teil 1
(`wms-kern-entwurf.md`, Kürzel `WK`) führt keinen Tracking-Stand an Seriennummer und Journal, schreibt die Grundstufen nur
über `IWmsTrackingJournal` und übernimmt das Journal nicht (`WK` 3.1, 3.6, 7.1). Die Verträge aus 6.2 gelten mit den Namen
von `WK` 6.6: `IWmsTaskDirectory` (Datensätze `WmsTaskView`, `WmsTaskLineView`), `IWmsScanLookup` statt
`IWmsSerialLookup` (mit `LastIssueTaskId`), `IWmsOrderLines`, `IWmsClientDirectory.GetVisibleClientIdsAsync` statt
`IWmsClientScope`. `ItemId` ist der Kundenartikel (`wms_items`, `WK` E-1). Portal: `GET /api/portal/v1/orders/{orderId}/tracking`
und `GET /api/portal/v1/tracking` mit der Funktion `orders.read` (Teil 4 B-11; keine eigene Funktion). Die Liste wird als
`.xlsx` über `ISpreadsheetWriter` von Teil 2 (OX) exportiert. Wellen nach `GL` 7: TRK in W4 mit Teil 1, TRE, TRA, TRO, TRU
in W6; die Tabelle kommt in die Migration `WarehouseWms` von Teil 1 (W4).

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `WSQL/`, `WRAW/` | `output/db/XS_WMS_DATA_Welti/sql/`, `output/db/XS_WMS_DATA_Welti/raw/` |
| `WCTX/`, `WCMD` | `output/sys/XS_WMS_SYS_Welti/contexts/<Maske>.resolved.xml`, `output/sys/XS_WMS_SYS_Welti/commands.json` |
| `INV`, `INVT`, `BINV` | `output/inventory/XS_WMS_DATA_Welti.json`, `…/XS_WMS_DATA_Welti_Test.json`, `…/XS_BOX_DATA.json` |
| `CMP`, `COV`, `XLS`, `TM` | `output/analysis/db_comparison.json`, `…/sp_coverage_XS_WMS_DATA_Welti.json`, `…/excel_connections.json`, `…/type_master.json` (Typen der ERP-Datenbank) |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `DX/` | `decompiled_x/` |
| `FAS` | `DX/wmsapi/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMSTrackingApi.cs` |
| `BOX/` | `DX/XSBoxTracking/` |
| `PDA/` | `DX/RelocationUtility/WeltiFurrerPDA/WeltiFurrerPDA/` (Projektdateien eine Ebene höher: `PDA/../`) |
| `H/` | `helios-erp-v2/` |
| `GL`, `GP`, `LE`, `KE`, `ME`, `MS`, `Reg.` | `H/docs/geschaeft/wms-gliederung.md`, `warehouse-gesamtplan.md`, `lager-entwurf.md`, `kundenlager-entwurf.md`, `mietkonto-entwurf.md`, `materialschein-entwurf.md`, `H/docs/abweichungen-vom-original.md` |
| `W/` | `H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.` – danach die Schicht |
| `SA/`, `O/` | `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.`, `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.` |
| `I/`, `WEB/`, `TW/`, `TI/`, `IMP/` | `H/src/Helios.Api/Integration/`, `H/web/src/features/`, `H/tests/Helios.Modules.Warehouse.Tests/`, `H/tests/Helios.Api.Tests/Integration/`, `H/tools/Helios.LegacyImport/` |

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen;
[Unbekannt] = aus dem Material nicht entscheidbar; «vermutet» = aus dem Code gelesen, nicht an Daten geprüft;
«nach A24 …» = aus der Analyse übernommen. **Zugangsdaten:** Von `BOX/XS/XS/Data/modGlobal.cs` (Eigenschaft
`ConnectString`) und `BOX/XSBoxTracking.DataAccess/XSBoxTracking/DataAccess/DataUtil.cs` (`GetConnectionString`) sind
nur die Namen gelesen; die Dienstadresse des PDA-Dienstes (`PDA/WeltifurrerWS/WeltiFurrerService.cs:17`) und der
Dienstschlüssel (`GetAuthenticationToken`, `:21`) werden nicht wiedergegeben (Zugangsdaten vorhanden);
`PDA/Classes/ConfigManager.cs`, die Client-Konfigurationen und `config/` wurden nicht geöffnet.

**Befundlage vorweg.**

| Nr. | Befund | Beleg | Art |
|---|---|---|---|
| 1 | Das Tracking-Journal hat **10'665 Zeilen** (1.20 MB). Tabelle und die sechs `usp_WEBAPI_TR_SD_*` entstanden in der Produktion am **16.11.2024**; die Test-Datenbank hat 6'287 Zeilen und neuere, nicht ausgerollte Fassungen zweier Prozeduren (14.01.2025). | `WSQL/tables/tblItemSerialTrackingJournal.sql:2`; `INV:8265-8271`, `:9922-9923`; `INVT:9852-9853`, `:6445` | [Beobachtet] |
| 2 | **Drei Schreiber:** die Erfassung `usp_WEBAPI_TR_SD_ORDE_SaveItemSerialTrackingJournal` und die beiden Auftragsabschlüsse des Scanners (Stufe 20 beim Einlagern, 30 beim Auslagern). Wie viele der 10'665 Zeilen Erfassungen und wie viele Grundstufen sind, zeigt erst der Bericht der Übernahme (7.5). | `WSQL/tables/tblItemSerialTrackingJournal.sql:5`; `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveInOrder.sql:408-426`; `…SaveMoveOutOrder.sql:273-291` | [Beobachtet]/[Unbekannt] |
| 3 | **Der Client fehlt.** Die Fassade `clsWMSTrackingApi` liegt in drei Kopien der BL-DLL (wmsapi und XSWMS gleich, TestClient nur im Dekompilat anders angeordnet), keine Klasse ruft sie, `wmsapi` hat keinen Controller dafür; sie ist für eine Web-Site gebaut (Logdatei unter `App_Data`). Der Host «WMSTracking» steht nur in der Client-Konfiguration. | `FAS:9`, `:13`; Suche nach `clsWMSTrackingApi` in `DX/`; nach A24 7 (`A24:197`, `:242`) | [Beobachtet]/[Abgeleitet] |
| 4 | **Keine Maske zeigt Tracking**, kein Maskenbefehl ruft eine Tracking-Prozedur; die Excel-Prozedur `Esp_EXCEL_Tracking` hat keine gefundene Mappe. | Suche nach «Tracking» in `WCTX/*.resolved.xml` und `WCMD`: keine Treffer; `COV:60`; `XLS:146-241` | [Beobachtet] |
| 5 | Die Stufentexte stehen in der **Typgruppe 1675 der WMS-Datenbank**; ihr Inhalt ist nicht exportiert. In der ERP-Datenbank ist 1675 ein Wert «JVA Pöschwies» des Typs 1047: die Kennung kollidiert. | `WSQL/procedures/usp_WEBAPI_TR_SD_ORDE_GetOrderDetailList.sql:130`, `:142`; `TM:1236-1242` | [Beobachtet]/[Unbekannt] |
| 6 | **Box-Tracking** besteht aus drei Teilen: dem Handgerät-Programm «Welti Furrer Relocation Utility» (2010, Windows CE, Psion; in der Gliederung noch nicht genannt), einem Webdienst (nicht im Material) und dem Desktop-Programm `XSBoxTracking` (2020, verschleiert) mit eigener Datenbank `XS_BOX_DATA` (11 Tabellen, 325'641 Zeilen). Verfolgt werden Umzugskisten je Auftrag und Etappe in vier Schritten (alter Standort, Aufladen, Abladen, neuer Standort) mit Unterschrift des Kunden. | `PDA/../Properties/AssemblyInfo.cs:9`, `:13`; `PDA/Classes/Transactions.cs:8-15`; `PDA/Forms/frmFinal.cs:123-124`; `BOX/XS/Properties/AssemblyInfo.cs:9`, `:18`; `BINV:511-566` | [Beobachtet]/[Abgeleitet] |
| 7 | In Helios gibt es für den Bereich `Wms` noch keinen Code. Die **Typen der Stammdaten** sind gebaut: fester Schlüssel = Kennung des Altsystems, weitere Schlüssel trägt das Modul ein, das sie braucht. | `W/Infrastructure/Persistence/WarehouseDbContext.cs`; `SA/Domain/Types/TypeGroup.cs:19-21`; `SA/Application/Types/TypePermissions.cs:12-17` | [Beobachtet] |

---

## 1. Zweck und Abgrenzung

### 1.1 Zweck

Die Sendungsverfolgung hält fest, wo die Stücke eines Lagerauftrags auf dem Weg zwischen Lagerkunde und Lager
stehen: je Seriennummer (bzw. je Kundenartikel mit Menge), Etappe und Stufe, mit Zeitpunkt und erfassender Person.
Die Stufen haben zwei Bereiche [Beobachtet] (`WSQL/procedures/usp_WEBAPI_TR_SD_ORDE_GetOrderDetailList.sql:28-31`,
`:101-111`):

- **Einlagerung** (Kunde → Lager, Positionen der Auftragsart «Einlagern»): Stufen von 29 abwärts; die letzte, 20
  «eingelagert auf Auftrag», setzt die Buchung im Lager.
- **Auslagerung** (Lager → Kunde, Auftragsart «Auslagern»): 30 «ausgelagert auf Auftrag» setzt die Buchung im Lager,
  danach folgen die Stufen 31 aufwärts bis 39.

Die Texte der Stufen (z. B. «verladen», «zugestellt») stehen in der Typgruppe 1675 und sind [Unbekannt]
(Befund 5). Am Gerät wählt die Person die nächste Stufe, scannt die Stücke, die diese Stufe erreicht haben, und
speichert; die Server-Regeln prüfen Lagerkunde, Auftrag, Reihenfolge und Doppel. Angezeigt wird der Stand in der
Maske «Auftrag» (WMS-Teil), bei der Seriennummer des Kundenartikels, in einer Liste «Tracking» (Ersatz der
Excel-Auswertung) und für den Lagerkunden im Portal. Das Journal wird übernommen.

Das **Box-Tracking** ist ein eigenständiger, älterer Bestand (Umzugskisten, eigene Datenbank). Teil 5 hält Bestand
und Zweck fest und baut je nach Frage F-7 einen Ersatz, ein Archiv oder nichts (2.9, 7.6, 8.7).

### 1.2 Abgrenzung

| Gegenstand | gehört | Was Teil 5 tut |
|---|---|---|
| Grundstufen 20/30 beim Ein-/Auslagern auf Auftrag | Teil 1 (Buchungsdienst) | besitzt Tabelle und Vertrag `IWmsTrackingJournal`; Teil 1 ruft ihn in seiner Speicherung (WR-T68) |
| Seriennummern mit Zustand, Kundenartikel, Lagerkunde, WMS-Teil des Auftrags, Kundenartikel-Positionen (`GL` E-2) | Teil 1 | liest über Verträge von Teil 1 (6.2); legt Fremdartikel-Positionen nur über Teil 1 an (WR-T63) |
| Handgerät: Anmeldung, App-Rahmen, Seiten «Hinzufügen» (neue Seriennummer) und «Lagerinformation» | Teil 3 | liefert die Seite «Tracking» und ihre Geräte-Endpunkte (6.6, 6.7) |
| Portal: Konten, Anmeldung, Methodenrechte | Teil 4 | liefert Abfrage und Endpunkt unter der Portal-Anmeldung (WR-T72) |
| Masken «Auftrag» (WMS-Teil) und «Kundenartikel» | Teil 2 | liefert zwei Bausteine für Einsatzstellen und die eigene Liste «Tracking» (6.7) |
| Lager, Kundenlager, Mietkonto | `LE`, `KE`, `ME` | keine gemeinsamen Daten; nur die modulweiten Ports `IWarehouseNames`, `IWarehouseItemCatalog` (`GP` 3.1) |
| Box-Tracking (`XS_BOX_DATA`) | Teil 5 | Bestandsaufnahme, Entscheid nach F-7, Archiv-Export (8.7) |

Nicht in Teil 5: Buchungen und Bestände, Anlage von Seriennummern, Etiketten und Druck (das Original druckt beim
Tracking nichts), die Portal-Oberfläche selbst (F-1), Geräteverwaltung und Verteilung der App (Teil 3).

---

## 2. Aufbau des Originals

### 2.1 Bestandteile

| Bestandteil | Befund | Beleg | Art |
|---|---|---|---|
| Tabelle | `tblItemSerialTrackingJournal`, 17 Spalten, nur Primärschlüssel, kein Fremdschlüssel | `WSQL/tables/tblItemSerialTrackingJournal.sql:6-24`; `WRAW/indexes.json`, `WRAW/foreign_keys.json` (kein Eintrag) | [Beobachtet] |
| Prozeduren | sechs `usp_WEBAPI_TR_SD_*`, nur in der WMS-Datenbank, alle von Michael Stöcklin, laut Kopf angelegt 27.09. bis 16.10.2024 | Kopfzeilen der sechs Dateien; nach A25 4.3 (`CMP:907-912`) | [Beobachtet] |
| mitbenutzt | `usp_WMS_SD_WARE_GetClientGroupItem`, `…GetItemID`, `…SaveItemSerialNumber` (auch Scanner-App) | `FAS:121`, `:220`, `:317` | [Beobachtet] |
| Fassade | `clsWMSTrackingApi` mit 13 Methoden (2.2), Fehler werden verschluckt | `FAS:15-332` | [Beobachtet] |
| Client | nicht im Material; Host «WMSTracking» | Befund 3 | [Unbekannt] |
| Typgruppe | 1675 (Name [Unbekannt]), Werte 20-39 | `…GetOrderDetailList.sql:130`, `:142`; `WSQL/procedures/Esp_EXCEL_Tracking.sql:30` | [Beobachtet]/[Abgeleitet] |
| Auswertung | `Esp_EXCEL_Tracking` (angelegt 05.11.2024), Mappe nicht gefunden | `INV:515`; `COV:60` | [Beobachtet] |
| Doppelte Ablage | aktueller Stand auch an der Seriennummer (`tblItemSerialNo.intStatusTracking`) und im Seriennummer-Journal | `WRAW/columns.json` (Tabelle `tblItemSerialNo`); `…SaveMoveInOrder.sql:373`, `:398`; `…SaveMoveOutOrder.sql:237`, `:262` | [Beobachtet] |

### 2.2 Fassade `clsWMSTrackingApi`

Alle Methoden erhalten zuerst den Namen der Verbindung (`sCnnKey`), fangen jede Ausnahme ab und liefern dann ein
leeres `DataSet` bzw. `false`/leeren Text (z. B. `FAS:34-36`, `:158-161`, `:304-307`) [Beobachtet]. Die Konstante für
ISO-Zeitstempel und der Pfad der Logdatei (`FAS:11`, `:13`) werden in der Klasse nicht benutzt [Beobachtet].

| Methode (Zeilen) | Parameter | Prozedur | Ergebnis | Zweck [Abgeleitet] |
|---|---|---|---|---|
| `GetRolePermission` (`:15-38`) | Rolle, Portal-Benutzer-Id, Methode | `usp_WEBAPI_COMM_GetRolePermission` | `true` bei `IsEnabled = 1` | Methodenrecht der Portal-Rolle |
| `GetRolePermissionList` (`:40-62`) | Rolle, Rollen-Id | `…GetRolePermissionList` | Tabelle `tblRole` | Rechte der Rolle laden |
| `GetUser` (`:64-87`) | Rolle, Portal-Benutzer-Id, Name | `usp_WEBAPI_USER_GetUser` | `tblUser` | Benutzer laden |
| `GetUserName` (`:89-111`) | Portal-Benutzer-Id | `usp_WEBAPI_TR_SD_USER_GetUserName` | Text | Name in der Kopfzeile |
| `GetClientGroupItem` (`:113-136`) | Element-Id, Art 0-3, Artikel-Nr. | `usp_WMS_SD_WARE_GetClientGroupItem` | `tblClientGroupItem` | Auswahl Lagerkunde → Gruppe → Artikel |
| `GetOrder` (`:138-162`) | Auftrags-Nr., Etappen-Nr. (Text), Personal-Nr., Auftragsart | `usp_WEBAPI_TR_SD_ORDE_GetOrder` | `tblOrder` | Etappe zum gescannten Auftrag |
| `GetOrderDetail` (`:164-186`) | Etappen-Id, Auftragsart | `…ORDE_GetOrderDetailList` | `tblOrderDetail` und Stufenliste | Positionen und wählbare Stufen |
| `CheckSerialNo` (`:188-210`) | Seriennummer, Etappen-Id | `…WARE_CheckSerialNoInfo` | `tblSerialCheck` (Text) | Prüfung je Scan |
| `GetItemID` (`:212-233`) | Seriennummer | `usp_WMS_SD_WARE_GetItemID` | `tblItemID` | Artikel zur Seriennummer |
| `GetOrderDetailItem` (`:235-256`) | Artikel-Id | `usp_WMS_SD_WARE_GetItemID` (`@intItemID`) | `tblItemID` | Artikel zur Position |
| `GetItemInfo` (`:258-280`) | Seriennummer oder Artikel-Nr., Modus | `…WARE_GetItemInfo` | `tblItemID` | Artikelinfo mit Bild |
| `SaveItemSerialTracking` (`:282-308`) | Personal-Nr., Etappen-Id, Stufe, Richtung, Mengenliste, Seriennummernliste | `…ORDE_SaveItemSerialTrackingJournal` | `tblSerialTracking` | Speichern |
| `SaveItemSerialNumber` (`:310-332`) | Personal-Nr., Artikel-Id, Seriennummern | `usp_WMS_SD_WARE_SaveItemSerialNumber` | `true`/`false` | neue Seriennummer erfassen |

### 2.3 Prozeduren

**`usp_WEBAPI_TR_SD_ORDE_GetOrder`** (`@strOrderNo`, `@strTaskNumber`, `@intAbacusID`, `@intOrderTyp`) [Beobachtet]:
- entfernt Nichtziffern aus Auftrags- und Etappen-Nr. (`:36-37`); sucht die erste Etappe mit beiden Nummern, nur
  «Etappe nicht gelöscht», `TOP 1` ohne Sortierung (`:39-44`);
- liefert Etappen-Id, Auftrags-Nr., die Lagerkunden-Id (Spalte heisst `strName`, `:70`), den höchsten Status der
  Positionen dieser Auftragsart (`:71`), das Etappendatum (`:73`), eine Bemerkung aus Auftragstitel, Etappentext,
  Volumen und Anweisungen (`:76-80`) und die Auftragsart (`:81`); die Personal-Nr. wird nicht benutzt (`:24`).
- Strichcode: eine auskommentierte Fassung baut «<Auftrag>-M<Etappe>» (`:54`); dieselbe Nummer druckt der
  Materialschein (`MS:279`, MS-07). [Abgeleitet] Gescannt wird diese Nummer vom Lieferschein.

**`usp_WEBAPI_TR_SD_ORDE_GetOrderDetailList`** (`@intOrderTaskID`, `@intOrderTyp`, Vorgabe 1) [Beobachtet]:
1. Positionen der Etappe mit der Auftragsart, je Artikel **und Status** summiert (`:63-83`).
2. Aktuelle Stufe: Auslagerung (Auftragsart 1) = höchste Stufe mit Richtung 2 im **ganzen Auftrag**, ohne Eintrag 30,
   nächste = +1 (`:101-105`); Einlagerung (Auftragsart 2) = tiefste Stufe mit Richtung 1, ohne Eintrag 29,
   nächste = −1 (`:107-111`).
3. Ergebnis 1: Positionen mit «Seriennummernpflicht» und «Anlage» (`:113-125`). Ergebnis 2: die wählbaren Stufen mit
   Text aus Typ 1675 (Sprache 2, Firma 1): Auslagerung «nächste» bis 39 aufsteigend (`:127-137`), Einlagerung 20 bis
   «nächste» absteigend (`:139-149`).

**`usp_WEBAPI_TR_SD_WARE_CheckSerialNoInfo`** (`@strSerialNo`, `@intOrderTaskID`): vergleicht den Lagerkunden des
Artikels der Seriennummer mit dem Lagerkunden des Auftrags der Etappe; Antworten `success`, «Serien-Nr von falschem
Kunden», «Serien-Nr falsch» (`:38-71`). Laut Beschreibung «check serial no on stock for current customer» (`:15`),
geprüft wird aber weder Bestand noch Zustand noch Auftrag [Beobachtet].

**`usp_WEBAPI_TR_SD_WARE_GetItemInfo`** (`@strSerialNo`, `@mode`): Modus 0 je Seriennummer: Bild (Base64),
Artikel-Nr., Name, Lagerkunde, Länge/Breite/Höhe, Farbe, Material, Lagerplatz der Seriennummer (`:27-53`); Modus 1 je
Artikel-Nr. ohne Lagerplatz und ohne Lagerkunden-Filter (`:54-70`) [Beobachtet].

**`usp_WEBAPI_TR_SD_USER_GetUserName`** (`@strUserId`): Vor- und Nachname zur Portal-Benutzer-Id
(`tblUser.strUserId`) (`:24-28`) [Beobachtet].

**`usp_WEBAPI_TR_SD_ORDE_SaveItemSerialTrackingJournal`** (`@intAbacusID`, `@intOrderTaskID`, `@intStatusTracking`,
`@intMoveType`, `@strItemQty`, `@strSerialNo`) [Beobachtet]:
1. Auftragsart aus der Richtung: Richtung 1 → Auftragsart 2 (Einlagern), sonst 1 (`:47`); Benutzer über die
   Personal-Nr., unbekannt 0 (`:49`).
2. Seriennummern als Liste «S1;S2;…»: je Nummer `TOP 1` Seriennummer-Id, Artikel, Platz (`:107-117`); unbekannte
   werden gestrichen (`:125`). Mengen als Liste «ArtikelId$Anzahl;…» (`:77-100`).
3. Auftrag und Kunde aus der Etappe (`:127-128`).
4. Je Seriennummer, falls (Etappe, Stufe, Artikel, Seriennummer) noch nicht im Journal ist (`:135`): Position der
   Etappe mit Auftragsart und Artikel suchen (`:137`); fehlt sie, eine neue Position mit Menge 0, geliefert 1,
   Status 25, Preis 0 anlegen (`:139-183`); Journalzeile mit Menge 1 und Firma 1 (`:185-205`); Stand an der
   Seriennummer = Stufe (`:207-210`).
5. Je Mengenartikel, falls (Etappe, Stufe, Artikel) noch nicht da ist (`:223`): dasselbe mit geliefert = Anzahl
   (`:225-290`).
6. Antwort immer `success` (`:298`); keine Transaktion (`:31-301`).

**Mitbenutzt (Teil 1/3):** `usp_WMS_SD_WARE_GetClientGroupItem` (Art 0 Lagerkunden mit Kürzel, 1 Gruppen, 2 Artikel
einer Gruppe, 3 Artikel nach Nummer; `WSQL/procedures/usp_WMS_SD_WARE_GetClientGroupItem.sql:28-65`),
`usp_WMS_SD_WARE_GetItemID` (`…GetItemID.sql:29-44`), `usp_WMS_SD_WARE_SaveItemSerialNumber` (legt Seriennummern an,
die unter den nicht gelöschten noch nicht vorkommen; `…SaveItemSerialNumber.sql:46-76`).

**`Esp_EXCEL_Tracking`** (ohne Parameter): alle Journalzeilen mit Journal-Nr., Auftrags-Nr., Seriennummer,
Artikel-Nr., Artikel, Menge, Stufe, Stufentext, Lagerkunden-Id, Benutzer (letzter Bearbeiter), sortiert nach Stufe und
Artikel (`WSQL/procedures/Esp_EXCEL_Tracking.sql:22-38`); ohne Datum und ohne Filter [Beobachtet].

### 2.4 Tabelle `tblItemSerialTrackingJournal`

| Spalte (`WSQL/tables/tblItemSerialTrackingJournal.sql:7-23`) | Inhalt [Beobachtet] | Helios (3.3) |
|---|---|---|
| `intItemSerialTrackingJournalID` | Schlüssel über `usp_SYST_GetNextID` | `LegacyId` |
| `intSerialID` | Seriennummer; bei Mengenartikeln siehe TF-04 | `SerialNumberId` |
| `intItemID` | Artikel | `ItemId` |
| `intOrderID`, `intOrderTaskID` | Auftrag, Etappe der WMS-Datenbank | `OrderId`, `TaskId` |
| `intOrderDID` | Position | `PositionId` |
| `intCustomerID` | Kunde des Auftrags (Erfassung, Einlagerung) bzw. 0 (Auslagerung) (`…SaveItemSerialTrackingJournal.sql:194`; `…SaveMoveInOrder.sql:417`; `…SaveMoveOutOrder.sql:282`) | entfällt (TF-14) |
| `intMoveType` | 1 Einlagerung, 2 Auslagerung | `Direction` |
| `intStatusTracking` | Stufe | `Stage` |
| `decQty` | 1 je Seriennummer, sonst Menge | `Quantity` |
| `strRemarks` | immer leer | entfällt |
| `intCompanyID`, `dbStatus` | 1 bzw. `I`; kein Löschweg | entfällt; `IsCancelled` |
| `intCreatedBy`, `dtmCreatedDate`, `intUpdatedBy`, `dtmUpdatedDate` | Erfasser und Zeit (beide Paare gleich) | `RecordedByUserId`, `RecordedByName`, `RecordedAt` |

Gelesen wird die Tabelle von `Esp_EXCEL_Tracking`, `…GetOrderDetailList`, `…SaveItemSerialTrackingJournal` und
`usp_WMS_SD_ORDE_GetOrderDetailListMoveIn` (`WSQL/tables/tblItemSerialTrackingJournal.sql:4`).

### 2.5 Stufenmodell

| Richtung | `intMoveType` | Auftragsart der Positionen | Grundstufe (Buchung) | Erfassung am Gerät | Reihenfolge | Beleg |
|---|---|---|---|---|---|---|
| Einlagerung | 1 | 2 «Einlagern» | 20 «eingelagert auf Auftrag», am **Ende** | Original 28 … 21 und 20 (29 nie, TF-02; 20 wählbar, TF-03) | absteigend | `…GetOrderDetailList.sql:107-111`, `:139-149`; `…SaveMoveInOrder.sql:419` |
| Auslagerung | 2 | 1 «Auslagern» | 30 «ausgelagert auf Auftrag», am **Anfang** | 31 … 39 | aufsteigend | `…GetOrderDetailList.sql:101-105`, `:127-137`; `…SaveMoveOutOrder.sql:283-284` |

```
Einlagerung (Kunde → Lager)                         Auslagerung (Lager → Kunde)
29 → 28 → … → 21  ──►  20 «eingelagert»             30 «ausgelagert»  ──►  31 → 32 → … → 39
   Gerät (Tracking)     Scanner-Buchung              Scanner-Buchung        Gerät (Tracking)
```

Auftragsart 1/2 = Auslagern/Einlagern und Richtung 1/2/3 = Ein-/Aus-/Umlagerung bestätigt die Analyse der App
(nach A27 3.3, `A27:129-132`).

### 2.6 Ablauf des fehlenden Clients (aus der Fassade rekonstruiert) [Abgeleitet]

1. Anmeldung mit einem Portal-Konto; je Funktion prüft der Client das Methodenrecht der Rolle (`GetRolePermission`),
   zeigt den Namen (`GetUserName`). Gespeichert wird aber mit der Personal-Nr. (`SaveItemSerialTracking`), also ist das
   Konto ein interner Benutzer mit Portal-Verweis (`tblUser.strUserId`, `GL:184`).
2. Auftrag wählen: Strichcode «<Auftrag>-M<Etappe>» scannen und Richtung wählen → `GetOrder`.
3. Positionen und wählbare Stufen laden → `GetOrderDetail`; Stufe wählen.
4. Seriennummern scannen → je Scan `CheckSerialNo`, `GetItemID`; Mengenartikel mit Anzahl erfassen
   (`GetOrderDetailItem`).
5. Bei Bedarf Artikelinfo mit Bild (`GetItemInfo`) oder eine neue Seriennummer anlegen (`GetClientGroupItem`,
   `SaveItemSerialNumber`).
6. Speichern → `SaveItemSerialTracking` mit allen Seriennummern und Mengen der Stufe.

Wer die Stufen erfasst (Fahrer, Monteure, Lager) und ob die Seite noch benutzt wird: [Unbekannt] (F-6).

### 2.7 Kopplung mit Scanner und Buchungen

- **Grundstufen:** Der Abschluss «Einlagern auf Auftrag» setzt Seriennummer, Seriennummer-Journal und Tracking-Journal
  auf 20 (`…SaveMoveInOrder.sql:373`, `:398`, `:408-426`), «Auslagern auf Auftrag» auf 30 (`…SaveMoveOutOrder.sql:237`,
  `:262`, `:273-291`); im Code mit «07.10.2024 ms new» vermerkt [Beobachtet]. Freie Buchungen setzen den Stand an der
  Seriennummer auf 0 (`WSQL/procedures/usp_WMS_SD_WARE_SaveMoveIn.sql:323`; `…SaveMoveOut.sql:150`) [Beobachtet].
- **Einlagerungsliste des Scanners:** Sie zeigt die Positionen der Etappe nur, wenn für die Etappe Tracking-Stufen
  20-29 vorliegen, sonst nur den eigenen Zwischenstand (`WSQL/procedures/usp_WMS_SD_ORDE_GetOrderDetailListMoveIn.sql:44-80`);
  die App ruft diese Prozedur (`DX/XSLagerApp/XSLagerApp/XSLagerApp/DataAccess/GetData.cs:364`) [Beobachtet].
  [Abgeleitet] Die Erfassung bei der Abholung liefert das Soll der Einlagerung; die Positionen, die sie für
  Fremdartikel anlegt, erscheinen dort.
- Die App ruft die Tracking-Prozeduren nicht; die Datenbank wurde nach dem App-Stand um das Tracking erweitert (nach
  A27, `A27:109`, `:204`).

### 2.8 Datenfluss

```
            Gerät «Tracking» (Client fehlt)                       Scanner-App XSLagerApp
                 │ GetOrder / GetOrderDetail / CheckSerialNo          │ SaveMoveInOrder (20) / SaveMoveOutOrder (30)
                 │ SaveItemSerialTracking                             │
                 ▼                                                    ▼
  clsWMSTrackingApi (BL-DLL) ──► usp_WEBAPI_TR_SD_* ──►  tblItemSerialTrackingJournal  ◄── usp_WMS_SD_WARE_*
                                        │  legt Fremdartikel-Positionen an                 │
                                        ▼                                                   ▼
                                 tblOrderDetail (Kundenartikel, nicht ins ERP)     tblItemSerialNo.intStatusTracking
                                        │
                                        └──► usp_WMS_SD_ORDE_GetOrderDetailListMoveIn (Soll der Einlagerung am Scanner)
  Esp_EXCEL_Tracking ──► Excel «Tracking» (Mappe nicht gefunden)
```

### 2.9 Box-Tracking

**Datenbank `XS_BOX_DATA`** (nur Inventar; kein SQL-Export, keine Spalten) [Beobachtet] (`BINV:3-8`, `:9-509`,
`:511-566`):

| Tabelle | Zeilen | angelegt |
|---|---|---|
| `tblOrderBoxTrace` | 318'904 | 13.03.2010 |
| `tblOrderBalance` | 3'476 | 06.03.2010 |
| `tblOrder` | 2'321 | 01.09.2011 |
| `tblBuilding` | 503 | 06.03.2010 |
| `tblEmployee` | 369 | 17.11.2010 |
| `tblTypeMasterText`, `tblTypeMaster` | 40, 19 | 06.03.2010 |
| `tblSerialNumberAllowed`, `xst_Language` | 5, 4 | 2010 |
| `tblOrderErrorLog`, `xst_TransactionLog` | 0, 0 | 2010 |

33 Prozeduren (angelegt 2010-2014; zehn zuletzt am 05.02.2020 geändert, darunter `SDsp_ORDE_GetOrder`,
`usp_BUIL_ImportVehicleToBuilding`, `usp_EMPL_ImportEployee`, `usp_ORDE_LL_GetOrder`, `usp_ORDE_LL_GetOrderSummery`) und
6 Funktionen (alle am 30.06.2026 09:47:37 geändert; [Abgeleitet] eine technische Neuanlage, kein Hinweis auf Nutzung).
Präfix `SDsp_` = Prozeduren für Handgeräte (`SDsp_BUIL_GetBuilding`, `…GetSerialNumberAllowed`, `SDsp_EMPL_GetEmployee`,
`SDsp_ORDE_GetOrder`, `…SetOrder`, `…SetOrderBoxTrace`, `…GetOrderBoxTraceSummery(Detail)`). In WMS- und
ERP-Prozeduren wird die Datenbank nicht genannt (`GL:106`).

**Handgerät «Welti Furrer Relocation Utility»** (`DX/RelocationUtility/`, neu gefunden) [Beobachtet]:
- `WeltiFurrerPDA` 1.4 (© Mobit & PR Group 2010), .NET Compact Framework 3.5 für Windows CE mit Psion-Scanner
  (`PDA/../Properties/AssemblyInfo.cs:9`, `:13-14`; `PDA/../WeltiFurrerPDA.csproj:7`, `:26-28`); Starter mit
  Selbst-Aktualisierung `WFLauncher` (`DX/RelocationUtility/WFLauncher/Properties/AssemblyInfo.cs:8`, `:11`), Unterschrift
  `SDControls` (`DX/RelocationUtility/SDControls/WeltiFurrerPDA/SDControls/SignatureControl.cs`).
- Hauptmenü: Abmelden, Daten senden, Gebäude empfangen, Daten erfassen (`PDA/Forms/frmMainMenu.cs:65-83`).
- Schritte (`PDA/Classes/Transactions.cs:8-15`, `:44-50`): **10 alter Standort, 20 Aufladen, 30 Abladen, 40 neuer
  Standort**; je Schritt Auftrags- und Etappen-Nr. (`PDA/Forms/frmOrderNumber.cs`), Gebäude mit Stockwerk bzw. Fahrzeug
  («fremder LKW», `PDA/Forms/frmBuildingID.cs:182`, `:202`), dann Kisten-Etiketten scannen; nur Etikettennummern aus
  erlaubten Gruppen (`PDA/Forms/frmCollectData.cs:138`); erfasst/gelöscht (`PDA/Classes/EntryTypes.cs:3-7`).
- Abschluss mit Unterschrift und Name des Kunden (`PDA/Forms/frmFinal.cs:68-70`, `:123-124`); Übersicht je Kiste,
  welche Schritte erfolgt sind (`PDA/WeltifurrerWS/SummaryDetails.cs:22-70`).
- Lokale Datenbank auf dem Gerät, Abgleich über den Webdienst `WeltiFurrerService` (SOAP): Gebäude, Mitarbeiter,
  erlaubte Etikettengruppen, Auftragsstatus, Kistenbewegungen senden, Auftrag mit Unterschrift senden, Übersicht,
  Programm-Aktualisierung (`PDA/WeltifurrerWS/WeltiFurrerService.cs:21-248`; `PDA/Classes/DataFunctions.cs:559`;
  `PDA/Forms/frmSync.cs:233`, `:320`, `:411`, `:585`, `:610`).
- Datensätze des Dienstes: Kiste (Gerät, Mitarbeiter-Nr., Zeit, Auftrags-Nr., Etappe, Etikett, Schritt, Gebäude,
  Fahrzeug, Stockwerk, Art), Auftrag (Mitarbeiter-Nr., Auftrags-Nr., Etappe, Status, Unterschrift, Name), Gebäude
  (Nr., Adresse, PLZ, Ort, Art), Mitarbeiter (Nr., Name, Vorname) (`PDA/WeltifurrerWS/Box.cs:37-178`, `Order.cs:24-85`,
  `Building.cs:24-84`, `Employee.cs:18-42`).

**Desktop-Programm `XSBoxTracking`** (© 2020, .NET 4.8, ConfuserEx; nur Methodennamen lesbar)
(`BOX/XS/Properties/AssemblyInfo.cs:9`, `:18`; `BOX/XS/XS.csproj:5`): Typen pflegen, Gebäude, Mitarbeiter, Aufträge
mit Kistenverfolgung, erlaubte Etikettengruppen, offene Aufträge; Import von Gebäuden, Fahrzeugen und Mitarbeitern
(`BOX/XSBoxTracking.BusinessLogic/XSBoxTracking/BusinessLogic/clsMasters.cs:18-147`); Druck von Auftrags-Details,
Kistenverfolgung, Auftragsbericht und Zusammenfassung mit List & Label 18
(`…/clsPrint.cs:24-62`; `BOX/XS2.App.Reporting/XS2.App.Reporting.csproj:18`) [Beobachtet].

**Zweck** [Abgeleitet]: Verfolgung von Umzugskisten bei Gebäudeumzügen: je Auftrag und Etappe wird jede Kiste am
alten Standort, beim Aufladen, beim Abladen und am neuen Standort gescannt; der Kunde unterschreibt am Gerät. Die
Auftrags- und Etappen-Nummern sind vermutlich die von XS:Dispo; ob die Mitarbeiter Welti-Furrer-Personal oder
Mitarbeitende des Kunden sind und wann zuletzt erfasst wurde: [Unbekannt] (keine Zeilendaten im Material).

### 2.10 Kern, Zusatz, tot

| Einordnung | Gegenstand |
|---|---|
| Kern | Journal je Stück, Etappe und Stufe; Stufenbereiche und Reihenfolge; Erfassung mit Prüfung gegen Lagerkunde; Grundstufen durch die Buchung; Fremdartikel-Positionen als Soll der Einlagerung; Auswertung |
| Zusatz (aus Teil 3 wiederverwendet) | Artikelinfo mit Bild und Lagerplatz; neue Seriennummer erfassen |
| entfällt | Methodenrechte über Portal-Rollen, `GetUser`, `GetUserName`, Personal-Nr. als Parameter, Logdatei, Platzhalterbild, `strRemarks`, `intCompanyID`, Kunde im Journal, Stand an der Seriennummer |
| eigenständig, nach F-7 | Box-Tracking (Handgerät, Webdienst, Desktop, `XS_BOX_DATA`) |

---

## 3. Datenmodell für Helios

### 3.1 Zielmodul, Bereich, Ordner

Modul `Helios.Modules.Warehouse`, Schema `warehouse`, Kontext `WarehouseDbContext` (findet die Konfigurationen in seiner
Assembly, `GP:50-51`). Namensraum = Ordner (`GP` 1.2): `Helios.Modules.Warehouse.<Schicht>.Wms.Tracking(.<Teil>)`.

| Schicht | Ordner von Teil 5 |
|---|---|
| `W/Domain/` | `Wms/Tracking/` (mit `Rules/`) |
| `W/Application/` | `Wms/Tracking/Common/` (mit `Ports/`), `Wms/Tracking/Capture/`, `Wms/Tracking/Views/` |
| `W/Infrastructure/` | `Persistence/Wms/Tracking/`; `Wms/Tracking/Capture/`, `Wms/Tracking/Views/` (Lesespeicher) |
| `W/Api/` | `Wms/Tracking/Device/`, `Wms/Tracking/Views/` |
| `I/Warehouse/` | `Wms/Tracking/` |
| `WEB/warehouse/` | `wms/tracking/` (mit `device/`, `panel/`, `list/`, `portal/`) |
| `TW/`, `TI/` | `Wms/Tracking/<Teil>/`, `Warehouse/Wms/Tracking/` |
| `IMP/` | `WmsTracking*.cs`, `exports/wms-tracking.*.sql` (und `exports/box-archive.*.sql`, 8.7) |
| Tabelle | `warehouse.wms_tracking_entries` |
| Rechte, Route | `warehouse.wms.tracking.*`; `api/v1/warehouse/wms/tracking/…` |

### 3.2 Eigentum

| Gegenstand | Entität | legt an | schreibt | liest |
|---|---|---|---|---|
| `warehouse.wms_tracking_entries` | `WmsTrackingEntry` (nur anhängen, zurücknehmen) | TRK | Vertrag `IWmsTrackingJournal` (Umsetzung TRK; aufgerufen vom Buchungsdienst von Teil 1 für 20/30), TRE (Erfassung, Zurücknehmen), TRU (Übernahme) | TRE, TRA; Teil 1, 2, 3 über `IWmsTrackingReader` |
| Typ 1675 «Tracking-Stufe» | `TypeGroup`, `TypeValue` des Moduls Stammdaten (gebaut) | Stammdaten | TRU (Übernahme der Texte); danach die Maske «Typen» | TRK über den Port `IWmsTrackingStageTexts` |
| Kundenartikel-Positionen | Teil 1 (`GL` E-2) | Teil 1 | Teil 1 über `IWmsOrderLines` (auf Wunsch von TRE, WR-T63) | TRE (Soll der Etappe) |
| Seriennummern mit Zustand, Lagerkunden, WMS-Teil des Auftrags | Teil 1 | Teil 1 | Teil 1 | TRE (Prüfung), TRA (Anzeige) |

### 3.3 `WmsTrackingEntry`

Muster: Bewegung des Lagers (`LE` 3.3, nur anhängen) und Güterjournal (`KE` 3.6); Zeitstempel als `DateTimeOffset`
wie in den gebauten Modulen.

| Feld | Typ | Herkunft im Original | Regel |
|---|---|---|---|
| `Id` | `WmsTrackingEntryId` (UUID v7) | – | – |
| `TenantId` | `Guid` | `intCompanyID` (immer 1) | Mandant |
| `OrderId`, `TaskId` | `Guid` (Modul Auftrag) | `intOrderID`, `intOrderTaskID` (über Teil 1 bzw. ERP-Verweis, 7.3) | Pflicht |
| `PositionId` | `Guid?` | `intOrderDID` | Position bzw. Kundenartikel-Position nach E-2; leer, wenn nicht zuzuordnen |
| `ClientId` | `Guid` (Lagerkunde, Teil 1) | `tblOrder.intCompDepID` des Auftrags | beim Erfassen festgehalten (Portal, Liste) |
| `ItemId` | `Guid` (Kundenartikel `wms_items` von Teil 1, `WK` E-1) | `intItemID` | Pflicht; nie «0» (TF-04) |
| `SerialNumberId` | `Guid?` (Teil 1) | `intSerialID` | leer bei Mengenartikeln |
| `Direction` | `TrackingDirection` (1 Einlagerung, 2 Auslagerung) | `intMoveType` | WR-T53 |
| `Stage` | `int` 20..39 | `intStatusTracking` | WR-T51 |
| `Quantity` | `decimal(18,2)` > 0 | `decQty` | WR-T64 |
| `Source` | `TrackingSource` (1 Buchung, 2 Gerät, 3 Übernahme) | – (neu) | Grundstufen = Buchung |
| `OperationId` | `Guid?` | – (neu) | Vorgangsschlüssel der Erfassung (WR-T67) |
| `RecordedAt` | `DateTimeOffset` | `dtmCreatedDate` (Ortszeit Zürich) | Serverzeit |
| `RecordedByUserId`, `RecordedByName` | `Guid?`, `string` (200) | `intCreatedBy` mit Name | angemeldeter Benutzer (WR-T65) |
| `IsCancelled`, `CancelledAt`, `CancelledByUserId` | `bool`, `DateTimeOffset?`, `Guid?` | – (neu) | WR-T69 |
| `LegacyId` | `int?` | `intItemSerialTrackingJournalID` | je Mandant eindeutig |

### 3.4 Stufentexte: Typ 1675 der Stammdaten

- Die Texte bleiben Stammdaten: Typ mit festem Schlüssel **1675** (Konstante `WmsTrackingKeys.StageTypeKey`), Werte mit
  Nummer = Stufe, Übersetzungen, gelöschte Werte bleiben für alte Einträge lesbar (`SA/Domain/Types/TypeValue.cs:12-20`;
  `SA/Application/Types/TypeQueries.cs:96-105`). Gepflegt wird in der gebauten Maske «Typen».
- Der Schlüssel 1675 ist unter den Typen der ERP-Übernahme frei: Typen sind nur Zeilen mit `intParentID = -1`
  (`IMP/TypeMasterImport.cs:100`), und 1675 ist in der ERP-Datenbank ein Wert des Typs 1047 (`TM:1236-1242`)
  [Abgeleitet]. Der Schlüssel ist je Firma eindeutig (`SA/Infrastructure/Persistence/Types/TypeConfigurations.cs:44`);
  TRU prüft das vor dem Anlegen.
- `LegacyId` bleibt leer (Typ und Werte): die Altschlüssel der Typen sind die der ERP-Datenbank und je Firma eindeutig
  (`…TypeConfigurations.cs:52-54`); eine WMS-Kennung dort einzutragen, vermischte zwei Zahlenräume (`GL` E-4).
- Nur Nummern 20..39 sind Stufen; andere Werte des Typs übergehen die Regeln (WR-T57).

### 3.5 Indizes und Eindeutigkeit

| Index | Zweck |
|---|---|
| eindeutig `(tenant_id, legacy_id)` gefiltert `legacy_id IS NOT NULL` | wiederholbare Übernahme |
| eindeutig `(tenant_id, task_id, stage, item_id, serial_number_id)` gefiltert `serial_number_id IS NOT NULL AND NOT is_cancelled` | WR-T62 Seriennummern |
| eindeutig `(tenant_id, task_id, stage, item_id)` gefiltert `serial_number_id IS NULL AND NOT is_cancelled` | WR-T62 Mengenartikel |
| `(tenant_id, task_id, direction, stage)` | aktuelle Stufe, Blatt der Etappe |
| `(tenant_id, serial_number_id, recorded_at)` | Verlauf und letzte Stufe einer Seriennummer |
| `(tenant_id, client_id, recorded_at)` | Liste und Portal |
| `(tenant_id, order_id)` | Anzeige in der Maske «Auftrag» |
| `(tenant_id, operation_id)` gefiltert `operation_id IS NOT NULL` | Wiederholung erkennen (WR-T67) |

Fremdschlüssel innerhalb des Moduls auf die Seriennummern und Lagerkunden von Teil 1 (Löschen eingeschränkt), sonst
nur Ids (Vertrag Abschnitt 1). Die Migration legt der Koordinator nach W4 an, als Teil der Migration `WarehouseWms` von Teil 1 (8.8; `GL` 7.3).

### 3.6 Was nicht gespeichert wird

- `intCustomerID` (Kunde folgt aus dem Auftrag), `intCompanyID` (Mandant), `strRemarks` (immer leer), `dbStatus`
  (ersetzt durch `IsCancelled`), `intUpdatedBy` (Einträge sind unveränderlich).
- **Stand an der Seriennummer** (`tblItemSerialNo.intStatusTracking`, `tblItemSerialNoJournal.intStatusTracking`): in
  Helios abgeleitet aus dem jüngsten Eintrag (WR-T74). Hinweis an Teil 1: keine solche Spalte in `serial_numbers` und im
  Seriennummer-Journal (8.0).

### 3.7 Was wiederverwendet wird

| Quelle | Was | Beleg |
|---|---|---|
| Stammdaten (gebaut) | Typ 1675 mit Texten, Übersetzungen, gelöschten Werten; Abfrage `ListTypeValues(GroupKey, Language, Order, IncludeDeleted)` | `SA/Application/Types/TypeQueries.cs:101-105`, `:73-80`; `SA/Application/Types/TypeDtos.cs:37` |
| Lagerkern LK (`GP` 3.1) | `IWarehouseNames.GetUsersAsync` (Namen der Erfasser), `IWarehouseItemCatalog.GetManyAsync` (Artikel-Nr. und Name) | `GP:199-239` |
| Lager `LE` | nichts darüber hinaus: kein Bestand, keine Bewegung, kein Lagerort (den Platz zeigt die Seite «Lagerinformation» von Teil 3) | – |
| Kundenlager `KE` | nichts; das Güterjournal ist ein anderer Stamm (Kundengüter nur im ERP, `KE` 3.2 Punkt 4); das Box-Tracking ist ebenfalls getrennt | `GL:401-402` |
| Mietkonto `ME` | nichts; `IRentSerialNumbers` bedient Teil 1 | `GP:259` |
| Muster | Vertrag ohne eigenes Speichern wie `IRentLedger`; Port, Ersatz und Adapter nach `_auftrag-bau.md` | `GP:279-295`; `H/docs/geschaeft/_auftrag-bau.md:284-307` |
| Teil 1 | Lagerkunde und Sichtbereich, Seriennummer mit Zustand, WMS-Teil des Auftrags mit Etappe, Kundenartikel-Positionen | 6.2 |
| Teil 3 | App-Rahmen, Geräte-Anmeldung, Seiten «Hinzufügen» (ersetzt `SaveItemSerialNumber`, `GetClientGroupItem`) und «Lagerinformation» (ersetzt `GetItemInfo`, `GetItemID`) | `GL:435-457` |
| Teil 4 | Portal-Anmeldung, Bindung Konto → Lagerkunde | `GL:458-482` |
| Auftrag (gebaut) | Auftrags- und Etappen-Nr. (`OrderEntry.Number`, `OrderTask.Number`), Muster der Suche nach Nummern (`FindTabletTask`) | `O/Domain/Orders/OrderEntry.cs:56`; `O/Domain/Orders/OrderTask.cs:57`, `:108`; `O/Application/Integration/Tablet/TabletTaskQueries.cs:226` |

### 3.8 Verweise über Modulgrenzen

Nur Ids: `OrderId`, `TaskId`, `PositionId` (Auftrag bzw. Teil 1), `ItemId` (Artikel), `RecordedByUserId`,
`CancelledByUserId` (Stammdaten). Lesen über Teil 1 (das die Ports zum Auftrag besitzt, `GL` 4.2), die modulweiten
Ports und den eigenen Port zu den Typen.

---

## 4. Regeln

### 4.1 Stufen

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T51 | **Bereiche:** Einlagerung 20..29, Auslagerung 30..39; andere Stufen werden abgelehnt (Original speichert jede Zahl, TF-07). | `…GetOrderDetailList.sql:28-31`, `:130`, `:142` |
| WR-T52 | **Grundstufen** 20 (Einlagerung) und 30 (Auslagerung) schreibt nur die Buchung auf Auftrag (Teil 1, WR-T68); am Gerät nicht wählbar (Berichtigung TF-03). | `…SaveMoveInOrder.sql:419`; `…SaveMoveOutOrder.sql:284`; `…GetOrderDetailList.sql:142` |
| WR-T53 | **Richtung:** Einlagerung = Richtung 1 = Positionen der Auftragsart «Einlagern» (2); Auslagerung = Richtung 2 = Auftragsart «Auslagern» (1). Die Etappe bietet die Richtungen an, für die sie Positionen hat; ohne Positionen beide. | `…SaveItemSerialTrackingJournal.sql:47`; nach A27 3.3 |
| WR-T54 | **Aktuelle Stufe je Etappe und Richtung:** Auslagerung die höchste, Einlagerung die tiefste nicht zurückgenommene Stufe (Original je Auftrag, TF-01). | `…GetOrderDetailList.sql:103`, `:109` |
| WR-T55 | **Wählbar Auslagerung:** die aktuelle Stufe (Nachtrag vergessener Stücke, A-TR-05) und alle höheren bis 39, ohne 30; ohne Eintrag ab 31; Vorgabe = nächste über der aktuellen; aufsteigend angezeigt. | `…GetOrderDetailList.sql:101-105`, `:127-137` |
| WR-T56 | **Wählbar Einlagerung:** die aktuelle Stufe (Nachtrag) und alle tieferen bis 21; ohne Eintrag ab 29 (Berichtigung TF-02); liegt 20 vor, keine; Vorgabe = nächste unter der aktuellen; absteigend angezeigt. | `…GetOrderDetailList.sql:107-111`, `:139-149` |
| WR-T57 | Wählbar sind nur Stufen mit nicht gelöschtem Wert im Typ 1675; ohne Anbieter des Ports alle Nummern als «Stufe n». | `…GetOrderDetailList.sql:130`, `:142` |

### 4.2 Erfassung und Prüfung

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T58 | **Etappe finden:** Strichcode «<Auftrag>-M<Etappe>» oder beide Nummern; die Etappe ist nicht gelöscht, der Auftrag ist ein Lagerauftrag (Lagerkunde gesetzt, Teil 1), das Ergebnis eindeutig (Original `TOP 1` ohne Prüfung, TF-06). | `…GetOrder.sql:36-44`, `:54`; `MS:279` |
| WR-T59 | **Lagerkunde:** Der Artikel der Seriennummer (bzw. der Mengenartikel) gehört dem Lagerkunden des Auftrags; sonst «Seriennummer gehört einem anderen Lagerkunden». Unbekannte oder gelöschte Seriennummer: «Seriennummer unbekannt – über ‹Hinzufügen› erfassen»; Artikel ohne Lagerkunde: eigene Meldung (Berichtigung TF-05). | `…CheckSerialNoInfo.sql:38-71` |
| WR-T60 | **Auftrag** (neu, Prüfung «gegen Auftrag»): Auslagerung – die Seriennummer ist auf dieser Etappe ausgelagert (Grundstufe 30 vorhanden), sonst Rückfrage «nicht auf diesem Auftrag ausgelagert – trotzdem erfassen?» (F-T3); Einlagerung – die Seriennummer ist nicht an Lager (Zustand aus Teil 1), sonst Ablehnung «bereits an Lager»; Mengenartikel – ohne Position der Richtung Rückfrage «Fremdartikel». | `…CheckSerialNoInfo.sql:15` (Absicht «on stock»); `GL:442` (Rückfrage wie beim Scanner) |
| WR-T61 | Die Prüfungen WR-T58 bis WR-T60 laufen **beim Speichern im Server**; die Prüfung je Scan ist zusätzlich eine Abfrage (Original prüft nur getrennt, Speichern prüft nichts, TF-07). | `FAS:188-210`, `:282-308` |
| WR-T62 | **Einmal je Stufe:** je (Etappe, Stufe, Artikel, Seriennummer) bzw. (Etappe, Stufe, Artikel) ein Eintrag; Wiederholung = «schon erfasst», kein Fehler. | `…SaveItemSerialTrackingJournal.sql:135`, `:223` |
| WR-T63 | **Fremdartikel:** Für bestätigte Stücke ohne Position der Richtung legt Teil 1 eine Kundenartikel-Position an (bestellt 0); «geliefert» = Anzahl verschiedener erfasster Seriennummern bzw. höchste erfasste Menge dieses Artikels auf der Etappe und Richtung (Berichtigung TF-08). Diese Positionen sind das Soll der Einlagerung am Scanner (2.7). | `…SaveItemSerialTrackingJournal.sql:137-183`, `:225-269`; `…GetOrderDetailListMoveIn.sql:60-80` |
| WR-T64 | **Menge:** Seriennummer = 1; Mengenartikel > 0 mit höchstens zwei Stellen; ein Artikel mit Seriennummernpflicht nur über Seriennummern, einer ohne nur über Menge (Original ohne Prüfung, TF-04). | `…GetOrderDetailList.sql:122` |
| WR-T65 | **Benutzer und Zeit:** angemeldeter Benutzer der Gerätesitzung (Teil 3), Serverzeit; ohne Anmeldung keine Erfassung (Original Personal-Nr. als Parameter, unbekannt = 0). | `…SaveItemSerialTrackingJournal.sql:49` |
| WR-T66 | **Ergebnis je Zeile:** gespeichert, schon erfasst, Rückfrage oder abgelehnt mit Grund; nichts wird still verworfen (TF-09). | `…SaveItemSerialTrackingJournal.sql:125`, `:298` |
| WR-T67 | **Eine Speicherung je Erfassung** (Einträge und Positionen von Teil 1); wiederholbar mit Vorgangsschlüssel: ein zweiter Aufruf mit demselben `OperationId` liefert das erste Ergebnis und schreibt nichts (Original ohne Transaktion). | `…SaveItemSerialTrackingJournal.sql:31-301` |

### 4.3 Grundstufen durch die Buchung

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T68 | Teil 1 ruft `IWmsTrackingJournal.RecordBaseStagesAsync` je gebuchtem Stück beim **Einlagern auf Auftrag** (20, Richtung 1) und **Auslagern auf Auftrag** (30, Richtung 2), auch für Mengenartikel mit der gebuchten Menge, in derselben Speicherung wie die Buchung; eine schon vorhandene Grundstufe desselben Stücks wird übergangen (WR-T62). Freie Buchungen, Umlagern und Entsorgen schreiben keine Stufe; der Stand an der Seriennummer entfällt (3.6). | `…SaveMoveInOrder.sql:408-426`; `…SaveMoveOutOrder.sql:273-291`; `…SaveMoveIn.sql:323`; `…SaveMoveOut.sql:150` |

### 4.4 Zurücknehmen (neu)

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T69 | Mit dem Recht `.delete` kann ein Eintrag der **aktuellen** Stufe einer Etappe und Richtung zurückgenommen werden (Quelle Gerät oder Übernahme); Grundstufen nicht (sie folgen der Buchung). Sind alle Einträge der aktuellen Stufe zurückgenommen, gilt die vorherige wieder (WR-T54). Zurückgenommene Einträge bleiben sichtbar, zählen nicht; Fremdartikel-Positionen bleiben (Hinweis in der Meldung). Original: kein Weg (TF-10; F-T2). | kein Schreiber mit `dbStatus = 'D'` (`WSQL/tables/tblItemSerialTrackingJournal.sql:5`) |

### 4.5 Anzeige, Sichtbereich, Rechte

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T70 | **Rechte** (Server prüft, `_auftrag-bau.md` Regel 7): `warehouse.wms.tracking.view` Anzeige, Liste, Export; `.edit` Erfassung am Gerät; `.delete` Zurücknehmen. | `H/docs/geschaeft/_auftrag-bau.md:340-341` |
| WR-T71 | **Sichtbereich intern:** Lagerkunden nach dem Sichtbereich von Teil 1 (betreuender Bereich); ohne bekannten Bereich entscheidet das Recht allein (`LE` R-L05 sinngemäss, `GP` G-W09). | `GP:170` |
| WR-T72 | **Portal:** nur Einträge des Lagerkunden des Portalkontos (aus der Anmeldung, nie aus der Anfrage), ohne zurückgenommene, ohne Namen der Mitarbeitenden (F-T1); Recht im Portal: Funktion `orders.read` (Abgleich 26.11.2026 mit Teil 4 B-11; eine eigene Funktion `tracking.read` nur nach F-T1). | `FAS:15-38` (Methodenrechte im Original) |
| WR-T73 | **Beschriftung:** «Nummer Text» in der Sprache der Anzeige; gelöschte Werte beschriften alte Einträge; ohne Text «Stufe n». | `SA/Application/Types/TypeQueries.cs:96-100` |
| WR-T74 | **Letzte Stufe eines Stücks** = jüngster nicht zurückgenommener Eintrag, angezeigt mit Auftrag, Etappe und Zeitpunkt (statt des Stands an der Seriennummer, der bei freien Buchungen auf 0 fällt). | `…SaveMoveIn.sql:323` |

### 4.6 Liste «Tracking»

| Nr. | Regel | Beleg |
|---|---|---|
| WR-T75 | Spalten in der Reihenfolge des Excel – Journal-Nr. (Altschlüssel), Auftrag, Seriennummer, Artikel-Nr., Artikel, Menge, Stufe, Stufentext, Lagerkunde (Name statt Id), Benutzer (Erfasser statt letztem Bearbeiter) – ergänzt um Etappe, Richtung, Zeitpunkt, «zurückgenommen» (TF-13); Filter Lagerkunde, Auftrag, Seriennummer, Artikel-Nr., Stufe von/bis, Zeitraum, mit/ohne zurückgenommene; Vorgabesortierung Stufe, Artikel; geblättert. | `WSQL/procedures/Esp_EXCEL_Tracking.sql:22-38` |
| WR-T76 | **Export** der gefilterten Liste als `.xlsx` über `ISpreadsheetWriter` (Teil 2, Paket OX in W4; dasselbe Format wie die 16 Listen, Abgleich 26.11.2026), höchstens 50'000 Zeilen, sonst «Filter eingrenzen». | `GL:530` (F-12) |

### 4.7 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Beleg | Folge | Vorschlag |
|---|---|---|---|---|
| TF-01 | Aktuelle Stufe über den **ganzen Auftrag** (`intOrderID` der ersten Position), nicht je Etappe | `…GetOrderDetailList.sql:103`, `:109` | Etappen desselben Auftrags teilen eine Stufenfolge; höchstens 62 Aufträge betroffen (6'383 Etappen bei 6'321 Aufträgen, `GL:195`) | je Etappe und Richtung (WR-T54) |
| TF-02 | Einlagerung ohne Eintrag: `ISNULL(MIN(…), 29) - 1` = 28 | `…GetOrderDetailList.sql:109-110` | Stufe 29 nie wählbar (Gegenstück zur Auslagerung wäre 30 − 1 = 29) | Beginn bei 29 (WR-T56); an den Texten prüfen (7.5) |
| TF-03 | Einlagerung bietet 20 an (Liste 20 bis «nächste») | `…GetOrderDetailList.sql:142` | «eingelagert» ohne Lagerbuchung möglich; die Auslagerung schliesst 30 aus | 20 nur durch die Buchung (WR-T52) |
| TF-04 | Mengenartikel: Artikel-Id über `tblItemSerialNo` aufgelöst (`INNER JOIN tblItemSerialNo ISN ON CONVERT(int,T.strSerialNo) = ISN.intItemID`) | `…SaveItemSerialTrackingJournal.sql:94-99` | Artikel ohne Seriennummern behalten Artikel 0: Position und Journalzeile mit Artikel 0, jeder weitere Mengenartikel derselben Erfassung gilt als «schon erfasst» (`:223`) und fällt weg; bei Artikeln mit Seriennummern landet eine beliebige Seriennummer im Journal. Die Scanner-Liste filtert `intItemID > 0` (`…GetOrderDetailListMoveIn.sql:79`) | Mengen je Artikel-Id (WR-T64); Übernahme zählt Zeilen mit Artikel 0 (7.5) |
| TF-05 | Prüfung ohne `dbStatus`, Artikel ohne Lagerkunde → «Serien-Nr falsch», mehrfach vorhandene Nummer → Fehler «mehr als ein Wert», die Fassade liefert dann leer | `…CheckSerialNoInfo.sql:38-49`, `:65-67`; `FAS:206-209`; Seriennummer ohne eindeutigen Index (`WRAW/indexes.json`: `IX_tblItemSerialNo_1` bis `_3` auf Artikel, Status, `dbStatus`) | falsche Freigabe bzw. unverständliche Meldung | WR-T59 |
| TF-06 | `GetOrder`: `TOP 1` ohne Sortierung, gelöschte Aufträge nur im Endergebnis ausgeschlossen; Spalte `strName` enthält die Lagerkunden-Id; Bemerkung zeigt «0» bei leerem Volumen bzw. leeren Anweisungen (`ISNULL(OT.strVolume, 0)`), Zeilenwechsel `CHAR(10) + CHAR(13)` vertauscht | `…GetOrder.sql:39-44`, `:70`, `:76-80`, `:84` | falsche oder leere Etappe, «0» in der Anzeige | WR-T58; Bemerkung ohne leere Teile |
| TF-07 | Speichern prüft weder Stufenbereich noch Reihenfolge noch Lagerkunde | `…SaveItemSerialTrackingJournal.sql:21-301` | jeder Client kann beliebige Stufen und fremde Stücke schreiben | WR-T51, WR-T55 bis WR-T57, WR-T61 |
| TF-08 | Fremdartikel-Position: «geliefert» = 1 beim ersten Stück, weitere Seriennummern desselben Artikels ändern sie nicht | `…SaveItemSerialTrackingJournal.sql:137-183` | gelieferte Menge zu klein | WR-T63 |
| TF-09 | Unbekannte Seriennummern still gestrichen, Antwort immer `success`, die Fassade verschluckt Fehler | `…SaveItemSerialTrackingJournal.sql:125`, `:298`; `FAS:304-307` | Stücke fehlen unbemerkt | WR-T66 |
| TF-10 | Keine Berichtigung: kein Löschweg, Stufen nur in einer Richtung | `WSQL/tables/tblItemSerialTrackingJournal.sql:5` | ein Fehlscan (z. B. 35 statt 33) sperrt 33 und 34 der Etappe | WR-T69 (F-T2) |
| TF-11 | `GetUserName` ohne Id liefert alle Benutzer, die Fassade nimmt den ersten | `…GetUserName.sql:28`; `FAS:101-104` | falscher Name | entfällt (W-TR-02) |
| TF-12 | `GetItemInfo`: Platzhalterbild aus dem Text '0xFFD8FFE00010' statt Bytes; Modus 1 ohne Lagerkunden-Filter | `…GetItemInfo.sql:40`, `:57`, `:69` | kein gültiges Bild; Artikel fremder Lagerkunden sichtbar, mehrere Zeilen | entfällt; Seite «Lagerinformation» von Teil 3 mit Sichtbereich |
| TF-13 | Excel: kein Datum, Lagerkunden-Id statt Name, Benutzer = letzter Bearbeiter, Spalte `strStatusTrackin`, Beschreibung «Get Address data for Excel» | `Esp_EXCEL_Tracking.sql:15`, `:30-32` | Liste ohne Zeitbezug | WR-T75 |
| TF-14 | Kunde im Journal uneinheitlich (Erfassung, Einlagerung: Kunde; Auslagerung: 0) | `…SaveItemSerialTrackingJournal.sql:194`; `…SaveMoveInOrder.sql:417`; `…SaveMoveOutOrder.sql:282` | Auswertungen nach Kunde unvollständig | nicht gespeichert (3.6) |
| TF-15 | Positionsliste je Artikel **und** Status gruppiert | `…GetOrderDetailList.sql:83` | derselbe Artikel mehrfach | eine Zeile je Artikel (Summe) |

### 4.8 Reine, getestete Funktionen (Paket TRK, `W/Domain/Wms/Tracking/Rules/`)

- `TrackingStageRules`: `IsInRange`, `IsBaseStage`, `DirectionOf`, `CurrentStage`, `SelectableStages`, `DefaultStage`
  (WR-T51 bis WR-T57). Testfälle: Auslagerung ohne Eintrag → 31..39, Vorgabe 31; nach 30 und 33 → 33..39, Vorgabe 34;
  Einlagerung ohne Eintrag → 29..21, Vorgabe 29; nach 25 → 25..21, Vorgabe 24; nach 20 → leer; Stufen ohne Text fallen
  weg; zurückgenommene zählen nicht.
- `TrackingCodeParser.TryParse("12345-M2")` → (12345, 2); auch mit Leerzeichen und kleinem «m»; sonst `false`
  (WR-T58).
- `TrackingCaptureRules.Evaluate(...)` → Ergebnis je Zeile (WR-T59 bis WR-T64, WR-T66) als reine Funktion über
  vorgeladene Angaben; `ForeignItemDeliveredQuantity(...)` (WR-T63).

---

## 5. Abläufe

### 5.1 Erfassung am Gerät – Auslagerung (Auslieferung)

1. Scanner-App, Seite «Tracking» (Recht `.edit`): Strichcode «<Auftrag>-M<Etappe>» vom Lieferschein scannen oder
   Nummern eingeben → `FindTrackingTask` (WR-T58). Anzeige: Auftrag-Etappe, Lagerkunde, Datum, Bemerkung; Richtung
   (Vorgabe nach den Positionen, WR-T53).
2. Blatt laden → `GetTrackingSheet`: Positionen mit erfassten Stücken je Stufe, aktuelle Stufe, wählbare Stufen mit
   Vorgabe (WR-T54, WR-T55).
3. Stufe wählen; Seriennummern scannen → je Scan `CheckTrackingSerial` (WR-T59, WR-T60): grün «ok», gelb «Rückfrage»,
   rot «abgelehnt» mit Grund; Mengenartikel: Position antippen, Anzahl eingeben (WR-T64).
4. «Speichern» → `CaptureTrackingStage` mit Vorgangsschlüssel; Rückfragen erscheinen gesammelt, «Trotzdem erfassen»
   sendet denselben Befehl mit `ConfirmForeign = true` (WR-T61 bis WR-T67). Ergebnis je Zeile.
5. Aus der Seite heraus: «Artikelinfo» und «Neue Seriennummer» öffnen die Seiten «Lagerinformation» bzw. «Hinzufügen»
   von Teil 3 (2.10).

### 5.2 Erfassung am Gerät – Einlagerung (Abholung beim Kunden)

Wie 5.1 mit Richtung «Einlagerung», Stufen ab 29 absteigend (WR-T56). Unbekannte Seriennummern werden über
«Hinzufügen» (Teil 3) angelegt und danach gescannt. Stücke ohne Position werden nach Rückfrage als Fremdartikel
aufgenommen; Teil 1 legt die Kundenartikel-Position an (WR-T63). Im Lager bucht danach der Scanner «Einlagern auf
Auftrag»; seine Liste zeigt die Positionen der Etappe, weil Tracking 21..29 vorliegt
(`IWmsTrackingReader.HasInboundTrackingAsync`, 2.7), und die Buchung schreibt 20 (WR-T68).

### 5.3 Zurücknehmen

In der Maske «Auftrag» (Baustein «Tracking», Recht `.delete`): Eintrag der aktuellen Stufe wählen → «Zurücknehmen»
→ Rückfrage → `CancelTrackingEntry` (WR-T69). Grundstufen tragen keinen Knopf.

### 5.4 Grundstufe beim Buchen (Teil 1)

Der Buchungsdienst von Teil 1 bucht Bestand, Bewegung, Seriennummer und Journal und ruft in derselben Speicherung
`RecordBaseStagesAsync` (WR-T68). Der Vertrag lehnt nichts ab (er übergeht nur Doppel); die Buchung bricht seinetwegen
nie ab.

### 5.5 Anzeige in den Masken

- **«Auftrag», WMS-Teil (Teil 2):** Baustein `OrderTrackingPanel` je Etappe und Richtung: Kopf «Auslagerung: Stufe 33
  ‹…› – 12 von 15 Stück», darunter je Stück (Artikel-Nr., Bezeichnung, Seriennummer, Menge) die letzte Stufe mit
  Zeitpunkt und Erfasser, aufklappbar alle Einträge; zurückgenommene durchgestrichen → `GetOrderTracking`.
- **«Kundenartikel», Register Seriennummern (Teil 2):** Spalte «Tracking» (letzte Stufe mit Auftrag, WR-T74) über
  `IWmsTrackingReader.GetLastStagesAsync`; Doppelklick zeigt `SerialTrackingHistory` → `GetSerialTracking`.

### 5.6 Liste «Tracking» und Export

Neue Maske «Tracking» im WMS-Menü (Recht `.view`): Filterleiste, Tabelle nach WR-T75, Knopf «Excel» (`.xlsx`, WR-T76),
Sprung zum Auftrag → `ListTrackingEntries`, `ExportTrackingEntries`.

### 5.7 Portal

Unter der Portal-Anmeldung (Teil 4): Abfrage je Auftrag bzw. Seriennummer des eigenen Lagerkunden → `ListPortalTracking`
(WR-T72). Baut Helios die Portal-Oberfläche (F-1), liefert TRO dafür die Ansicht `PortalTrackingView`.

### 5.8 Übernahme

Nach den WMS-Befehlen von Teil 1: Export, Probelauf mit Bericht, Lauf (7.4).

### 5.9 Box-Tracking

Nach F-7 (8.7): Vorschlag Archiv – Schema-Auszug nur lesend, Zusammenfassung je Auftrag exportieren, Sicherung der
Datenbank durch die IT, Programme am Stichtag mit XS:Dispo abschalten.

---

## 6. Schnittstellen

Alle Ports nach `_auftrag-bau.md` «Muster für Ports» (zuerst `bool IsAvailable { get; }`, `CancellationToken` zuletzt,
eine Datei je Port mit Datensätzen und `Unavailable<Port ohne I>`, Fehler `IntegrationErrors.Unavailable("<kurzname>")`,
Adapter `internal sealed class …Adapter(ISender sender)`). Zwischen den Teilen des Bereichs `Wms` gelten modulinterne
Verträge ohne eigenes Speichern (`GP:56-60`, `GP` 3.3).

### 6.1 Port zu den Stammdaten (Paket TRK)

```csharp
// W/Application/Wms/Tracking/Common/Ports/WmsTrackingStageTexts.cs   Namensraum Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports
public interface IWmsTrackingStageTexts
{
    bool IsAvailable { get; }
    /// Alle Werte des Typs 1675 (auch gelöschte) in der Sprache; Deutsch, wenn kein Text in der Sprache vorliegt.
    Task<IReadOnlyList<WmsTrackingStageText>> ListAsync(string language, CancellationToken cancellationToken);
}
public sealed record WmsTrackingStageText(int Stage, string Name, bool IsDeleted);
public sealed class UnavailableWmsTrackingStageTexts : IWmsTrackingStageTexts
{
    public bool IsAvailable => false;
    public Task<IReadOnlyList<WmsTrackingStageText>> ListAsync(string language, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<WmsTrackingStageText>>([]);     // Regeln: alle Nummern als «Stufe n» (WR-T57)
}
```

| Port | Kurzname | Ersatz | Adapter (TRK, `I/Warehouse/Wms/Tracking/`) ruft |
|---|---|---|---|
| `IWmsTrackingStageTexts` | `wms_tracking_stage_texts` | leere Liste | `WmsTrackingStageTextsAdapter`: `new ListTypeValues(WmsTrackingKeys.StageTypeKey, language, TypeValueOrder.Number, IncludeDeleted: true)`; `NotFoundError` (Typ fehlt) → leere Liste und Warnung im Protokoll; `TypeValueItem` → `WmsTrackingStageText(Number, Name, IsDeleted)` |

### 6.2 Bedarf an Teil 1 (modulinterne Verträge; Namen vorläufig, der Koordinator gleicht mit `wms-kern-entwurf.md` ab)

```csharp
// erwartet in W/Application/Wms/<Ordner von Teil 1>/ – von Teil 5 nur benutzt, nicht angelegt
public interface IWmsTaskDirectory
{
    Task<WmsTaskInfo?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);
    Task<WmsTaskInfo?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsTaskInfo>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsTaskLine>> ListLinesAsync(Guid taskId, int orderTyp, CancellationToken cancellationToken); // 1 Auslagern, 2 Einlagern
}
public sealed record WmsTaskInfo(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, Guid ClientId, string ClientName,
    DateOnly DateFrom, string OrderTitle, string TaskText, string Volume, string Instructions, bool IsDeleted);
public sealed record WmsTaskLine(Guid PositionId, Guid ItemId, string ItemNumber, string ItemName, decimal Quantity,
    decimal DeliveredQuantity, bool HasSerialNumbers, bool IsAsset);

public interface IWmsSerialLookup
{
    Task<WmsSerialInfo?> FindAsync(string serialNumber, CancellationToken cancellationToken);               // nur nicht gelöschte
    Task<IReadOnlyList<WmsSerialInfo>> GetManyAsync(IReadOnlyCollection<Guid> serialNumberIds, CancellationToken cancellationToken);
}
public sealed record WmsSerialInfo(Guid SerialNumberId, string SerialNumber, Guid ItemId, Guid? ClientId, bool IsInStock, Guid? OutboundTaskId);
    // IsInStock: Zustand «an Lager» (WMS 1, 2); OutboundTaskId: Etappe der letzten Auslagerung auf Auftrag (WMS 3)

public interface IWmsOrderLines
{
    /// Legt eine Kundenartikel-Position der Auftragsart an (bestellt 0) oder setzt «geliefert» einer vorhandenen
    /// Fremdartikel-Position (WR-T63). Ändert verfolgte Entitäten, speichert NICHT.
    Task<Result<Guid>> UpsertTrackedLineAsync(Guid taskId, int orderTyp, Guid itemId, decimal deliveredQuantity, CancellationToken cancellationToken);
}

public interface IWmsClientScope            // Sichtbereich der Lagerkunden (WR-T71)
{
    Task<IReadOnlyCollection<Guid>?> GetVisibleClientIdsAsync(CancellationToken cancellationToken);    // null = alle
}
```

**Abgleich 26.11.2026 (verbindlich, `WK` 6.6):**

| erwartet (Teil 5) | gilt (Teil 1) |
|---|---|
| `IWmsTaskDirectory.FindTaskAsync`, `GetTaskAsync`, `GetTasksAsync`, `ListLinesAsync(taskId, orderTyp)` | gleichnamig (WA); `ListLinesAsync(taskId, WmsDirection?)`; Datensätze `WmsTaskView` (mit `ClientId`, `ClientName`) und `WmsTaskLineView` (mit `LineId`, `HasSerialNumbers`, `HasAssetNumber`) |
| `IWmsSerialLookup.FindAsync`, `GetManyAsync`; `WmsSerialInfo(…, IsInStock, OutboundTaskId)` | `IWmsScanLookup.FindCodeAsync`, `FindManyAsync`; `WmsCodeInfo` mit `State` (an Lager = 1, 2) und `LastIssueTaskId` |
| `IWmsOrderLines.UpsertTrackedLineAsync(taskId, orderTyp, …)` | gleichnamig mit `WmsDirection` statt `orderTyp` |
| `IWmsClientScope.GetVisibleClientIdsAsync` | `IWmsClientDirectory.GetVisibleClientIdsAsync` |
| Altschlüssel der WMS-Etappen und -Zeilen (7.3) | `wms_tasks.LegacyId`, `wms_order_lines.LegacyId`, `serial_numbers` mit `Origin = 2` (`WK` 3.9, 3.6) |

### 6.3 Verträge, die Teil 5 anbietet (Paket TRK)

```csharp
// W/Application/Wms/Tracking/Common/WmsTrackingJournal.cs   Vertrag und Umsetzung: TRK (W4, mit Teil 1). Benutzer: Buchungsdienst von Teil 1.
public sealed record WmsBaseStageInput(Guid OrderId, Guid TaskId, Guid? PositionId, Guid ClientId, Guid ItemId, Guid? SerialNumberId,
    TrackingDirection Direction, decimal Quantity, DateTimeOffset RecordedAt, Guid? UserId, string UserName);
public interface IWmsTrackingJournal
{
    /// WR-T52, WR-T62, WR-T68: je Eingabe ein Eintrag der Grundstufe (Einlagerung 20, Auslagerung 30), Quelle «Buchung»;
    /// vorhandene (Etappe, Stufe, Artikel, Seriennummer) übergeht er. Ändert verfolgte Entitäten und speichert NICHT.
    /// Liefert die Anzahl neuer Einträge.
    Task<int> RecordBaseStagesAsync(IReadOnlyList<WmsBaseStageInput> inputs, CancellationToken cancellationToken);
    /// Nur falls Teil 1 eine Stornobuchung baut: Grundstufen der Stücke zurücknehmen (ohne Speichern).
    Task<int> CancelBaseStagesAsync(Guid taskId, TrackingDirection direction, IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> serialNumberIds, Guid? userId, CancellationToken cancellationToken);
}

// W/Application/Wms/Tracking/Common/WmsTrackingReader.cs   Benutzer: Teil 1 und 3 (Einlagerungsliste), Teil 2 (Kundenartikel)
public sealed record WmsSerialTrackingState(Guid SerialNumberId, Guid OrderId, Guid TaskId, int Stage, string StageName, DateTimeOffset RecordedAt);
public sealed record WmsTaskTrackingSummary(Guid TaskId, TrackingDirection Direction, int? CurrentStage, decimal PiecesTracked);
public interface IWmsTrackingReader
{
    Task<bool> HasInboundTrackingAsync(Guid taskId, CancellationToken cancellationToken);            // Stufen 21..29 vorhanden (2.7)
    Task<IReadOnlyList<WmsSerialTrackingState>> GetLastStagesAsync(IReadOnlyCollection<Guid> serialNumberIds, string language, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsTaskTrackingSummary>> SummarizeAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
}
```

### 6.4 Lager, Kundenlager, Mietkonto

Keine Verträge zu `LE`, `KE`, `ME` ausser den modulweiten Ports des Lagerkerns (`GP` 3.1): `IWarehouseNames.GetUsersAsync`
(Erfassernamen in Liste und Maske) und `IWarehouseItemCatalog.GetManyAsync` (Artikel-Nr. und Name, falls Teil 1 sie
nicht mitliefert). Teil 5 bucht nicht und kennt keine Lagerorte; der Lagerkern kennt Teil 5 nicht.

### 6.5 Auftrag, Artikel, Kunde

Keine eigenen Ports zu diesen Modulen: Etappe, Positionen und Lagerkunde liest Teil 5 über Teil 1, das die Ports zu
Auftrag, Dossier und Kunde besitzt (`GL` 4.2); Artikelnamen über `IWarehouseItemCatalog`. Den Kunden selbst zeigt
Teil 5 nicht (das Original führt ihn nur uneinheitlich, TF-14). Fehlt eine Angabe in den Verträgen von Teil 1, nennt
das Paket die Methode im Bericht.

### 6.6 Routen

| Methode, Route | Befehl/Abfrage | Recht bzw. Anmeldung | Paket |
|---|---|---|---|
| `GET api/v1/warehouse/wms/tracking/device/tasks?code=&orderNumber=&taskNumber=` | `FindTrackingTask` | Geräte-Anmeldung (Teil 3) + `.edit` | TRE |
| `GET …/device/tasks/{taskId}/sheet?direction=` | `GetTrackingSheet` | dito | TRE |
| `POST …/device/tasks/{taskId}/check` | `CheckTrackingSerial` | dito | TRE |
| `POST …/device/captures` | `CaptureTrackingStage` | dito | TRE |
| `GET api/v1/warehouse/wms/tracking/entries` | `ListTrackingEntries` | `.view` | TRA |
| `GET …/tracking/entries/export` | `ExportTrackingEntries` | `.view` | TRA |
| `GET …/tracking/orders/{orderId}` | `GetOrderTracking` | `.view` | TRA |
| `GET …/tracking/serials/{serialNumberId}` | `GetSerialTracking` | `.view` | TRA |
| `GET …/tracking/stages?language=` | `ListTrackingStages` | angemeldet | TRA |
| `DELETE …/tracking/entries/{entryId}` | `CancelTrackingEntry` (Befehl von TRE) | `.delete` | TRA (Controller) |
| `GET /api/portal/v1/tracking?orderNumber=&serialNumber=&offset=&limit=` und `GET /api/portal/v1/orders/{orderId}/tracking` | `ListPortalTracking`, `GetPortalOrderTracking` | Portal-Anmeldung (Teil 4, Schema «HeliosPortal»), Funktion `orders.read`; Lagerkunde aus der Anmeldung | TRA |

### 6.7 Einsatzstellen in anderen Teilen

| Teil | Stelle | Baustein (TRO) |
|---|---|---|
| Teil 2 | Maske «Auftrag», WMS-Teil: `{/* Teil 5: OrderTrackingPanel */}` | `WEB/warehouse/wms/tracking/panel/OrderTrackingPanel.tsx` (`orderId`) |
| Teil 2 | Maske «Kundenartikel», Register Seriennummern: Spalte «Tracking» und `{/* Teil 5: SerialTrackingHistory */}` | `…/panel/SerialTrackingHistory.tsx` (`serialNumberId`); Spaltenwert über `IWmsTrackingReader` im Lesespeicher von Teil 2 |
| Teil 2 | WMS-Menü: Eintrag «Tracking» (Menüschlüssel `WmsTracking`) | `…/list/TrackingListPage.tsx` |
| Teil 3 | App-Rahmen: Menüpunkt «Tracking» | `…/device/TrackingDevicePage.tsx` |
| Teil 1, 3 | Einlagerungsliste am Scanner: Positionen der Etappe zeigen, wenn `HasInboundTrackingAsync` | – (Vertrag 6.3) |
| Teil 4 | Einsatzstelle `{/* WMS-Portal: OrderTrackingView (Teil 5) */}` in `H/web/src/portal/orders/OrderDetailPage.tsx` (Teil 4 B-11; Funktion `orders.read`, keine eigene) | `…/portal/PortalTrackingView.tsx` |

---

## 7. Übernahme der WMS-Daten

### 7.1 Tabellen, Mengen, Befehle

| Alt-Tabelle (WMS) | Zeilen | Ziel | Befehl | Export (`IMP/exports/`) |
|---|---|---|---|---|
| `tblItemSerialTrackingJournal` | 10'665 (1.20 MB; Primärschlüssel 0.90 MB) | `warehouse.wms_tracking_entries` | `wms-tracking` (Schritt 2) | `wms-tracking.WMS_tblItemSerialTrackingJournal.sql` |
| `tblTypeMaster` (Typ 1675 und seine Werte) mit `tblTypeMasterTextDetail`, `xst_Language` | höchstens 21 Typzeilen [Abgeleitet: Typ + Werte 20..39], Textzeilen je Sprache | Typ 1675 der Stammdaten | `wms-tracking` (Schritt 1) | `wms-tracking.WMS_TrackingStages.sql` |

Mengen: `WSQL/tables/tblItemSerialTrackingJournal.sql:2`; `WRAW/index_size_stats.json` (`PK_tblItemSerialTrackingJournal`).
Die Test-Datenbank (6'287 Zeilen, `INVT:9852-9853`) wird nicht übernommen. Das Journal ist klein und wird ganz
übernommen (seit 16.11.2024, Befund 1).

### 7.2 Export-Abfragen (nur lesend, feste Spaltenliste, Datenbank `XS_WMS_DATA_Welti`)

Das Exportskript schreibt jede Abfrage nach `output/export/masterdata/<zweiter Namensteil>.json`
(`scripts/20_export_masterdata.py:4-8`, `:86`, `:92`, `:98`). WMS- und ERP-Tabellen heissen oft gleich (`tblOrder`,
`tblItem`, `tblTypeMaster`); darum trägt der zweite Namensteil das Präfix **`WMS_`** (Vorschlag für alle WMS-Exporte,
8.0). Die Abfragen enthalten keine gesperrte Spalte (`:33`) und kein `SELECT *` (`:36-41`).

```sql
-- wms-tracking.WMS_tblItemSerialTrackingJournal.sql: alle Spalten (WSQL/tables/tblItemSerialTrackingJournal.sql:7-23)
-- und die Schlüssel für die Zuordnung (7.3); auch Zeilen mit dbStatus = 'D'.
SELECT
    J.intItemSerialTrackingJournalID, J.intSerialID, J.intItemID, J.intOrderID, J.intOrderTaskID, J.intOrderDID,
    J.intCustomerID, J.intMoveType, J.intStatusTracking, J.decQty, J.strRemarks, J.intCompanyID, J.dbStatus,
    J.intCreatedBy, J.dtmCreatedDate, J.intUpdatedBy, J.dtmUpdatedDate,
    U.strUserName AS strCreatedByName, U.intAbacusID AS intCreatedByAbacusID,
    OH.intOrderNo, OH.intReferenceOrderID, OH.intCompDepID,
    OT.intTaskNumber, OT.intReferenceOrderTaskID,
    OD.intReferenceOrderDID, OD.intOrderTyp,
    ISN.strSerialNo, ITM.strItemNo, ITM.IsSerialNo
FROM tblItemSerialTrackingJournal AS J
LEFT JOIN tblUser AS U ON U.intUserID = J.intCreatedBy
LEFT JOIN tblOrder AS OH ON OH.intOrderID = J.intOrderID
LEFT JOIN tblOrderTask AS OT ON OT.intOrderTaskID = J.intOrderTaskID
LEFT JOIN tblOrderDetail AS OD ON OD.intOrderDID = J.intOrderDID
LEFT JOIN tblItemSerialNo AS ISN ON ISN.intSerialID = J.intSerialID
LEFT JOIN tblItem AS ITM ON ITM.intItemID = J.intItemID
ORDER BY J.intItemSerialTrackingJournalID
```

```sql
-- wms-tracking.WMS_TrackingStages.sql: Typ 1675 und seine Werte mit allen Texten.
SELECT
    T.intTypeID, T.intParentID, T.intValue, T.strAbbr, T.intText1_tx_key, T.intCompanyID, T.dbStatus,
    D.intLanguageID, L.strLangCode, D.strText, D.dbStatus AS strTextDbStatus
FROM tblTypeMaster AS T
LEFT JOIN tblTypeMasterTextDetail AS D ON D.intTxtID = T.intText1_tx_key AND D.intCompanyID = T.intCompanyID
LEFT JOIN xst_Language AS L ON L.intLanguageID = D.intLanguageID
WHERE T.intTypeID = 1675 OR T.intParentID = 1675
ORDER BY T.intValue, D.intLanguageID
```

Alle Spalten sind im Spaltenexport der WMS-Datenbank vorhanden (`WRAW/columns.json`, geprüft für `tblUser`,
`tblOrder`, `tblOrderTask`, `tblOrderDetail`, `tblItem`, `tblItemSerialNo`, `tblTypeMaster`, `tblTypeMasterTextDetail`,
`xst_Language`). `WmsTrackingImport` prüft beim Lesen, ob alle Spalten vorhanden sind, und bricht sonst mit
«WMS_…json stammt nicht aus dem Export wms-tracking» ab. Abgleich 26.11.2026: beide Abfragen liefern zusätzlich
`DB_NAME() AS strSourceDb` und filtern `WHERE DB_NAME() = N'XS_WMS_DATA_Welti'` wie alle WMS-Exporte (`WK` 7.2).

### 7.3 Zuordnung der alten Schlüssel

| Alt | Ziel | Weg | ohne Treffer |
|---|---|---|---|
| `intOrderTaskID` (WMS) | `TaskId` | Altschlüssel, den Teil 1 am WMS-Teil der Etappe führt (Herkunft WMS, `GL` E-4); sonst `intReferenceOrderTaskID` → `OrderTask.LegacyId` (`O/Domain/Orders/OrderTask.cs:108`) | Zeile übergangen, Bericht |
| `intOrderID` | `OrderId` | Auftrag der Etappe; Gegenprobe `intReferenceOrderID` → `OrderEntry.LegacyId` | Bericht (Abweichung) |
| `intCompDepID` des Auftrags | `ClientId` | Lagerkunde von Teil 1 (Altschlüssel) | übergangen, Bericht |
| `intItemID` | `ItemId` | Artikelzuordnung von Teil 1 (Herkunft WMS) | übergangen; Artikel 0 = TF-04, eigener Zähler |
| `intSerialID` | `SerialNumberId` | Seriennummer von Teil 1 (Herkunft WMS); 0 oder leer → `null`; bei Mengenartikeln (`IsSerialNo = 0`) immer `null` (TF-04) | `null`, Bericht |
| `intOrderDID` | `PositionId` | Positionszuordnung von Teil 1 (E-2: Kundenartikel-Position mit WMS-Schlüssel, sonst `intReferenceOrderDID` → Position des Auftrags) | `null` |
| `intMoveType`, `intStatusTracking` | `Direction`, `Stage` | unverändert; Richtung muss zum Stufenbereich passen | Stufe ausserhalb 20..39 oder Widerspruch: übergangen, Bericht |
| `decQty` | `Quantity` | unverändert; ≤ 0 → 1 bei Seriennummern, sonst übergangen | Bericht |
| `intCreatedBy` | `RecordedByUserId`, `RecordedByName` | Benutzerzuordnung von Teil 1 (Personal-Nr. → `User.AbacusNumber`); Name aus `strCreatedByName` | Id leer, Name bleibt |
| `dtmCreatedDate` | `RecordedAt` | Ortszeit `Europe/Zurich` → UTC (Muster `IMP/AddressImport.cs:348`) | – |
| `dbStatus = 'D'` | `IsCancelled = true` | – | – |
| `intItemSerialTrackingJournalID` | `LegacyId` | – | – |
| – | `Source` | `Import` (3); `OperationId` leer | – |

Doppel (gleiche Etappe, Stufe, Artikel, Seriennummer) übernimmt der Lauf einmal (kleinste Journal-Nr.) und zählt den
Rest. Stufentexte (Schritt 1): Zeile 1675 mit `intParentID = -1` → Typ «Tracking-Stufe» (Name aus dem deutschen Text,
sonst «Tracking-Stufe»), Schlüssel 1675, `LegacyId` leer; Werte mit `intParentID = 1675` → Nummer = `intValue`, Text der
Firmensprache als Name, übrige Sprachen als Übersetzungen, `dbStatus = 'D'` → gelöscht. Ist der Schlüssel 1675 durch
einen anderen Typ belegt oder ist die Zeile 1675 kein Typ, bricht Schritt 1 mit Meldung ab (Entscheid beim
Koordinator).

### 7.4 Reihenfolge und Befehle

Nach den Schritten 0 bis 5 des Gesamtplans (`GP:537-552`) und nach den WMS-Befehlen von Teil 1 (`wms-clients`,
`wms-items`, `wms-serials`, `wms-orders`; Gesamtreihenfolge `GL` 7.4) als
**letzter WMS-Befehl**, weil das Journal auf alle verweist:

```
python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only wms-tracking      # --only Pflicht (WK 7.2)
Helios.LegacyImport wms-tracking --dir <Export-Ordner> --tenant <Guid> --dry-run --report
Helios.LegacyImport wms-tracking --dir <Export-Ordner> --tenant <Guid> --report
```

Probeläufe auf einem Abzug jederzeit; der endgültige Lauf am Stichtag, nachdem XS:Lager und die Scanner angehalten
sind (C-079: kein Parallelbetrieb). Wiederholbar: ein zweiter Lauf ändert keine übernommene Zeile (`LegacyId`) und
übernimmt nur fehlende; Schritt 1 aktualisiert Texte und legt nichts doppelt an. Bericht `wms-tracking-report.json`
(Muster `IMP/Program.cs:63`).

### 7.5 Bericht und Prüfungen

- Zeilen gelesen = übernommen + übergangen (je Grund) + Doppel.
- Zählung je Richtung × Stufe × Monat und je Quelle im Original (Stufe 20/30 = Grundstufe des Scanners, übrige =
  Erfassung): **erste Antwort auf F-6** (gibt es Erfassungen, seit wann, bis wann, wie viele Benutzer).
- Zeilen mit Artikel 0 (TF-04) und Mengenartikel-Zeilen mit Seriennummer.
- Stufen ohne Text, Texte für 29 und 20 (TF-02, TF-03), Werte des Typs ausserhalb 20..39.
- Etappen, Aufträge, Seriennummern, Artikel, Benutzer ohne Zuordnung (Berichte nennen nur alte Schlüssel und Zahlen,
  `GP` 5).

### 7.6 Nicht übernommen; Bestand des Box-Trackings

- Nicht übernommen: der Stand an der Seriennummer (3.6), die Test-Datenbank.
- **`XS_BOX_DATA`** (325'641 Zeilen, 2.9) wird nach der vorläufigen Antwort auf F-7 nicht in Helios übernommen, sondern
  archiviert (8.7). Spalten und Prozedurtexte liegen nicht vor; vor jedem Export braucht es einen Schema-Auszug nur
  lesend mit den Extraktionsskripten, wie für die WMS-Datenbank (Koordinator). Unterschriften und Namen von
  Mitarbeitenden gehen in keinen Export.

---

## 8. Baupakete

### 8.0 Abgleich mit Gesamtplan und Teilen 1 bis 4 (Hinweise an den Koordinator)

1. **Welle des Kerns.** Teil 1 (W4, `GL` 7) muss die Grundstufen über `IWmsTrackingJournal` schreiben; ein Paket darf nur gegen
   Signaturen derselben oder früherer Wellen programmieren (`GP:427-429`). Darum gehört **TRK in dieselbe Welle wie Teil 1**
   (nach `GL` 7 verzahnt W4); TRE, TRA, TRO, TRU in W6 (`GL` 7), TRB unabhängig. Verworfen: TRK in W6 mit einem Platzhalter-Vertrag
   in Teil 1 (zweiter Vertrag, Grundstufen erst nach W6 prüfbar).
2. **An Teil 1** (erledigt, `WK` Kopf, 3.6, 6.6, 7.1): keine Spalte für den Tracking-Stand an `serial_numbers` und im Seriennummer-Journal (3.6); Aufruf von
   `RecordBaseStagesAsync` in «Einlagern/Auslagern auf Auftrag» (WR-T68); Verträge 6.2 (oder gleichwertige mit Namen
   im Bericht); Einlagerungsliste über `HasInboundTrackingAsync` (2.7); Positionen mit Artikel 0 nicht übernehmen
   (TF-04); Altschlüssel der WMS-Etappen und -Positionen am WMS-Teil führen (7.3).
3. **Exportnamen** (erledigt, `WK` 7.2, `GL` 7.4): alle WMS-Exporte mit `WMS_` im zweiten Namensteil (`<befehl>.WMS_<Tabelle>.sql`, 7.2), sonst
   überschreiben sie die ERP-Exporte gleichen Namens (wie `GP` G-W05).
4. **An Teil 2, 3, 4:** Einsatzstellen nach 6.7; Teil 3 nennt die Geräte-Richtlinie, Teil 4 die Portal-Richtlinie und
   die Herkunft des Lagerkunden aus der Anmeldung (Namen ersetzen die Platzhalter in 8.3, 8.4).
5. Keine Datei von `LE`, `KE`, `ME` oder der Teile 1 bis 4 wird angelegt oder geändert.

### 8.1 Übersicht

| Paket | Inhalt | Ordner (nur diese) | Welle | Voraussetzung |
|---|---|---|---|---|
| **TRK** Tracking-Kern | Domäne (Ids, Werte, `WmsTrackingEntry`, Regeln 4.8, Repository-Schnittstelle), Verträge 6.3, Port 6.1 mit Ersatz und Adapter, Rechte, Fehler, Persistenz (Konfiguration, Repository, Leser, Umsetzung `IWmsTrackingJournal`) | `W/Domain/Wms/Tracking/**`; `W/Application/Wms/Tracking/Common/**`; `W/Infrastructure/Persistence/Wms/Tracking/**`; `I/Warehouse/Wms/Tracking/**`; Tests `TW/Wms/Tracking/Domain/**`, `TW/Wms/Tracking/Persistence/**`, `TI/Warehouse/Wms/Tracking/**` | W4 | W1 bis W4 zusammengeführt; Signaturen Teil 1 (gleiche Welle) |
| **TRE** Erfassung (Server) | Abfragen und Befehle für das Gerät, Zurücknehmen, Geräte-Controller | `W/Application/Wms/Tracking/Capture/**`; `W/Infrastructure/Wms/Tracking/Capture/**`; `W/Api/Wms/Tracking/Device/**`; Tests `TW/Wms/Tracking/Capture/**` | W6 | TRK, Teil 1, Teil 3 (Geräte-Anmeldung) |
| **TRA** Anzeige und Liste (Server) | Abfragen Auftrag, Seriennummer, Liste, Export, Stufen, Portal; beide Controller | `W/Application/Wms/Tracking/Views/**`; `W/Infrastructure/Wms/Tracking/Views/**`; `W/Api/Wms/Tracking/Views/**`; Tests `TW/Wms/Tracking/Views/**` | W6 | TRK, Teil 1, Teil 4 (Portal-Anmeldung); Befehl `CancelTrackingEntry` von TRE (Signatur) |
| **TRO** Oberfläche | Geräteseite, Bausteine für Teil 2, Liste «Tracking», Portal-Ansicht | `WEB/warehouse/wms/tracking/**` | W6 | Routen und Datensätze 8.3, 8.4 |
| **TRU** Übernahme | Befehl `wms-tracking`, zwei Exporte | `IMP/WmsTrackingImport.cs`, `IMP/WmsTrackingImportSupport.cs`, `IMP/exports/wms-tracking.*.sql`; Tests `TW/Wms/Tracking/Import/**` | W6 | TRK; Übernahmen von Teil 1 |
| **TRB** Box-Tracking | nach F-7: Archiv-Exporte (Vorschlag), sonst nichts bzw. eigener Entwurf | `IMP/exports/box-archive.*.sql` | unabhängig, vor dem Stichtag | F-7; Schema-Auszug `XS_BOX_DATA` |

Bei weniger Agenten: TRE + TRA; TRO + TRU. **Erster nutzbarer Stand** (W6): TRK + TRE + TRO (Geräteseite) mit den
Grundstufen aus Teil 1. **Zweiter Stand:** + TRA + TRO (Bausteine, Liste, Portal) + TRU.

### 8.2 Signaturen TRK

```csharp
// W/Domain/Wms/Tracking/WmsTrackingIds.cs   Muster O/Domain/Orders/OrderIds.cs (IGuidStronglyTypedId, UUID v7)
public readonly record struct WmsTrackingEntryId(Guid Value) : IGuidStronglyTypedId<WmsTrackingEntryId>;

// W/Domain/Wms/Tracking/WmsTrackingValues.cs
public enum TrackingDirection { Inbound = 1, Outbound = 2 }        // Original intMoveType; Auftragsart 2 bzw. 1
public enum TrackingSource { Booking = 1, Device = 2, Import = 3 }
public static class WmsTrackingKeys
{
    public const int StageTypeKey = 1675;                           // Typ der Stammdaten (3.4)
    public const int InboundBase = 20, InboundFirst = 29, OutboundBase = 30, OutboundLast = 39;
    public static int ToOrderTyp(TrackingDirection direction);      // Inbound → 2, Outbound → 1 (WR-T53)
}

// W/Domain/Wms/Tracking/WmsTrackingEntry.cs   nur anhängen; Mandant wie die übrigen Entitäten des Moduls
public sealed class WmsTrackingEntry : Entity<WmsTrackingEntryId>
{
    public Guid OrderId { get; }  public Guid TaskId { get; }  public Guid? PositionId { get; }  public Guid ClientId { get; }
    public Guid ItemId { get; }  public Guid? SerialNumberId { get; }  public TrackingDirection Direction { get; }  public int Stage { get; }
    public decimal Quantity { get; }  public TrackingSource Source { get; }  public Guid? OperationId { get; }
    public DateTimeOffset RecordedAt { get; }  public Guid? RecordedByUserId { get; }  public string RecordedByName { get; }
    public bool IsCancelled { get; }  public DateTimeOffset? CancelledAt { get; }  public Guid? CancelledByUserId { get; }  public int? LegacyId { get; }
    public static Result<WmsTrackingEntry> RecordBaseStage(WmsTrackingEntryData data);                       // Stufe 20/30, WR-T52
    public static Result<WmsTrackingEntry> RecordCapture(WmsTrackingEntryData data, Guid operationId);       // 21..29, 31..39, WR-T51, WR-T64
    public static Result<WmsTrackingEntry> Import(WmsTrackingEntryData data, int legacyId, bool isCancelled); // 20..39, Richtung passt
    public Result Cancel(Guid userId, DateTimeOffset at);                                                     // WR-T69 (nicht Booking)
}
public sealed record WmsTrackingEntryData(Guid OrderId, Guid TaskId, Guid? PositionId, Guid ClientId, Guid ItemId, Guid? SerialNumberId,
    TrackingDirection Direction, int Stage, decimal Quantity, DateTimeOffset RecordedAt, Guid? RecordedByUserId, string RecordedByName);

// W/Domain/Wms/Tracking/IWmsTrackingRepository.cs
public interface IWmsTrackingRepository
{
    Task<IReadOnlyList<WmsTrackingEntry>> ListByTaskAsync(Guid taskId, bool includeCancelled, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsTrackingEntry>> ListByOperationAsync(Guid operationId, CancellationToken cancellationToken);
    Task<WmsTrackingEntry?> GetAsync(WmsTrackingEntryId id, CancellationToken cancellationToken);
    void Add(WmsTrackingEntry entry);
}

// W/Domain/Wms/Tracking/Rules/TrackingStageRules.cs (4.8)
public static class TrackingStageRules
{
    public static bool IsInRange(TrackingDirection direction, int stage);
    public static bool IsBaseStage(TrackingDirection direction, int stage);
    public static TrackingDirection? DirectionOf(int stage);
    public static int? CurrentStage(TrackingDirection direction, IReadOnlyCollection<int> recordedStages);
    public static IReadOnlyList<int> SelectableStages(TrackingDirection direction, IReadOnlyCollection<int> recordedStages,
        IReadOnlyCollection<int>? definedStages);                  // null = ohne Texte (WR-T57)
    public static int? DefaultStage(TrackingDirection direction, IReadOnlyCollection<int> recordedStages, IReadOnlyCollection<int>? definedStages);
}
// W/Domain/Wms/Tracking/Rules/TrackingCodeParser.cs
public static class TrackingCodeParser { public static bool TryParse(string? code, out int orderNumber, out int taskNumber); }
// W/Domain/Wms/Tracking/Rules/TrackingCaptureRules.cs – reine Prüfung je Zeile (WR-T59 bis WR-T64, WR-T66) über vorgeladene Angaben
public enum TrackingCaptureOutcome { Saved = 0, AlreadyRecorded = 1, NeedsConfirmation = 2, Rejected = 3 }

// W/Application/Wms/Tracking/Common/WmsTrackingPermissions.cs
public static class WmsTrackingPermissions
{
    public const string Prefix = "warehouse.wms.tracking";
    public const string View = Prefix + ".view", Edit = Prefix + ".edit", Delete = Prefix + ".delete";
}
// W/Application/Wms/Tracking/Common/WmsTrackingErrors.cs – Codes: wms.tracking.task_not_found, .not_a_storage_order,
//   .serial_unknown, .serial_wrong_client, .item_without_client, .serial_in_stock, .serial_not_on_task, .foreign_item,
//   .stage_out_of_range, .stage_not_selectable, .base_stage_reserved, .quantity_invalid, .serial_required, .quantity_required,
//   .already_recorded, .not_current_stage, .base_stage_not_cancellable, .already_cancelled
// W/Application/Wms/Tracking/Common/WmsTrackingJournal.cs, WmsTrackingReader.cs: 6.3
// W/Application/Wms/Tracking/Common/Ports/WmsTrackingStageTexts.cs: 6.1

// W/Infrastructure/Persistence/Wms/Tracking/: WmsTrackingEntryConfiguration.cs (Tabelle wms_tracking_entries, Indizes 3.5,
//   Prüfung stage BETWEEN 20 AND 39, quantity > 0), WmsTrackingRepository.cs, WmsTrackingJournal.cs (Umsetzung),
//   WmsTrackingReader.cs, WmsTrackingRegistration.cs:
public static IServiceCollection AddWmsTrackingFoundation(this IServiceCollection services);
    // Repository, Journal, Leser; services.TryAddScoped<IWmsTrackingStageTexts, UnavailableWmsTrackingStageTexts>();
// I/Warehouse/Wms/Tracking/WmsTrackingStageTextsAdapter.cs (6.1), WmsTrackingIntegrationRegistration.cs:
public static IServiceCollection AddWarehouseWmsTrackingIntegration(this IServiceCollection services);
    // services.Replace(ServiceDescriptor.Scoped<IWmsTrackingStageTexts, WmsTrackingStageTextsAdapter>());
```

### 8.3 Signaturen TRE (Erfassung, Server)

```csharp
// W/Application/Wms/Tracking/Capture/TrackingCaptureContracts.cs   Namensraum …Application.Wms.Tracking.Capture
public sealed record FindTrackingTask(string? Code, int? OrderNumber, int? TaskNumber) : IQuery<TrackingTaskDto>;          // WR-T58
public sealed record TrackingTaskDto(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, Guid ClientId, string ClientName,
    DateOnly DateFrom, string Remarks, IReadOnlyList<TrackingDirection> Directions, TrackingDirection DefaultDirection);
public sealed record GetTrackingSheet(Guid TaskId, TrackingDirection Direction) : IQuery<TrackingSheetDto>;               // WR-T54 bis WR-T57
public sealed record TrackingSheetDto(Guid TaskId, TrackingDirection Direction, int? CurrentStage, IReadOnlyList<TrackingStageOption> Stages,
    IReadOnlyList<TrackingSheetLine> Lines);
public sealed record TrackingStageOption(int Stage, string Name, bool IsDefault);
public sealed record TrackingSheetLine(Guid? PositionId, Guid ItemId, string ItemNumber, string ItemName, decimal Quantity,
    bool HasSerialNumbers, IReadOnlyList<TrackingStageCount> Recorded);                                                    // eine Zeile je Artikel (TF-15)
public sealed record TrackingStageCount(int Stage, decimal Quantity);
public sealed record CheckTrackingSerial(Guid TaskId, TrackingDirection Direction, string SerialNumber) : IQuery<TrackingSerialCheckDto>;
public sealed record TrackingSerialCheckDto(string SerialNumber, TrackingCaptureOutcome Outcome, Guid? SerialNumberId, Guid? ItemId,
    string ItemNumber, string ItemName, string? ErrorCode, string Message);
public sealed record CaptureTrackingStage(Guid OperationId, Guid TaskId, TrackingDirection Direction, int Stage,
    IReadOnlyList<string> SerialNumbers, IReadOnlyList<TrackingQuantityInput> Quantities, bool ConfirmForeign)
    : ICommand<TrackingCaptureResultDto>;                                                                                  // WR-T59 bis WR-T67
public sealed record TrackingQuantityInput(Guid ItemId, decimal Quantity);
public sealed record TrackingCaptureResultDto(Guid OperationId, int Saved, bool NeedsConfirmation, IReadOnlyList<TrackingCaptureLineDto> Lines);
public sealed record TrackingCaptureLineDto(string Key, TrackingCaptureOutcome Outcome, string? ErrorCode, string Message);  // Key = Seriennummer bzw. Artikel-Nr.
public sealed record CancelTrackingEntry(Guid EntryId) : ICommand;                                                         // WR-T69, Recht .delete

// W/Infrastructure/Wms/Tracking/Capture/: Lesespeicher für das Blatt (bei Bedarf); TrackingCaptureRegistration.cs:
public static IServiceCollection AddWmsTrackingCapture(this IServiceCollection services);

// W/Api/Wms/Tracking/Device/WmsTrackingDeviceController.cs   [Route("api/v1/warehouse/wms/tracking/device")]
// [Authorize(Policy = <Geräte-Richtlinie aus Teil 3>)]; das Recht .edit prüfen die Handler
public sealed class WmsTrackingDeviceController(ISender sender) : ControllerBase
{
    [HttpGet("tasks")] public Task<ActionResult<TrackingTaskDto>> FindTask([FromQuery] string? code, [FromQuery] int? orderNumber, [FromQuery] int? taskNumber, CancellationToken cancellationToken);
    [HttpGet("tasks/{taskId:guid}/sheet")] public Task<ActionResult<TrackingSheetDto>> GetSheet(Guid taskId, [FromQuery] TrackingDirection direction, CancellationToken cancellationToken);
    [HttpPost("tasks/{taskId:guid}/check")] public Task<ActionResult<TrackingSerialCheckDto>> Check(Guid taskId, CheckTrackingSerialBody body, CancellationToken cancellationToken);
    [HttpPost("captures")] public Task<ActionResult<TrackingCaptureResultDto>> Capture(CaptureTrackingStage command, CancellationToken cancellationToken);
}
public sealed record CheckTrackingSerialBody(TrackingDirection Direction, string SerialNumber);
```

### 8.4 Signaturen TRA (Anzeige, Liste, Portal)

```csharp
// W/Application/Wms/Tracking/Views/TrackingViewContracts.cs   Namensraum …Application.Wms.Tracking.Views
public sealed record GetOrderTracking(Guid OrderId) : IQuery<OrderTrackingDto>;
public sealed record OrderTrackingDto(Guid OrderId, int OrderNumber, IReadOnlyList<TaskTrackingDto> Tasks);
public sealed record TaskTrackingDto(Guid TaskId, int TaskNumber, TrackingDirection Direction, int? CurrentStage, string? CurrentStageName,
    decimal PiecesTracked, decimal PiecesPlanned, IReadOnlyList<TrackedPieceDto> Pieces);
public sealed record TrackedPieceDto(Guid ItemId, string ItemNumber, string ItemName, Guid? SerialNumberId, string SerialNumber,
    decimal Quantity, IReadOnlyList<TrackingEntryDto> Entries);
public sealed record TrackingEntryDto(Guid Id, int Stage, string StageName, decimal Quantity, TrackingSource Source,
    DateTimeOffset RecordedAt, string RecordedBy, bool IsCancelled, bool CanCancel);
public sealed record GetSerialTracking(Guid SerialNumberId) : IQuery<IReadOnlyList<SerialTrackingRowDto>>;
public sealed record SerialTrackingRowDto(Guid EntryId, int OrderNumber, int TaskNumber, TrackingDirection Direction, int Stage,
    string StageName, DateTimeOffset RecordedAt, string RecordedBy, bool IsCancelled);
public enum TrackingListSort { Original = 0, RecordedAtDescending = 1, Order = 2 }                       // Original = Stufe, Artikel
public sealed record ListTrackingEntries(Guid? ClientId, int? OrderNumber, string? SerialNumber, string? ItemNumber,
    int? StageFrom, int? StageTo, DateOnly? From, DateOnly? To, bool IncludeCancelled,
    TrackingListSort Sort = TrackingListSort.Original, int Offset = 0, int Limit = 100) : IQuery<TrackingListPage>;  // WR-T71, WR-T75
public sealed record TrackingListPage(IReadOnlyList<TrackingListRow> Rows, int TotalCount);
public sealed record TrackingListRow(Guid Id, int? LegacyId, Guid OrderId, int OrderNumber, int TaskNumber, string SerialNumber,
    string ItemNumber, string ItemName, decimal Quantity, int Stage, string StageName, TrackingDirection Direction, string ClientName,
    string RecordedBy, DateTimeOffset RecordedAt, bool IsCancelled);
public sealed record ExportTrackingEntries(ListTrackingEntries Filter) : IQuery<TrackingExportFile>;    // WR-T76, höchstens 50'000 Zeilen
public sealed record TrackingExportFile(string FileName, string ContentType, byte[] Content);
public sealed record ListTrackingStages(string? Language) : IQuery<IReadOnlyList<TrackingStageOption>>;
public sealed record ListPortalTracking(Guid ClientId, int? OrderNumber, string? SerialNumber, int Offset = 0, int Limit = 100)
    : IQuery<PortalTrackingPage>;                                                                        // WR-T72; ClientId setzt der Controller
public sealed record PortalTrackingPage(IReadOnlyList<PortalTrackingRow> Rows, int TotalCount);
public sealed record PortalTrackingRow(int OrderNumber, int TaskNumber, string ItemNumber, string ItemName, string SerialNumber,
    decimal Quantity, int Stage, string StageName, DateTimeOffset RecordedAt);

// W/Infrastructure/Wms/Tracking/Views/: TrackingViewReadStore.cs (Abfragen über die Indizes 3.5), TrackingCsvWriter.cs,
// TrackingViewRegistration.cs:
public static IServiceCollection AddWmsTrackingViews(this IServiceCollection services);

// W/Api/Wms/Tracking/Views/WmsTrackingController.cs   [Route("api/v1/warehouse/wms/tracking")] – Routen 6.6
// W/Api/Wms/Tracking/Views/WmsPortalTrackingController.cs   [Route("<Portal-Präfix von Teil 4>/tracking")]
// [Authorize(Policy = <Portal-Richtlinie aus Teil 4>)]; ClientId aus der Portal-Anmeldung (Lagerkunde der Anmeldung, Teil 4)
```

### 8.5 Signaturen TRO (Oberfläche, `WEB/warehouse/wms/tracking/`)

| Datei | Inhalt |
|---|---|
| `trackingTypes.ts`, `trackingApi.ts` | Datensätze 8.3, 8.4; Aufrufe der Routen 6.6 |
| `device/TrackingDevicePage.tsx` | Seite der Scanner-App (5.1, 5.2): Auftragsfeld mit Scan, Richtung, Stufenliste (Vorgabe markiert), Scanliste mit Farbe je Ergebnis, Mengenfeld je Mengenartikel, «Speichern», Rückfragedialog, Sprünge zu «Lagerinformation» und «Hinzufügen» (Routen von Teil 3); Scan als Tastatureingabe (F-3); ungespeicherte Scans bleiben bis zum Speichern in der Seite |
| `panel/OrderTrackingPanel.tsx` | Baustein der Maske «Auftrag» (5.5), «Zurücknehmen» nur mit Recht `.delete` |
| `panel/SerialTrackingHistory.tsx` | Verlauf einer Seriennummer (5.5) |
| `list/TrackingListPage.tsx` | Maske «Tracking» (5.6), Filter, Tabelle WR-T75, «Excel» |
| `portal/PortalTrackingView.tsx` | nur falls Helios die Portal-Oberfläche baut (F-1) |

Prüfung `npx --no-install tsc --noEmit` im Ordner `web/` (`_auftrag-bau.md` Regel 3); Aussehen nach dem neuen
Erscheinungsbild, kompakt.

### 8.6 Signaturen TRU (Übernahme)

```csharp
// IMP/WmsTrackingImport.cs   eingetragen in tableImports (IMP/Program.cs:63) mit "wms-tracking-report.json"
internal static class WmsTrackingImport
{
    public const string Command = "wms-tracking";
    public static Task<int> RunAsync(IServiceProvider services, string directory, Guid tenantId, bool dryRun, string? reportPath,
        CancellationToken cancellationToken);
    // Schritt 1: WMS_TrackingStages.json → Typ 1675 (7.3); Schritt 2: WMS_tblItemSerialTrackingJournal.json gestreamt
    // (JsonSerializer.DeserializeAsyncEnumerable) → WmsTrackingEntry.Import; Zuordnungen aus den Tabellen von Teil 1 und Auftrag.
}
// IMP/WmsTrackingImportSupport.cs
internal sealed record LegacyTrackingRow(int Id, int? SerialId, int? ItemId, int? OrderId, int? TaskId, int? OrderDetailId, int? CustomerId,
    int? MoveType, int? Stage, decimal? Quantity, string? DbStatus, int? CreatedBy, DateTime? CreatedAt, string? CreatedByName,
    int? CreatedByAbacusId, int? OrderNumber, int? ReferenceOrderId, int? ClientLegacyId, int? TaskNumber, int? ReferenceTaskId,
    int? ReferenceOrderDetailId, int? OrderTyp, string? SerialNumber, string? ItemNumber, bool? IsSerialItem);
internal sealed record LegacyTrackingStageRow(int TypeId, int ParentId, int? Value, string? Abbreviation, string? DbStatus,
    int? LanguageId, string? LanguageCode, string? Text, string? TextDbStatus);
internal sealed class WmsTrackingImportReport;   // Zähler nach 7.5
// IMP/exports/wms-tracking.WMS_tblItemSerialTrackingJournal.sql, wms-tracking.WMS_TrackingStages.sql: 7.2
```

### 8.7 TRB: Box-Tracking je nach F-7

| Variante | Inhalt | Helios-Code | Aufwand [Abgeleitet] |
|---|---|---|---|
| **Archivieren** (Vorschlag, F-7) | (1) Schema-Auszug von `XS_BOX_DATA` nur lesend (Koordinator); (2) Export-Abfragen `IMP/exports/box-archive.BOX_OrderSummary.sql` (je Auftrag und Etappe: Anzahl Kisten, je Schritt 10/20/30/40, erster und letzter Zeitpunkt) und `box-archive.BOX_OrderBoxTrace.sql` (Kistenbewegungen ohne Namen), Spalten nach dem Schema-Auszug, ohne Unterschriften; Lauf `python scripts/20_export_masterdata.py --db XS_BOX_DATA --only box-archive`, Ablage der Dateien im Archiv; (3) Sicherung der Datenbank durch die IT mit Aufbewahrungsfrist; (4) Handgeräte, Webdienst und `XSBoxTracking` am Stichtag mit XS:Dispo abschalten | keiner (kein Import-Befehl) | klein |
| **Ablösen** | eigener Entwurf nach dem Schema-Auszug: Kistenverfolgung je Auftrag/Etappe mit vier Schritten, Gebäude und Stockwerke (Adressen, Gebäude-Nr. von Teil 4), Fahrzeuge, Etikettenbereiche, Unterschrift in der Dokumentablage der Etappe, Seite der Scanner-App; Übernahme der Kistenbewegungen | eigene Pakete (geschätzt drei) | mittel |
| **Weglassen** | nichts; die Daten gehen mit dem alten Server verloren | keiner | – (nicht empfohlen ohne Sicherung) |

### 8.8 Gemeinsame Dateien (ändert nur der Koordinator; die Pakete nennen die Zeilen im Bericht)

| Datei | Zeile | Paket |
|---|---|---|
| `W/Infrastructure/DependencyInjection.cs` | `services.AddWmsTrackingFoundation();` · `services.AddWmsTrackingCapture();` · `services.AddWmsTrackingViews();` | TRK · TRE · TRA |
| `I/Warehouse/Wms/WmsIntegrationRegistration.cs` (gemeinsame Datei nach Teil 1, `WK` 8.2) | `services.AddWarehouseWmsTrackingIntegration();` | TRK |
| Migration `WarehouseDbContext` (nach W4, in `WarehouseWms` von Teil 1) | Tabelle `wms_tracking_entries`, Indizes 3.5, Fremdschlüssel auf die Tabellen von Teil 1 | TRK |
| `…SystemAdmin.Application/Navigation/MenuCatalog.cs` (`PermissionPrefixes`) | `["WmsTracking"] = "warehouse.wms.tracking",` | TRA |
| `…SystemAdmin.Application/Navigation/menu.json` | Eintrag «Tracking» im WMS-Menü (Gruppe von Teil 2) | TRO |
| `H/web/src/app/screens.tsx` | `['WmsTracking', { component: TrackingListPage }],` | TRO |
| Einsatzstellen Teil 2 und 3 | nach 6.7 | TRO |
| `IMP/Program.cs` | `[WmsTrackingImport.Command] = ("wms-tracking-report.json", WmsTrackingImport.RunAsync),` in `tableImports` (`:63`) und `wms-tracking` in der Hilfe (`:55`) | TRU |
| `TW/Helios.Modules.Warehouse.Tests.csproj` | keine (Verweise setzt der Koordinator vor W1, `GP` G-W24) | – |

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-TR-01 | Tracking | Methodenrechte über Portal-Rollen in der Fassade (`GetRolePermission`, `…List`, `GetUser`) | Helios-Rechte `warehouse.wms.tracking.*` und Geräte-Anmeldung (Teil 3) | vorgesehen |
| W-TR-02 | Tracking | `GetUserName` und Personal-Nr. als Parameter | angemeldeter Benutzer (WR-T65); TF-11 | vorgesehen |
| W-TR-03 | Tracking | Spalten `intCustomerID`, `intCompanyID`, `strRemarks`, `intUpdatedBy`, `dbStatus` | abgeleitet bzw. immer gleich (3.6) | vorgesehen |
| W-TR-04 | Seriennummern | Stand an der Seriennummer und im Seriennummer-Journal | aus dem Journal abgeleitet (WR-T74); Hinweis an Teil 1 | vorgesehen |
| W-TR-05 | Tracking | eigene Artikelinfo und eigene Seriennummer-Anlage (`GetItemInfo`, `GetItemID`, `GetClientGroupItem`, `SaveItemSerialNumber`) | Seiten «Lagerinformation» und «Hinzufügen» von Teil 3; TF-12 | vorgesehen |
| W-TR-06 | Tracking | Logdatei, Zeitstempel-Muster, Platzhalterbild der Fassade | ungenutzt bzw. fehlerhaft (`FAS:11`, `:13`; TF-12) | vorgesehen |
| W-TR-07 | Tracking | eigener Host «WMSTracking» | Endpunkte im Helios-Host; Erreichbarkeit von aussen nach F-2 | vorgesehen |
| W-TR-08 | Tracking | direkte Excel-Verbindung (`Esp_EXCEL_Tracking`) | Liste mit Export (WR-T75, WR-T76; F-12) | vorgesehen |
| W-TR-09 | Tracking | Anlage-Nr. beim Tracking | im Original nicht gespeichert (auskommentiert, `…SaveItemSerialTrackingJournal.sql:34-36`) | vorgesehen |
| W-TR-10 | Übernahme | Tracking-Zeilen der Test-Datenbank | Testdaten (`INVT:9852-9853`) | vorgesehen |
| W-TR-11 | Box-Tracking | Handgerät, Webdienst, `XSBoxTracking`, Übernahme von `XS_BOX_DATA` | nach F-7 vorläufig nicht in Gebrauch; Archiv statt Übernahme (8.7) | Kandidat |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-TR-01 | Stufen | aktuelle Stufe je Auftrag (TF-01) | je Etappe und Richtung (WR-T54) | vorgesehen |
| A-TR-02 | Stufen | Einlagerung beginnt bei 28, 20 am Gerät wählbar (TF-02, TF-03) | Beginn 29; 20/30 nur durch Buchung (WR-T52, WR-T56) | vorgesehen (an den Texten prüfen) |
| A-TR-03 | Prüfung | nur Lagerkunde, getrennt vom Speichern, gelöschte Seriennummern zählen (TF-05, TF-07) | Lagerkunde, Auftrag und Zustand beim Speichern im Server, Rückfrage bei Fremdem (WR-T59 bis WR-T61) | vorgesehen |
| A-TR-04 | Speichern | Mengenartikel mit Artikel 0, stille Verluste, immer `success`, keine Transaktion (TF-04, TF-09) | Mengen je Artikel, Ergebnis je Zeile, eine Speicherung, Vorgangsschlüssel (WR-T64, WR-T66, WR-T67) | vorgesehen |
| A-TR-05 | Stufen | aktuelle Stufe nicht erneut wählbar | Nachtrag vergessener Stücke zur aktuellen Stufe (WR-T55, WR-T56) | vorgesehen |
| A-TR-06 | Fremdartikel | «geliefert» = 1 beim ersten Stück (TF-08) | Anzahl verschiedener Stücke (WR-T63) | vorgesehen |
| A-TR-07 | Berichtigung | kein Zurücknehmen (TF-10) | Zurücknehmen der aktuellen Stufe mit Recht (WR-T69) | Kandidat (F-T2) |
| A-TR-08 | Anzeige | keine Maske, Excel ohne Datum (TF-13) | Bausteine in «Auftrag» und «Kundenartikel», Liste «Tracking» mit Zeit, Etappe, Richtung, Lagerkundenname (WR-T75) | vorgesehen |
| A-TR-09 | Portal | keine Anzeige für Lagerkunden belegt | Anzeige der eigenen Aufträge ohne Mitarbeiternamen (WR-T72) | Kandidat (F-T1) |
| A-TR-10 | Texte | Typgruppe 1675 der WMS-Datenbank, Kennung kollidiert mit der ERP-Datenbank | Typ 1675 der Stammdaten ohne Altschlüssel (3.4) | vorgesehen |
| A-TR-11 | Etappe | `TOP 1` ohne Prüfung, «0» in der Bemerkung (TF-06) | eindeutige Suche über den Lagerauftrag, Bemerkung ohne leere Teile (WR-T58) | vorgesehen |
| A-TR-12 | Positionsliste | je Artikel und Status (TF-15) | je Artikel | vorgesehen |

---

## 10. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; je mit vorläufiger Annahme (der Bau wartet nicht darauf).

| Nr. | Frage | Warum | Vorläufige Annahme |
|---|---|---|---|
| F-6 (präzisiert) | **Sendungsverfolgung.** Wer erfasst heute die Stufen 21-29 und 31-39 (Fahrer, Monteure, Lager), mit welchem Gerät und Programm, und muss das am Stichtag laufen? Welche Texte haben die Stufen? | Der Client fehlt, die Fassade ist für eine Web-Site gebaut (Host «WMSTracking»); ob die 10'665 Zeilen Erfassungen oder nur Grundstufen des Scanners sind, zeigt erst der Probelauf (7.5) | Ja: Seite «Tracking» der Scanner-App, Anzeige in Maske, Liste und Portal; der Probelauf wird vor der Abnahme vorgelegt |
| F-7 (präzisiert) | **Box-Tracking.** Werden die Umzugskisten noch mit dem Handgerät «Relocation Utility» (Windows CE, 2010), dem Webdienst und `XSBoxTracking` (2020) verfolgt? Wie lange müssen die Daten (318'904 Kistenbewegungen, 2'321 Aufträge, Unterschriften) aufbewahrt werden? | eigenständig, nirgends verknüpft; Prozeduren zuletzt 2020 geändert | Nicht mehr in Gebrauch; nicht nachbauen; archivieren (Sicherung plus Zusammenfassung je Auftrag), nicht übernehmen (8.7) |
| F-T1 | **Portal.** Sollen Lagerkunden im Portal die Stufen ihrer Aufträge sehen, und welche Angaben (Stufe, Text, Zeitpunkt; Namen der Mitarbeitenden)? | im Original keine Portal-Anzeige belegt; Personendaten an Externe | Ja, Stufe mit Text und Zeitpunkt, ohne Namen |
| F-T2 | **Berichtigung.** Darf eine falsch erfasste Stufe zurückgenommen werden (heute nicht möglich), und wer darf das? | ein Fehlscan sperrt heute die übersprungenen Stufen (TF-10) | Ja, nur Einträge der aktuellen Stufe, mit «Löschen» der Liste «Tracking» |
| F-T3 | **Reihenfolge beim Ausliefern.** Dürfen Stücke Stufen über 30 erhalten, bevor sie im Lager auf diesen Auftrag ausgebucht sind (heute ja)? | Prüfung «gegen Auftrag» (WR-T60) | Ja, mit Rückfrage |

Dazu aus der Gliederung: **F-2** (Erreichbarkeit aus dem Internet: werden die Stufen unterwegs erfasst, braucht der
Geräte-Endpunkt Zugang von aussen), **F-3** (Web-App auf dem Handgerät), **F-12** (Excel-Format der Listen).

Nach den Grundsätzen entschieden (keine Frage; bei der Abnahme zu bestätigen): Stufen je Etappe statt je Auftrag
(A-TR-01); Einlagerung ab 29 und 20/30 nur durch Buchung (A-TR-02); Prüfungen im Server mit Ergebnis je Zeile
(A-TR-03, A-TR-04); Nachtrag zur aktuellen Stufe (A-TR-05); Texte als Typ 1675 der Stammdaten (A-TR-10); ganzes
Journal übernehmen, Test-Datenbank nicht; Liste als `.xlsx` über `ISpreadsheetWriter` von Teil 2.

Offen ohne Frage: die Stufentexte (kommen mit dem Export, 7.2); die Zahl der Erfassungen im Journal (Probelauf, 7.5);
Spalten und Prozedurtexte von `XS_BOX_DATA` (Schema-Auszug, 7.6); die Namen der Verträge von Teil 1 und der
Richtlinien von Teil 3 und 4 (Koordinator, 8.0).
