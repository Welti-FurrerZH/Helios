# Entwurf: Masken «Lager» und «Lager Inventur»

Stand: 26.11.2026. Bauplan für das Modul `Helios.Modules.Warehouse` (Schema `warehouse`, Gerüst
vorhanden). Grundlage: `docs/geschaeft/_auftrag-entwurf.md`, `docs/geschaeft/geschaeftskern-vertrag.md`
(Kürzel `V`; er gilt für die Mechanik zwischen Modulen), `docs/geschaeft/_auftrag-bau.md` (Stand der
Wellen 1 bis 7), `docs/abweichungen-vom-original.md` (Kürzel `Reg.`). Gebaut sind Stammdaten,
Offerte, Dossier, Auftrag (`AE`), Disposition, Rückmeldung; die Rechnung (`RE`) ist im Bau.

**Prüfung.** Am 26.11.2026 unabhängig gegengelesen: Contexts Reiter für Reiter, 60 Fundstellen
nachgeschlagen, Anschluss an `src/` und `web/src/` geprüft; Berichtigungen sind eingearbeitet
(u. a. F-L06, W-L18, Übernahmeregel «Rücknahme», Paketgrenzen 8.1, Basisklassen 3, neue F-L30 bis
F-L34, VL-5).

**Gesamtplan.** `docs/geschaeft/warehouse-gesamtplan.md` (26.11.2026) geht diesem Entwurf vor: Aufbau des Moduls, Eigentum der Tabellen,
Ports, Paketzuschnitt, Wellen und Fragen gelten von dort. Angepasste Stellen tragen den Vermerk «(Gesamtplan)».

**Kennzeichnung.** Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen. «nach A16 2.8» heisst:
aus der Analyse übernommen, hier nicht erneut gelesen. «Annahme» = nicht belegt, nach den Grundsätzen
entschieden, bei der Abnahme zu bestätigen. «neu» = im Original nicht vorhanden. Vermutete Fehler des
Originals sind aus dem Code gelesen und nicht an Daten geprüft (keine Datenbank, kein Netzwerk).

**Kürzel der Fundstellen** (relativ zum Projektstamm `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `XW`, `XI` | `output/sys/XS_SYS_V250_Welti/contexts/Warehouse.resolved.xml`, `WarehouseInventory.resolved.xml` |
| `WM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsWarehouseManager.cs` |
| `BL`, `BO` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWarehouse.cs`, `clsOrder.cs` |
| `RP` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/dlgWarehouseSelectPrintlist_2.cs` |
| `SC/` | `decompiled_x/Scanner_XSStockSD/XSStockSD/XSStockSD/` (Handscanner des ERP-Lagers) |
| `SP/`, `TBL/`, `FN/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/`, `…/functions/` |
| `A06`, `A08`, `A16`, `A25`, `A27` | `output/analysis/framework/06-logic-order-project.md`, `08-logic-warehouse-wms.md`, `16-manager-warehouse.md`, `output/analysis/satellites/25-xswms-client.md`, `27-android-lager-app.md` |
| `TM`, `COV` | `output/analysis/type_master.json`, `output/analysis/sp_coverage.json` |
| `H/` | `helios-erp-v2/` |

Inhalt: 1 Zweck und Ablauf · 2 Aufbau der Masken · 3 Datenmodell · 4 Regeln und Rechnungen ·
5 Abläufe · 6 Schnittstellen · 7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen ·
10 Fragen an den Auftraggeber.

---

## 1. Zweck und Ablauf

1. «Lager» verwaltet die Lagerorte eines Bereichs als Baum: Lagerhaus → Stockwerk → Gestell → Fach,
   darin Container und Palettenplatz/Liftvan (`XW:1027-1037`).
2. Im Baum stehen unter den Orten die Artikelbestände (Menge je Artikel und Ort) und, aus dem
   Kundenlager, die eingelagerten Güter mit Kunde und Auftrag (`SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:62-77`).
3. Der Benutzer legt Orte an, ändert ihre Eigenschaften, hängt sie per Ziehen um, checkt Container
   und Liftvans ein und aus und gibt Fächer für Bereiche frei (A16 2.6, 2.7).
4. Im Reiter «Artikel-Lagerung» bucht er Artikel ein, aus oder um (`XW:1257-1261`); jede Buchung
   ändert den Bestand und schreibt eine Zeile ins Lagerjournal (A08 3.1).
5. «Auslagern» nimmt die Positionen der Arten Verkauf und Miete einer Etappe auf, deren Rüstschein
   gedruckt ist (Status 20), und bucht ihre Lieferung: gelieferte Menge, Status 21 «Lagerausgang
   gebucht», bei Miete die Lieferung ins Mietkonto (`SP/usp_WARE_SaveSimpleRemoval.sql:119-248`).
6. Erst ab Status 21 sind Verkauf und Miete fakturierbar (RE 4.3 R-11); den Status setzt nur das
   Lager (Maske oder Handscanner, A06 11.1).
7. «Einlagern» mit Auftrag ist die Rücknahme: Mietartikel gehen aus dem Mietkonto, verkaufte Artikel
   mindern die gelieferte Menge (`SP/usp_WARE_SaveSimpleStorage.sql:332-642`).
8. «Lager Inventur» führt Inventurläufe: Zählungen (heute vom Handscanner) werden je Ort und Artikel
   komprimiert, mit dem Systembestand verglichen, und die vom Benutzer gesetzte Lagermenge wird als
   Korrektur gebucht (`XI:63-98`; `SP/usp_WARE_INV_SaveWarehouseInventoryCompareDetail.sql:85-129`).
9. Beide Masken drucken: das Lager sechs Listen (`RP:60-101`), die Inventur nichts (`XI:350` ohne Aktion).
10. Weiter geht es zur Rechnung (Status 21, gelieferte Menge), zum Mietkonto (Lieferung, Rücknahme)
    und – mit eigenen Entwürfen – zum Kundenlager, zur Scanner-Schnittstelle und zum WMS.

---

## 2. Aufbau der Masken

### 2.1 Maske «Lager» (Context `Warehouse`, Fenster 1100 × 900, `XW:607`; Menü `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:219-220`)

Der Aufbau folgt dem Original: Baum links, rechts oben die Inhaltsliste, rechts unten drei Reiter.
Es ist keine Einzelbeleg-Maske; die Regel «keine dauernd sichtbare Liste» (`_auftrag-bau.md`,
Stand nach Welle 6) trifft nicht zu, Baum und Inhaltsliste sind das Original.

| Teil | Inhalt im Original | Tabellen / Prozeduren | Einordnung |
|---|---|---|---|
| Kopf «Lagerverwaltung» | «Neu» (Lagerhaus, Stockwerk, Gestell, Fach, Container, Palettenplatz/Liftvan), Speichern, Drucken, Rückgängig/Widerrufen/Ausschneiden/Kopieren/Einfügen (`XW:1076-1132`); Menü «Bearbeiten» mit Aktualisieren, Löschen, Eigenschaften (`:1095-1111`) | `tblWarehouse`, `…Floor`, `…Rack`, `…Bin`, `tblContainerLiftvan`, `tblWarehouseMapping`, `tblWarehouseShare` über `Generic` (`:519-534`, `:566-567`) | Kern; Bearbeiten-Funktionen des Browsers tot (W-L01) |
| Leiste über dem Baum | Baumansicht ein/aus, Expandieren, Kollabieren; «Zurück», «Vorwärts», «Übergeordnet» ausgeblendet (`XW:1141-1150`) | – | Kern; Ausgeblendetes tot (W-L15) |
| Baum `dtvWarehouseMapping` | Orte Typ 1–6, Bestände Typ 7, Kundengüter als Knoten Typ 7 (`XW:1153`, `:621`) | `usp_WARE_GetRecursiveWarehouseMappingWithDetail` (`XW:564`) | Kern |
| Inhaltsliste `dlvWarehouseMapping` | Kinder des gewählten Knotens: Name, Menge, Auftrag, Kunde, «LD Cre.-Datum» (`XW:1156-1165`) | dieselbe | Kern |
| Reiter «Container», «Palettenplatz/Liftvan» | Nummer, Name, im Lager, Vermietet, Länge, Breite, Höhe; Hinzufügen, Blättern, Suchen (`XW:1167-1224`) | `usp_WARE_GetContainerLiftvan` (`@intType` 1 bzw. 2, `XW:159-172`) | Kern |
| Reiter «Artikel-Lagerung» | Unterreiter einlagern/auslagern/umlagern; Leiste mit Bezeichnung der Buchungsart, «Einzelner Artikel hinzufügen», «aus Auftrag übernehmen», «Zurücksetzen», «Mietartikel Rücknahme»; Felder Bestellung, Artikelgruppe, Artikelkategorie, Artikel*, Menge*, Quelle*, Ziel*, Beschreibung*; Leiste der Liste «Einträge entfernen», Blättern, Position/Anzahl (`XW:1287-1298`); Liste Artikel, Bestellung, Quelle, Ziel, Menge (in der Liste änderbar, `:1307`), Menge (Rücknahme) (änderbar, `:1308`), Beschreibung; Knopf «Aktion» (`XW:1225-1316`). Je Unterreiter sichtbar (`WM:1031-1094`): **einlagern** Ziel und Schalter «Mietartikel Rücknahme», Liste ohne Bestellung, Quelle, Menge (Rücknahme), kein Ziehen auf die Liste; nach «aus Auftrag übernehmen» (Dialog «Artikel einlagern») zusätzlich die Spalten Bestellung und **Menge (Rücknahme)**, vorbelegt 0, und «Einzelner Artikel hinzufügen» gesperrt (`WM:2686-2694`); **auslagern** Bestellung und Quelle, Ziehen erlaubt; **umlagern** Quelle und Ziel, Ziehen erlaubt, «aus Auftrag übernehmen» gesperrt. Ziehen eines Bestandsknotens auf die Liste legt eine Zeile an (Quelle = Ort, Menge = Bestand), auf «Artikel» wählt er den Artikel; Ziehen eines Orts (Art 4–6) auf «Ziel» setzt das Ziel aller markierten Zeilen (nach A16 2.9, `WM:3573-3672`) | `usp_ITEM_GetItemList`, `usp_WARE_GetWarehouseMappingPath`, `usp_WARE_GetWarehouseMappingParentElement`, `usp_WARE_GetWarehouseDetail`; Buchen über `BL` → `usp_WARE_SaveSimpleStorage`, `usp_WARE_SaveNewOrderDetail` + `usp_WARE_SaveSimpleRemoval`, `usp_WARE_SaveMoveItem` (`XW:262-378`, `:549-570`) | Kern; «Menge (Rücknahme)» entfällt (W-L18) |
| Dialog «aus Auftrag übernehmen» | Etappen mit Dossier, Auftrag, Arbeitsschrittnr., Datum (Von), Kunde; Ankreuzen einer Etappe; sieben ausgeblendete Suchfelder (`XW:637-713`, versteckt `:670-687`) | `usp_WARE_GetOrderTaskList`, dann `usp_WARE_GetWarehouseStorageInfo` (`XW:487-506`) | Kern (Auslagern); Versteckte tot (W-L14) |
| Dialog «Artikel einlagern» | Auftr.-Nr.*, Arbeitsschrittnr.* (`XW:971-1013`) | `usp_WARE_GetWarehouseMoveInStorageInfo` (`XW:507-517`) | Kern (Einlagern) |
| Eigenschaften-Dialoge | Lager (Bereich, Name*, Kunde, Strasse1/2, PLZ/Ort, Land, Telefon, Telefax, Reparatur; Anzeige Gestelle/Fächer/Volumen/Verfügbar/Belegt total, `XW:714-786`), Stockwerk und Gestell (Name*, Volumen, `:787-856`), Fach (Name*, Volumen, Volumen belegt, OZL, ZFL, Reservieren, «Bereiche zuordnen», `:857-908`), Container/Liftvan (Name, Nummer*, im Lager, Vermietet, Länge/Breite/Höhe/Volumen, Transfer (Kran), «Bereiche zuordnen», `:909-970`) | Stammtabellen, `tblWarehouseShare` mit Auswahl «Bereich» (`:1014-1019`) | Kern; Summen ohne Schreiber und Kran tot (W-L04, W-L06) |
| Doppelklick auf Knoten unter einem Fach | Dialog «Neuordnen» Lager → Stockwerk → Regal → Platz (nach A16 2.8) | `usp_WARE_GetWarehouseFloorRack` | Zusatz (→ «Verschieben nach…», A-L04) |
| Drucken | Auswahl: Lagerjournal, Artikel Kontoblatt, Artikel Lagerbestand, Mietartikelbestellungen, Verkaufsartikelbestellung, Lagerfach Etiketten (`RP:60-101`; `BL:3344-3376`) | `usp_RPLL_1514_GetWarehouseJournal`, `…GetItemAccountBalanceSheet`, `…GetItemOnStock`, `usp_WARE_LL_InitRentItemsPerDay`, `usp_WARE_LL_InitSalesItemsPerPeriod`, `usp_WMS_WARE_GetWarehouseBinName` (in der ERP-Datenbank nicht vorhanden, A08 3.6) | Kern; Etiketten im Original nicht lauffähig (F-L27) |
| Fuss | «Abbrechen» (`XW:1321-1323`); beim Schliessen speichert die Maske offene Strukturänderungen (Aktion `Closing`, `XW:71-86`) | – | Rahmen (Registerkarte schliessen); Speichern beim Schliessen entfällt (W-L19) |

Sicht nach Bereich: Administratoren laden alles, alle anderen nur die Lagerhäuser ihres Bereichs
samt Inhalt (Baum und Freigaben mit `%COMPANYDEPARTMENT%`), und nur deren Orte als Quelle und Ziel
(`XW:134-243`, `:280-303`, `:335-356`; die Quellprozedur filtert über denselben Baum,
`SP/usp_WARE_GetWarehouseMappingParentElement.sql:70`). Die Stammtabellen und die **Listen Container/Liftvan** lädt die Maske dagegen für alle
ungefiltert (`XW:190-227`: `usp_WARE_GetContainerLiftvan` kennt `@intCompDepID`,
`SP/usp_WARE_GetContainerLiftvan.sql:94-96`, die Maske übergibt ihn aber nicht): Jeder sieht alle
Container und Liftvans. Im Original nur ein Ladefilter; der Nachbau prüft auf dem Server (A-L03,
R-L05).

### 2.2 Maske «Lager Inventur» (Context `WarehouseInventory`, Fenster 960 × 720, `XI:173`; Menü `menu.json:223-224`)

Ein einzelner Inventurlauf mit «Suchen» (Dialog) und «Neu»; keine dauernd sichtbare Liste.

| Teil | Inhalt im Original | Tabellen / Prozeduren | Einordnung |
|---|---|---|---|
| Kopf «Inventur» | Drucken, Rückgängig…, Suchen, Neu (`XI:379-391`); Menü «Datei» mit Neu, Speichern (gesperrt, ohne Aktion `Save`, `XI:348`), Drucken, Beenden; Menü «Bearbeiten» mit Aktualisieren, Löschen (ohne Aktion `Delete`, `:363`), Suchen (F3) (`XI:345-370`) | – | Kern; Drucken, Speichern und Löschen des Menüs ohne Aktion (F-L22, W-L13) |
| Kopfzeilen | Bezeichnung (fett), Status als «Status: ‹Text›» (`XI:463`, `:471`; `SP/usp_WARE_INV_InitWarehouseInventoryCompareDetail.sql:97`) | `usp_WARE_INV_InitWarehouseInventoryCompareDetail` (1. Ergebnis) | Kern |
| Leiste | «Speichern» (Korrektur buchen), «Inventardaten koprimieren», «Bezeichnung ändern» (`XI:464-470`) | `SaveInventory` → `usp_WARE_INV_SaveWarehouseInventoryCompareDetail`; `usp_WARE_INV_CompressWarehouseInventoryDetail`; `Generic` (`XI:130-140`) | Kern |
| Reiter «Vergleich und Korrektur» | Ankreuzen, Artikel, Menge Inventar, Menge an Lager, «efektive Lagermenge (Korrektur)», Lagerort (`XI:404-423`) | 2. Ergebnis der Init-Prozedur | Kern; Ankreuzen ohne Wirkung (W-L13) |
| Reiter «Inventardetail (komprimiert)» | Artikel, Menge, Bewegung, Status, Lagerort (`XI:424-442`) | `tblWarehouseInventoryDetail` | Kern |
| Reiter «Inventar Journal» | Artikel, Menge, Serien-Nr., Status, Lagerort (`XI:443-461`) | `tblWarehouseInventoryJournal` (`usp_WARE_INV_GetWarehouseInventoryJournal`) | Kern; «Serien-Nr.» im Original leer (F-L31) |
| Dialog Suchen (Titel «Kundenlager», Text «suche Offerte», `XI:186`) | Bereich (Nicht-Admin gesperrt, `XI:5`), Inventarlauf Bezeichnung, Datum (Häkchen, aus), Inventarstatus; Leiste Suchen, Anzahl angekreuzt, Schnellsuche mit «Finde Nächstes» (`XI:230-237`); Liste Ankreuzen (eines), Inventar ID, Datum, Bezeichnung, Status; Ok (nur mit angekreuztem Lauf, `XI:145-147`; schliesst nur mit Treffern, `:99`), Zurücksetzen, Abbrechen (`XI:186-254`) | `usp_WARE_INV_GetWarehouseInventory`, Typliste 1376 (`XI:16-23`) | Kern; «Zurücksetzen» wirkungslos (F-L30) |
| Dialog «Lager-Inventur» (neu anlegen, Bezeichnung ändern) | Inventarlauf Bezeichnung* (`XI:255-316`) | `usp_WARE_INV_NewUpdWarehouseInventory`; Bezeichnung ändern über `Generic` (`XI:101-108`) | Kern; Abbrechen speichert vermutlich (F-L32) |
| Fuss | «Abbrechen» (`XI:473-475`) | – | Rahmen (Registerkarte schliessen) |
| Aktualisieren | ruft den nicht definierten Befehl `GetWarehouseInventory` mit Feldern, die es in der Maske nicht gibt (`XI:27-43`, Befehle `:130-140`) | – | tot (F-L22) |
| Buchungsdialog `dlgGoods`, Befehl `GetRentAccountSelectList` | nicht definiert bzw. unbenutzt (`XI:70`, `:133`) | – | tot (W-L13) |

Die Zählungen schreibt im Original nur der Handscanner (`SP/SDsp_WARE_SaveWarehouseInventoryJournal.sql`;
`COV:387`: `Scanner_XSStockSD`); die Maske kann nicht zählen.

---

## 3. Datenmodell für den Nachbau

Schema `warehouse`, Kontext `WarehouseDbContext` (vorhanden; (Gesamtplan) ein Kontext für alle Bereiche des Moduls,
Persistenz dieses Entwurfs unter `…Infrastructure/Persistence/Stock/`, Gesamtplan 1.2). Tabellen in snake_case; jede Tabelle
trägt `tenant_id` und `legacy_id` (eindeutig je Mandant, wo genannt). Basisklassen
(`H/src/Helios.Shared/Helios.Shared.Domain/Primitives/`): Lagerort und Inventurlauf sind
`AuditableEntity<TId>` (Prüfspalten, weiches Löschen, Versionsmarke `xmin`). Der **Bestand** ist
`AggregateRoot<StockBalanceId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp` – Versionsmarke
ja (R-L36), aber **ohne** `ISoftDeletable`, weil der `AuditingInterceptor` ein Löschen sonst in ein
weiches verwandelt und die leere Zeile die Eindeutigkeit (Ort, Artikel) blockiert. Bewegungen,
Freigaben, Zählungen, Inventurzeilen und Belegungen sind `Entity<TId>, IAuditable, IAuditStamp,
ITenantScoped, ITenantStamp` (Muster `OrderClaimJournalEntry` in
`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderClaim.cs:257`; ohne
`ITenantStamp` setzt der Interceptor keinen Mandanten). Über Modulgrenzen nur `Guid`: Artikel,
Bereich, Land, Kunde, Auftrag, Etappe, Position, Benutzer.

### 3.1 Aggregat `StorageLocation` (Lagerort; Tabelle `storage_locations`)

Ein Modell für die sechs Arten statt sechs Stammtabellen und der Zuordnung `tblWarehouseMapping` mit
polymorphem `intElementID` und den Sonderwerten `intParentID` −1 (Wurzel) und −9 (nicht eingelagert)
(`TBL/tblWarehouseMapping.sql:6-17`; `WM` nach A16 2.5; A-L01).

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `StorageLocationId` | ja | neu |
| `Kind` | `StorageLocationKind` (1 Lagerhaus, 2 Stockwerk, 3 Gestell, 4 Fach, 5 Container, 6 Liftvan) | ja, fest | `intType` (`XW:1029-1034`) |
| `ParentId` | `StorageLocationId?` | Arten 2–4 ja; 1 nie; 5/6 nur eingelagert | `intParentID` (−1, −9 → leer) |
| `IsCheckedIn` | `bool` | ja | 5/6: «im Lager» (`intMapped`, abgeleitet aus `intParentID <> -9`, `SP/usp_WARE_GetContainerLiftvan.sql:71`); übrige immer `true`. Im Dialog nur beim Anlegen wählbar (vorbelegt und nur änderbar, wenn der gewählte Knoten die Art aufnehmen darf, nach A16 2.6 `WM:1475-1479`), danach Anzeige; ein-/auschecken durch Ziehen (R-L07) |
| `Name` | `string` (200) | Arten 1–4 ja | `strName`, `strFloorName`, `strRackName`, `strBinName`; 5/6: «Name» = `strText` |
| `Number` | `string` (50) | Arten 5/6 ja | `strNumber` |
| `VolumeM3` | `decimal(10,2)` ≥ 0 | – | `decVolume` (2–6) |
| `DepartmentId` | `Guid?` | Art 1 ja | `tblWarehouse.intCompDepID` |
| `CustomerId` | `Guid?` | – | Art 1 «Kunde» `intCustomerID` |
| `Street1`, `Street2`, `PostalCode`, `City`, `CountryId`, `Phone`, `Fax` | Text (200/20/100), `Guid?` | – | Art 1 `strAddress1/2`, `strZip`, `strCity`, `intCountryID`, `strPhone`, `strFax` |
| `IsRepair` | `bool` | – | Art 1 «Reparatur» `IsRepair` |
| `IsBonded`, `IsFreeZone`, `IsReserved` | `bool` | – | Art 4 «OZL», «ZFL», «Reservieren» (`TBL/tblWarehouseBin.sql:11-13`) |
| `LengthM`, `BreadthM`, `HeightM` | `decimal(10,2)` ≥ 0 | – | Arten 5/6 |
| `IsRented` | `bool` | – | Arten 5/6 «Vermietet»: nur Anzeige, nur aus der Übernahme (kein Schreiber, `TBL/tblContainerLiftvan.sql:5`) |
| `Shares` | Liste `StorageLocationShare` | – | `tblWarehouseShare` |
| `LegacyMappingId`, `LegacyElementId` | `int?` | – | `intMappingID`; Schlüssel der Stammtabelle |

`StorageLocationShare` (Tabelle `storage_location_shares`): `Id`, `LocationId`, `DepartmentId`;
eindeutig (`location_id`, `department_id`); `SetShares` ersetzt die Zeilen hart (die Geschichte
trägt die Prüfspalte des Orts); nur an Arten 4–6 (`WM` nach A16 2.6, `XW:893`, `:955`). Alt
`intWShareID`.

Abgeleitet, nicht gespeichert: Pfad («Lagerhaus/Stockwerk/Gestell/Fach[/Container[/Liftvan]]»),
Summen des Lagerhauses (R-L08). Indizes: (`tenant_id`, `parent_id`), (`tenant_id`, `kind`),
(`tenant_id`, `department_id`) gefiltert auf Art 1, (`tenant_id`, `legacy_mapping_id`) eindeutig.
Keine Eindeutigkeit der Namen (das Original kennt keine; die Oberfläche warnt bei Gleichnamigen
unter demselben Ort, Annahme).

### 3.2 `StockBalance` (Bestand; Tabelle `stock_balances`)

Im Original Knoten Typ 7 im Baum mit Zeile in `tblWarehouseDetail` (`TBL/tblWarehouseDetail.sql:6-18`).

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `StockBalanceId` | ja | neu |
| `LocationId` | `StorageLocationId` (Arten 4–6) | ja | `intParentID` der Zuordnung Typ 7 |
| `ItemId` | `Guid` → Artikel | ja | `intItemID` |
| `Quantity` | `decimal(12,2)` > 0 | ja | `decQty` |
| `StoredSince` | `DateTimeOffset` | ja | «LD Cre.-Datum» = `dtmCreatedDate` der Bestandszeile (`XW:1162`) |
| `LegacyDetailId` | `int?` | – | `intDetailID` |

Eindeutig (`tenant_id`, `location_id`, `item_id`); Index (`tenant_id`, `item_id`). Eine Zeile mit
Menge 0 wird entfernt (hart, ohne `ISoftDeletable`, siehe Kopf von 3; ihre Geschichte steht im
Journal). `decQtyReserved` und `intRentAcountID` entfallen (W-L07).

### 3.3 `StockMovement` (Lagerbewegung; Tabelle `stock_movements`, nur Einfügen)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `StockMovementId` | ja | neu |
| `BookingId`, `LineNumber` | `Guid`, `int` | ja | Vorgang einer Buchung (alt ersatzweise `intQueueID`); eindeutig (`tenant_id`, `booking_id`, `line_number`) – eine zweite Übermittlung bucht nicht doppelt |
| `Kind` | `StockMovementKind` (1 Einlagerung, 2 Auslagerung, 3 Umlagerung) | ja | `intMoveType` (A08 2.3) |
| `ItemId` | `Guid` | ja | `intItemID` |
| `Quantity` | `decimal(12,2)` ≠ 0 | ja | `decQty`; negativ nur bei der Korrektur einer Rücknahme (`SP/usp_WARE_SaveSimpleStorage.sql:360`, `:677`); (Gesamtplan) im Nachbau nur aus der Übernahme |
| `FromLocationId`, `ToLocationId` | `StorageLocationId?` | je nach Art | `intWBinIDFrom/To` (nur Fächer, F-L16) |
| `FromPath`, `ToPath` | `string` (400) | – | Momentaufnahme des Pfads bei der Buchung (alt vier Schlüssel Lager/Stockwerk/Regal/Fach) |
| `ValueDate` | `DateOnly` | ja | `dtmMoveDate` «Valuta» |
| `BookedAt` | `DateTimeOffset` | ja | `dtmCreatedDate` |
| `BookedByUserId`, `BookedByName` | `Guid?`, `string` (100) | – | `intUserID`; Name nur aus der Übernahme |
| `CustomerId`, `OrderId`, `TaskId`, `PositionId` | `Guid?` | – | `intCustomerID`, `intOrderDID` (→ Position, daraus Auftrag und Etappe) |
| `IsReturn` | `bool` | ja | Rücknahme (R-L27) |
| `Origin` | 1 Maske, 2 Scanner, 3 Inventur, 9 Übernahme | ja | neu |
| `InventoryRunId` | `InventoryRunId?` | – | neu |
| `Text` | `string` (1000) | ja | `strText` (Beschreibung) |
| `OrderSync` | 0 keine, 1 offen, 2 erledigt, 3 abgelehnt | ja | neu (Nachmeldung, V S-2; A-L08). (Gesamtplan) `RentSync` entfällt: das Mietkonto bucht in derselben Speicherung über `IRentLedger` (Gesamtplan 3.3, G-W02) |
| `SyncNote` | `string` (200) | – | Regelname der Ablehnung |
| `LegacyId` | `int?` | – | `intJournalID` |

Indizes: (`tenant_id`, `item_id`, `value_date`), (`tenant_id`, `value_date`), (`position_id`),
(`booking_id`), (`order_sync`) gefiltert `= 1` ((Gesamtplan) ohne Index auf `rent_sync`), (`tenant_id`,
`legacy_id`) eindeutig. Nicht übernommen: `intPurchaseID`, `intDetailID`, `strSerialNo`, `IsPrinted`,
`dtmMoveTime` (Scanner bzw. ohne Leser in den Masken; Seriennummern mit dem Scanner-Paket, 6.6).

### 3.4 Aggregat `InventoryRun` (Inventurlauf; Tabellen `inventory_runs`, `inventory_counts`, `inventory_lines`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `InventoryRunId` | ja | neu |
| `Number` | `int` | ja, eindeutig je Mandant | «Inventar ID» `intWarehouseInventoryID`; neue aus dem Zähler (höchste + 1) |
| `Name` | `string` (200) | ja | `strInventoryName` |
| `InventoryDate` | `DateOnly` | ja | `dtmInventoryDate` (F-L20) |
| `Status` | `InventoryStatus` 1 erfasst, 2 komprimiert, 3 verbucht, 4 abgeschlossen ohne Verbuchung | ja | `intStatus`, Liste 1376 (`TM`) |
| `DepartmentId` | `Guid?` | – | `intCompDepID` |
| `CreatedByUserId` | `Guid?` | – | `intUserID` |

`InventoryCount` (Zählung = «Inventar Journal»; `inventory_counts`): `Id`, `RunId`, `LocationId?`,
`ItemId?`, `SerialNumber` (100), `Quantity` `decimal(12,2)`, `Status` (1/2/3), `LineId?`,
`CountedByUserId?`, `CountedByName`, `CountedAt`, `Origin` (1 Hand, 2 Scanner, 9 Übernahme),
`LegacyId` (`intInventoryJournalID`). Eindeutig (`run_id`, `serial_number`) gefiltert auf nicht
leere Seriennummer (`SP/SDsp_WARE_SaveWarehouseInventoryJournal.sql:268-270`).

`InventoryLine` (komprimiert = «Inventardetail»; `inventory_lines`): `Id`, `RunId`, `LocationId`,
`ItemId`, `CountedQuantity`, `Status` (2/3), `MoveKind?` (1/2 nach Verbuchung), `SystemQuantity?`
und `CorrectedQuantity?` (beim Verbuchen festgehalten, neu), `MovementId?`, `LegacyId`
(`intWarehouseInventoryDID`). Eindeutig (`run_id`, `location_id`, `item_id`). `decUpdatedQty` entfällt
(nie geschrieben, W-L13).

### 3.5 `LocationOccupancy` (Belegung durch Kundengüter; Tabelle `location_occupancies`)

Abgeleitete Zeile nach V S-4: Die Wahrheit führt künftig das Kundenlager (`tblCustRentGoods`,
eigener Entwurf); das Lager hält je Ort eine Zeile für Baum und Inhaltsliste, wie heute die
Pseudoknoten der Mapping-Prozedur (`SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:62-77`,
`:425-447` nach A16 2.5; A-L16). Felder: `Id`, `LocationId`, `CustomerId?`, `OrderId?`,
`OrderNumber?`, `ItemId?`, `Quantity` `decimal(12,2)`, `Source` (1 Übernahme, 2 Kundenlager),
`LegacyGoodsId` (`intCustGoodsID`). Index (`location_id`). (Gesamtplan) Den Inhalt schreibt nur das Kundenlager: in
derselben Speicherung wie die Güterbuchung (KE R-KL-19) und in Schritt 3 seiner Übernahme `customer-goods`;
`warehouse-occupancy` und `ReplaceLocationOccupancy` entfallen (Gesamtplan G-W04).

### 3.6 Statusmodell und Zähler

- Lagerort: aktiv oder gelöscht; Container/Liftvan zusätzlich eingelagert oder nicht.
- Bewegung: unveränderlich; nur `OrderSync` und `SyncNote` ändern sich (1 → 2 oder 3; `RentSync` entfällt, Gesamtplan).
- Inventur: 1 → 2 (Komprimieren) → 3 (Verbuchen); 2 → 2 (erneut komprimieren, F-L23); 4 nur aus
  Altdaten. Ab 3 unveränderlich ausser der Bezeichnung.
- Zähler: Tabelle `warehouse_counters` (Schlüssel `inventory-number`; (Gesamtplan) dieselbe Tabelle führt auch die
  Zähler von Mietkonto und Kundenlager, `WarehouseCounterStore`, Gesamtplan 3.3), Vergabe wie
  `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Infrastructure/Persistence/Orders/OrderNumberCounter.cs`
  mit der einen schreibenden Anweisung in `OrderNumberAllocator.cs` (gleicher Ordner).

### 3.7 Status der Auftragsposition (Wahrheit im Auftrag)

| Wert | Bedeutung | Wer setzt ihn, wann | Fundstelle |
|---|---|---|---|
| 15 | erfasst | Auftrag bei Anlage, Übernahme, Kopie | AE 3.9 |
| 20 | Rüstschein gedruckt | Auftrag: Druck «Rüstschein» mit Vermerk hebt Positionen Verkauf, Miete, Lagermiete auf 20 (nur, wenn unter 21); (Gesamtplan) ab Paket PS nur die gedruckten Materialpositionen ohne Lagermiete (MS N-01, V-01) | `BO:1489`, `:1930`, `:2045-2100`; Nachbau `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Papers/OrderPaperKind.cs:23`, `OrderPaperCommands.cs:96-118` |
| 21 | Lagerausgang gebucht | **Lager**: Auslagern auf Auftrag (Maske; Original zusätzlich Handscanner) – Position, im Nachbau auch Etappe (A-L10). Die Maske setzt fest 21 (F-L04), der Scanner nur unter 22 (`CASE WHEN intStatus < 22 THEN 21`) | `SP/usp_WARE_SaveSimpleRemoval.sql:133-142`; `SP/SDsp_WARE_SaveMoveOut.sql:684`, `:693` |
| 22 | Lieferschein gedruckt | Auftrag: Druck «Lieferschein» mit Vermerk hebt Positionen und Etappe auf 22 – im Original auch ohne Lagerbuchung; (Gesamtplan) ab Paket PS nur die gedruckten Materialpositionen (MS V-01, V-02) | `BO:813`, `:957`, `:2045-2100`; Nachbau `OrderPaperKind.cs:29` |
| 30 bis 99 | rückgemeldet, verrechnet | Rückmeldung, Rechnung | AE 3.9 |

Folgen: Die Liste «aus Auftrag übernehmen» zeigt nur Positionen mit genau 20
(`SP/usp_WARE_GetOrderTaskList.sql:63`, `SP/usp_WARE_GetWarehouseStorageInfo.sql:86`): ohne
gedruckten Rüstschein keine Auslagerung über die Maske (wie Original, Annahme). Verkauf und Miete
werden ab 21 fakturierbar (RE R-11; `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Integration/OrderInvoicingOffers.cs`
`BillingThresholds.Original`), also nach der Lagerbuchung oder nach dem Lieferscheindruck.

---

## 4. Regeln und Rechnungen

### 4.1 Lagerstruktur

| Nr. | Regel | Original |
|---|---|---|
| R-L01 | Erlaubte Kinder: Lagerhaus → Stockwerk → Gestell → Fach → Container oder Liftvan; Container → Liftvan; Liftvan nichts. Geprüft beim Anlegen, Umhängen, Einchecken – auf dem Server. | `XW:1029-1034`; nur im Client (A16 2.7) |
| R-L02 | Lagerhaus hat keinen übergeordneten Ort; Stockwerk, Gestell, Fach immer einen; Container/Liftvan dürfen «nicht im Lager» sein (ohne Ort). | nach A16 2.6 (`WM:3241-3263`) |
| R-L03 | Kein Ort unter sich selbst oder einem seiner Nachkommen. | nach A16 2.7 (`IsChildRow`) |
| R-L04 | Löschen nur ohne untergeordnete Orte, ohne Bestand und ohne Belegung; weich. | nach A16 2.6 (`WM:526-610`: Kinder einschliesslich der Bestands- und Kundenknoten) |
| R-L05 | Nicht-Administratoren sehen und bebuchen nur Lagerhäuser ihres Bereichs; neue Lagerhäuser erhalten ihren Bereich; Bereich ändern und Freigaben zuordnen darf nur der Administrator; OZL/ZFL ändert ein Nicht-Administrator nur an einem Fach ohne Kinder, Bestand und Belegung (Annahme: im Original eine Nebenwirkung von `CanDelete`). Benutzer ohne Bereich sehen alles (wie Original, Annahme). Die Listen Container/Liftvan zeigen allen alle Container und Liftvans (wie Original); den Pfad eines eingelagerten zeigt sie nur, wenn sein Lagerhaus im Sichtbereich liegt; ändern, ein- und auschecken darf ein Nicht-Administrator einen eingelagerten nur im Sichtbereich, einen nicht eingelagerten immer (Annahme). | `XW:134-243`, `:190-227` (Container ungefiltert), `WM:444-449`, `:528-534`; Bereich ohne Wert gilt als «alle» (`SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:395`, Bedingung `ISNULL(@intCompDepID, 0) <> 0`) |
| R-L06 | Freigaben nur an Fach, Container, Liftvan. Beim Anlegen eines solchen Orts entsteht eine Freigabe für den Bereich des Benutzers. | nach A16 2.6 (`WM:3167-3181`) |
| R-L07 | Einchecken: Container/Liftvan erhält einen Ort nach R-L01; Auschecken: Ort entfällt, Bestand bleibt am Container (er ist dann weder Quelle noch Ziel, R-L21). | nach A16 2.7 (`WM:901-987`) |
| R-L08 | Lagerhaus-Summen (Anzeige): Gestelle (total) = Anzahl Gestelle darunter, Fächer (total) = Anzahl Fächer, Volumen (total) = Summe der Fachvolumen. «Verfügbar» und «Belegt» entfallen. | Spalten ohne Schreiber (A16 2.10); Berechnung neu (A-L07) |
| R-L09 | Bezeichnung im Baum: Fach mit « (OZL)» oder « (ZFL)», nur ein Zusatz, OZL hat Vorrang; Container und Liftvan mit ihrer Nummer; Bestand «Artikelbezeichnung (V)» bei Verkauf (Gruppenart 1), «(M)» bei Miete (3); je Ebene nach Bezeichnung sortiert. | `SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:148-180`, `:153-155`, `:357` |
| R-L10 | Pfad in Auswahllisten: Bezeichnungen mit «/» verbunden; Fach mit «; (OZL)» bzw. «; (ZFL)»; Quellen zusätzlich « (Menge)». | A08 2.1 (`SP/usp_WARE_GetWarehouseMappingPath.sql:127-130`); `SP/usp_WARE_GetWarehouseMappingParentElement.sql` |
| R-L11 | Inhaltsliste: Kinder des gewählten Orts (Orte, Bestände, Belegungen) mit Name, Menge (Bestand; Belegung: offene Menge), Auftrag und Kunde (Belegung; ein belegter Ort zeigt die Aufträge und Kunden seiner Güter mit Komma verbunden), «LD Cre.-Datum» (nur Bestand). Eine Belegung heisst nach dem Kunden. | `XW:1158-1162`; `SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:94-117`, `:182-202`, `:425-447` |

### 4.2 Buchen (Reiter «Artikel-Lagerung»)

| Nr. | Regel | Original |
|---|---|---|
| R-L20 | Pflicht je Zeile: Artikel, Menge > 0, Beschreibung; Einlagern Ziel; Auslagern Quelle; Umlagern Quelle und Ziel, verschieden. Gebucht wird nur, wenn alle Zeilen gültig sind; Fehler je Zeile. | `WM:1132-1222` (Client, Umlagern lückenhaft, A16 2.9); stille Abbrüche F-L03 |
| R-L21 | Quelle und Ziel: Fach, Container oder Liftvan, eingelagert, nicht gelöscht, im Sichtbereich (R-L05). Quelle zusätzlich mit Bestand des Artikels. | `XW:267-268` (Typ 4 bis 6); `SP/usp_WARE_GetWarehouseMappingParentElement.sql` |
| R-L22 | Auslagern und Umlagern höchstens den Bestand an der Quelle; mehr wird abgelehnt (mit vorhandener Menge in der Meldung). | Original kürzt still (F-L02) |
| R-L23 | Einlagern: Bestand am Ziel + Menge, neue Bestandszeile mit «Bestand seit» = jetzt; Auslagern: − Menge, Zeile bei 0 entfernt. | `SP/usp_WARE_SaveSimpleStorage.sql:209-272`; `SP/usp_WARE_SaveSimpleRemoval.sql:256-272` (F-L05) |
| R-L24 | Umlagern: Quelle − Menge, Ziel + Menge, eine Bewegung Art 3 mit beiden Orten; Valuta = Buchungstag; ohne Auftrag. | `SP/usp_WARE_SaveMoveItem.sql:104-162` (A-L05) |
| R-L25 | Beschreibung vorbelegt «‹Reiter›: ‹Datum Zeit›, ‹Benutzer›», änderbar. | `WM:179` |
| R-L26 | Valutadatum: Vorgabe heute, eines je Buchung, für Einlagern und Auslagern (Feld in der Maske statt Dialog). | `BL:109-126`, `:225-240` (W-L10) |
| R-L27 | **Auslagern auf Auftrag** («aus Auftrag übernehmen»): Etappen nicht gelöscht, keine Rücknahme-Etappe, Dispositionsbereich = Bereich des Benutzers, mit mindestens einer Position Status 20 der Gruppenart 1 oder 3 ohne Lagermiete; nach Auftragsnummer. Spalte «Kunde» = Name des Kunden (Original: Name, Vorname, Strasse, PLZ, Ort der Auftragsadresse, `:44`; Annahme). Je solche Position eine Zeile: Artikel, Menge = bestellte Menge, Bestellung «Auftragsnummer-M‹Etappe›», Quelle = Vorschlag R-L32. | `SP/usp_WARE_GetOrderTaskList.sql:51`, `:53`, `:56-64`; `SP/usp_WARE_GetWarehouseStorageInfo.sql:46-90` |
| R-L28 | Wirkung der Auslagerung auf Auftrag: Bestand − Menge; Position: gelieferte Menge + Menge, Status auf 21 **angehoben** (nie gesenkt), Etappe auf 21 angehoben; Gruppenart 3 ohne Lagermiete und 9 (Hilfsmaterial): «Lieferung» ins Mietkonto ((Gesamtplan) über `IRentLedger` in derselben Speicherung; lehnt das Mietkonto ab, wird die ganze Buchung abgelehnt). Positionen ab Status 35 (verrechnet) werden abgelehnt. | `SP/usp_WARE_SaveSimpleRemoval.sql:133-142` (fest 21, F-L04), `:148-248`; Etappe wie `SP/SDsp_WARE_SaveMoveOut.sql:693` (A-L10) |
| R-L29 | Mehrere Zeilen derselben Position und desselben Artikels (aus mehreren Quellen) werden auf der Position summiert; keine neue Position. | Original legt je weitere Zeile eine Position an (`BL:269-358`; F-L11 bis F-L13) |
| R-L30 | Ersatzartikel (Zeile mit anderem Artikel als die Position): gleiche Art der Position verlangt. Hat die Position noch keine Lieferung, ersetzt der Auftrag ihren Artikel (Momentaufnahme neu, Preis bleibt); sonst entsteht eine neue Position als Kopie mit Ersatzartikel, Menge der Zeile, Faktor der Quelle, Preis nach AE R-27, Status 21. | `SP/usp_WARE_SaveSimpleRemoval.sql:134` (Artikel überschrieben); `SP/usp_WARE_SaveNewOrderDetail.sql:77-145`; Annahme (A-L11) |
| R-L31 | **Einlagern mit Auftrag = Rücknahme** (Dialog «Artikel einlagern», Auftr.-Nr. und Arbeitsschrittnr.): Ist die Etappe eine Rücknahme-Etappe (`OrderTask.IsReturn`), schlägt das Lager die beim Kunden offenen Mietartikel des ganzen Auftrags (Mietkonto) und die gelieferten Verkaufsartikel des Auftrags vor; sonst die Positionen der Etappe mit Status über 15 und gelieferter Menge > 0 (Miete: offene Menge laut Mietkonto, Verkauf: gelieferte Menge). Mietartikel mit Seriennummern stehen nicht zur Wahl (Scanner). Ohne Mietkonto: Miete mit der gelieferten Menge der Position. | `SP/usp_WARE_GetWarehouseMoveInStorageInfo.sql:68`, `:90-116`, `:118-224` |
| R-L32 | Vorschlag eines Orts (Quelle beim Auslagern, Ziel bei der Rücknahme): Fach, Container oder Liftvan mit Freigabe für den Bereich des Benutzers und Bestand des Artikels; der mit der grössten Menge, bei Gleichstand der Pfad alphabetisch; sonst leer. | `TOP 1` ohne Sortierung (`SP/usp_WARE_GetWarehouseStorageInfo.sql:63`; F-L29) |
| R-L33 | Wirkung der Rücknahme: Bestand + Menge; Bewegung mit `IsReturn`. Eine Menge je Zeile gilt für Bestand und Rücknahme (im Original überschreibt «Menge (Rücknahme)», wenn ≠ 0, die «Menge» für Bestand, Journal und Mietkonto; auf einer Rücknahme-Etappe zählt fürs Mietkonto nur sie, F-L06). Verkauf (1): gelieferte Menge der Verkaufspositionen des Auftrags mit diesem Artikel mindern, nach Etappennummer, je höchstens bis 0; Positionen ab 35 werden übersprungen; ein Rest ergibt einen Hinweis («bereits verrechnet oder nicht geliefert»). Miete (3 ohne Lagermiete) und Hilfsmaterial (9): Rücknahme ins Mietkonto (`IRentLedger`, Gesamtplan), die gelieferte Menge der Position bleibt. (Gesamtplan G-W11) Eine Korrekturbuchung mit negativer Menge gibt es im Nachbau nicht (R-L20 verlangt Menge > 0; das Original korrigiert damit auch die gelieferte Menge des Verkaufs, `:556`, `:577-603`); berichtigt wird im Mietkonto mit «Buchung» (ME R-07, R-08). | `SP/usp_WARE_SaveSimpleStorage.sql:103`, `:230`, `:256`, `:298-326`, `:332-527`, `:544-642`, `:666` (F-L06, F-L08, F-L09) |
| R-L34 | Schalter «Mietartikel Rücknahme» (nur Einlagern): kennzeichnet alle Zeilen als Rücknahme; Zeilen aus «Artikel einlagern» sind immer Rücknahmen. Eine Rücknahme ohne Auftrag ändert nur Bestand und Journal. Entfernte Zeilen («Einträge entfernen») werden nie übermittelt (F-L33). | `XW:1269`, `:362`, `:603`; `WM:1032`, `:3761-3777`; `SP/usp_WARE_SaveSimpleStorage.sql:174-182` (F-L07) |
| R-L35 | Wiederholte Übermittlung derselben Buchung (`BookingId`) ändert nichts und meldet das erste Ergebnis. | neu (V S-3) |
| R-L36 | Gleichzeitige Buchungen auf dieselbe Bestandszeile: Versionsmarke; bei Konflikt einmal neu lesen und prüfen, sonst Meldung «Bestand wurde gleichzeitig geändert». | neu |

### 4.3 Inventur

| Nr. | Regel | Original |
|---|---|---|
| R-L40 | Neu: Bezeichnung Pflicht; Bereich = Bereich des Benutzers; Datum = heute; Status 1. | `SP/usp_WARE_INV_NewUpdWarehouseInventory.sql:36-49` (Status 0, Datum leer: F-L20) |
| R-L41 | Zählungen: vom Scanner (6.6) oder neu von Hand (Ort, Artikel, Menge, optional Seriennummer), solange Status unter 3. Eine Seriennummer zählt je Lauf einmal. Zählungen mit Status 1 lassen sich löschen. | `SP/SDsp_WARE_SaveWarehouseInventoryJournal.sql:244-270`; Hand neu (A-L12) |
| R-L42 | Komprimieren: Zählungen im Status 1 je Ort und Artikel summiert in eine Inventurzeile (Status 2; eine bestehende Zeile desselben Orts und Artikels wird erhöht), Zählungen → 2, Lauf → 2. Möglich, solange Zählungen im Status 1 bestehen und der Lauf nicht verbucht ist. | `SP/usp_WARE_INV_CompressWarehouseInventoryDetail.sql:38-112`; nur einmal (`XI:148-151`, F-L23) |
| R-L43 | Vergleich: je Inventurzeile «Menge Inventar» (gezählt), «Menge an Lager» (heutiger Bestand an diesem Ort), «effektive Lagermenge (Korrektur)» (leer = keine Korrektur), Lagerort; dazu jeder Bestand an einem gezählten Ort ohne Zählung (gezählt 0, gekennzeichnet «nicht gezählt»). Nur Lagerhäuser des Bereichs des Laufs. | `SP/usp_WARE_INV_InitWarehouseInventoryCompareDetail.sql:26-31`, `:35-48`, `:81-84` (F-L18) |
| R-L44 | Verbuchen (Status 2): jede Zeile mit gesetzter Korrektur ≠ «Menge an Lager» bucht die Differenz ein («Korrektur Einlagerung nach Inventur») oder aus («Korrektur Auslagerung nach Inventur»), Valuta = Datum der Inventur, Bewegung mit Bezug auf den Lauf; Zeile → 3 mit Bewegungsart, festgehaltenem System- und Korrekturwert; ihre Zählungen → 3; Lauf → 3. Korrektur 0 ist zulässig. Ohne gesetzte Korrektur nichts zu verbuchen (Meldung). | `SP/usp_WARE_INV_SaveWarehouseInventoryCompareDetail.sql:85-129` (F-L19, F-L24) |
| R-L45 | «Bezeichnung ändern» jederzeit. | `XI:101-108` |
| R-L46 | Suchen: Bereich (Nicht-Administrator: eigener, fest), Bezeichnung (enthält), Datum (gleicher Tag), Status; nach Bezeichnung sortiert; ohne Bereich (Administrator) alle. | `XI:5`, `:50-62`; `SP/usp_WARE_INV_GetWarehouseInventory.sql` (F-L21) |

### 4.4 Rechnungen

| Nr. | Formel | Original |
|---|---|---|
| R-L50 | Bestand am Stichtag S je Artikel (und Ort): heutiger Bestand − Σ Einlagerungen mit Valuta > S + Σ Auslagerungen mit Valuta > S; Umlagerungen je Ort (−Quelle +Ziel), im Gesamtbestand neutral. Stand am Ende des Tages S (Original: Bewegungen vor S, also Beginn des Tages; Annahme). Liste «Artikel Lagerbestand»: aktive Artikel der Gruppenarten 1 und 3; ohne Stichtag heutiger Bestand und Summe des Journals nebeneinander (Abgleich, wie Original). Die feste Grenze «Artikelnummer < 4000» des Originals wird Einstellung `ItemStockNumberBelow` (Vorgabe «4000», leer = alle; Annahme). | Original ohne Stichtag: Bestand und Journalsumme der Arten 1/2 (`SP/usp_RPLL_1514_GetItemOnStock.sql:64-65`); mit Stichtag nur das Journal vor S, ohne Filter der Art (`:85`, F-L34); Nummerngrenze als Textvergleich (`:73`, `:93`); A-L09 |
| R-L51 | Verfügbar im Bereich B = Σ Bestand an Orten mit Freigabe für B. | `FN/udf_ITEM_GetItemStockQty.sql` |
| R-L52 | Kontoblatt eines Artikels im Zeitraum [V, B]: Anfangsbestand = Bestand am Stichtag V − 1 Tag (R-L50), danach die Bewegungen des Zeitraums mit laufendem Saldo. | `SP/usp_RPLL_1514_GetItemAccountBalanceSheet.sql` (Aufbau nicht im Einzelnen gelesen, Annahme) |
| R-L53 | Mietartikel- bzw. Verkaufsartikelbestellungen im Zeitraum je Bereich des Auftrags: Positionen der Gruppenart 3 ohne Lagermiete bzw. 1 mit Etappendatum im Zeitraum; Summe je Artikel und Einzelzeilen (Auftrag, Kunde, Etappe, Artikel, Menge). | `SP/usp_WARE_LL_InitRentItemsPerDay.sql` (gelesen), `…InitSalesItemsPerPeriod.sql` (Kopf) |

Mengen sind `decimal` mit zwei Stellen wie im Original (`decimal(10,2)`); kein Geld im Lager (der Preis
einer neuen Position entsteht im Auftrag, R-L30).

### 4.5 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-L01 | Umlagern ohne Bestand an der Quelle erzeugt Bestand am Ziel: die Auslagerung bucht ohne Bestandszeile nichts, die Einlagerung trotzdem. | `SP/usp_WARE_SaveMoveItem.sql:86-109`; `SP/usp_WARE_SaveSimpleRemoval.sql:101` | abgelehnt (R-L21) |
| F-L02 | Überbuchung wird still auf den Bestand gekürzt. | `SP/usp_WARE_SaveSimpleRemoval.sql:103-108`; `…SaveMoveItem.sql:94-99` | abgelehnt (R-L22) |
| F-L03 | Ohne Ziel, mit Menge 0 oder ohne Bestandszeile wird ohne Meldung nichts gebucht. | `SP/usp_WARE_SaveSimpleStorage.sql:89-94`, `:107-110`; `…Removal.sql:77-80`, `:101` | Fehler je Zeile (R-L20) |
| F-L04 | Auslagern setzt den Positionsstatus fest auf 21, auch über einem höheren (verrechneten) Status. | `SP/usp_WARE_SaveSimpleRemoval.sql:138` | anheben; ab 35 abgelehnt (R-L28) |
| F-L05 | Ein Bestand unter 1 gilt als leer (Zeile und Baumknoten gelöscht). | `SP/usp_WARE_SaveSimpleRemoval.sql:258` | nur bei 0 (R-L23) |
| F-L06 | Rücknahme auf eine Rücknahme-Etappe: fürs Mietkonto zählt nur «Menge (Rücknahme)» (`:170`). Die Spalte erscheint erst nach «aus Auftrag übernehmen» und ist mit 0 vorbelegt; wer nur «Menge» ausfüllt, erhöht den Bestand, das Mietkonto wird aber nicht abgebucht (Schleife mit Menge 0, keine Journalzeile `:488`). | `SP/usp_WARE_SaveSimpleStorage.sql:164-172`, `:419-485`; `WM:2686-2694`; `SP/usp_WARE_GetWarehouseMoveInStorageInfo.sql:180`, `:211` | eine Menge je Zeile für Bestand und Rücknahme (R-L33) |
| F-L07 | Einlagern einer Zeile mit Auftragsposition ohne «Mietartikel Rücknahme» und ohne «Menge (Rücknahme)» bucht nichts. | `SP/usp_WARE_SaveSimpleStorage.sql:179-182` | Zeilen mit Auftrag sind Rücknahmen (R-L34) |
| F-L08 | Rücknahme setzt die gelieferte Menge bei 0 auf die Rücknahmemenge; Verkauf wird zweimal gemindert; die Schleife liest die gelieferte Menge der falschen Position (`@intOrderDID` statt `@intOrderDID1`). | `SP/usp_WARE_SaveSimpleStorage.sql:298-309`, `:544-642`, `:566`, `:574` | einmal, nach Etappe, nicht unter 0 (R-L33) |
| F-L09 | Die Artikelzähler `decQtyAtCustomer` und `decQtyTotal` werden bei der Rücknahme um die neue gelieferte Menge statt um die Rücknahmemenge geändert. | `SP/usp_WARE_SaveSimpleStorage.sql:311-325` | keine gespeicherten Zähler; berechnet (W-L08) |
| F-L10 | Der Auftragsbezug der Einlagerung wird aus dem Text «Bestellung» zurückgelesen und überschreibt den übergebenen Auftrag. | `SP/usp_WARE_SaveSimpleStorage.sql:97-100`, `:142-155` | Ids (R-L31) |
| F-L11 | Aufteilung einer Position: neue Position ohne Faktor (Betrag 0 bei Miete und Dienstleistung), Preis an der Liste statt an der Periode, Fremdwährung Preis × ganzzahliger Kurs aus der «oder»-Periode. | `SP/usp_WARE_SaveNewOrderDetail.sql:48`, `:64`, `:85-90`, `:121-139`; Reg. A-005, A-048 | keine Aufteilung bei gleichem Artikel (R-L29); Ersatz mit Preisfindung (R-L30) |
| F-L12 | Die Aufteilung läuft auf einer eigenen Verbindung ausserhalb der Transaktion der Buchung; scheitert die Buchung, bleiben die neuen Positionen. | `BL:306-358` | ein Vorgang (R-L20) |
| F-L13 | Die Aufteilung vergleicht auch Zeilen ohne Auftrag (Position 0) und legt für sie Positionen an. | `BL:269-304` | entfällt |
| F-L14 | Umlagern sucht den Kunden mit der Positions-Id als Auftrags-Id. | `SP/usp_WARE_SaveMoveItem.sql:123` | entfällt (ohne Auftrag) |
| F-L15 | Fehler der Umlagerung mit Schweregrad 10: der Client erkennt ihn nicht. | `SP/usp_WARE_SaveMoveItem.sql:178` | Fehler |
| F-L16 | Das Journal führt Lager/Stockwerk/Regal/Fach nur für Fächer; Buchungen auf Container und Liftvans stehen ohne Ort im Journal. | `SP/usp_WARE_SaveSimpleStorage.sql:646-649`; Ziel Typ 4 bis 6 `XW:267-268` | Ort und Pfad für jeden Ort (3.3) |
| F-L17 | «Neuordnen» per Doppelklick hängt auch Bestands- und Kundenknoten um, ohne Journal; fremde Lager werfen eine Ausnahme. | nach A16 2.8 | nur Orte; Bestand nur durch Umlagern |
| F-L18 | Inventurvergleich: die äussere Verknüpfung wird durch die Bedingungen zur inneren – Bestand ohne Zählung und Zählung ohne Bestand fehlen; nur Orte genau unter Lager/Stockwerk/Regal/Fach (ohne Container, Liftvan); der Bereich kommt aus der ersten Inventurzeile. | `SP/usp_WARE_INV_InitWarehouseInventoryCompareDetail.sql:26-48`, `:81-84` | R-L43 |
| F-L19 | Eine Korrektur auf 0 ist nicht möglich. | `SP/usp_WARE_INV_SaveWarehouseInventoryCompareDetail.sql:85` | leer = keine, 0 zulässig (R-L44) |
| F-L20 | Neue Inventur aus der Maske: Status 0 (nicht in Liste 1376) und Datum 1.1.1900. | `SP/usp_WARE_INV_NewUpdWarehouseInventory.sql:42-43` | Status 1, heute (R-L40) |
| F-L21 | Suche ohne Bereich (Administrator, «alle») findet nichts: Vergleich `intCompDepID = NULL` (die Prozedur erwartet −1 für «alle»). Die Bezeichnung wird in den SQL-Text eingesetzt; ein Hochkomma bricht die Suche. | `XI:57`; `SP/usp_WARE_INV_GetWarehouseInventory.sql:39-40`, `:70`, `:79` | R-L46; Abfrage mit Parametern |
| F-L22 | Inventur: «Aktualisieren» ruft einen nicht definierten Befehl, «Drucken» hat keine Aktion. | `XI:27-43`, `:350` | Aktualisieren lädt den Lauf neu; Drucken entfällt |
| F-L23 | Komprimieren geht nur einmal; spätere Zählungen bleiben unverbucht. | `XI:148-151` | wiederholbar (R-L42) |
| F-L24 | Verbuchen setzt den Lauf schon nach der ersten Zeile auf 3; die Korrektur ist an keinen Bereich und kein Valuta gebunden. | `SP/usp_WARE_INV_SaveWarehouseInventoryCompareDetail.sql:104-129` | ein Vorgang, Valuta = Inventurdatum (R-L44) |
| F-L25 | Liftvans heissen in Quell- und Zähllisten leer (`intType = 0` statt 2). | `SP/usp_WARE_GetWarehouseMappingParentElement.sql:117`; `SP/SDsp_WARE_SaveWarehouseInventoryJournal.sql:228` | richtig |
| F-L26 | «Speichern vor dem Wechsel in die Artikel-Lagerung» wird aufgebaut, aber nicht ausgeführt. | nach A16 2.9 (`WM:991-995`) | jede Änderung sofort gespeichert (A-L04) |
| F-L27 | «Lagerfach Etiketten» ruft eine Prozedur, die es nur in der WMS-Datenbank gibt. | A08 3.6 | aus eigenen Daten (A-L14) |
| F-L28 | Ein neues Lagerhaus eines Nicht-Administrators: Bereich gesperrt und nach dem Leeren des Dialogs ohne Wert – vermutlich ein Lager ohne Bereich (Annahme). | `WM:444-449`; Dialogfeld `XW:748` | Bereich des Benutzers (R-L05) |
| F-L29 | Vorschlag des Orts per `TOP 1` ohne Sortierung (zufällig). | `SP/usp_WARE_GetWarehouseStorageInfo.sql:63`; `…MoveInStorageInfo.sql:82-92`, `:167-177` | R-L32 |
| F-L30 | Suchdialog der Inventur: «Zurücksetzen» setzt Felder zurück, die es im Dialog nicht gibt (Sparte, Auftrag, Dossier, Kunde, Artikel, Saldostatus); die echten Felder bleiben. Das Datum wird ohne Prüfung des Häkchens übergeben (vermutlich wird dann immer nach einem Tag gesucht; nicht belegt). | `XI:47`, `XI:60`, `:227` | «Zurücksetzen» leert die Felder; Datum nur mit Häkchen |
| F-L31 | Reiter «Inventar Journal»: die Spalte «Serien-Nr.» liest `intSerialNo`, die Prozedur liefert `strSerialNo`; die Spalte bleibt leer. | `XI:456`; `SP/usp_WARE_INV_GetWarehouseInventoryJournal.sql:33` | Seriennummer angezeigt |
| F-L32 | «Bezeichnung ändern» speichert ohne Prüfung des Dialogergebnisses (anders als «Neu»); «Abbrechen» speichert vermutlich die Eingabe. | `XI:101-108` gegenüber `:110-127` (`validate`) | Abbrechen ändert nichts |
| F-L33 | «Einträge entfernen»: als gelöscht markierte Zeilen gehen mit Beschreibung «D» an die Prozedur; beim Auslagern löscht diese dann die Auftragsposition (weich) statt zu buchen, beim Einlagern bucht sie die Zeile. Vermutet; ob gelöschte Zeilen ankommen, hängt vom Zeilenzustand ab (neu angelegte verschwinden ganz). | `BL:93-101`, `:209-217`; `WM:2539-2559`; `SP/usp_WARE_SaveSimpleRemoval.sql:121-131` | entfernte Zeilen werden nie übermittelt; Positionen löscht nur der Auftrag (R-L34) |
| F-L34 | «Artikel Lagerbestand» mit Stichtag: das Journal wird ohne Filter der Art summiert; Umlagerungen zählen als Abgang. | `SP/usp_RPLL_1514_GetItemOnStock.sql:85` (ohne Stichtag `:65` mit `intMoveType IN (1,2)`) | R-L50 |

Jede Berichtigung wird mit einem Test belegt (wie RE 4.17).

### 4.6 Reine, getestete Funktionen (Paket L1, `…Warehouse.Domain/Rules/`)

`LocationRules` (R-L01 bis R-L04, R-L09, R-L10), `BookingLineRules` (R-L20 bis R-L22),
`IssueConsolidation` (R-L29, R-L30), `SalesReturnAllocation` (R-L33), `SourceSuggestion` (R-L32),
`StockAtDate` (R-L50, R-L52), `InventoryComparison` und `InventoryCorrection` (R-L43, R-L44),
`BookingDescription` (R-L25), `LocationTotals` (R-L08), dazu der Baum `LocationTree` (R-L03, R-L05,
R-L10; `…Domain/Locations/`). Signaturen 8.3.

---

## 5. Abläufe und Aktionen

| Aktion | Vorbedingung | Wirkung | Nebenwirkungen |
|---|---|---|---|
| Neu (Lagerhaus, Stockwerk, Gestell, Fach, Container, Palettenplatz/Liftvan) | `warehouse.stock.edit`; gewählter Knoten erlaubt die Art (R-L01); Container/Liftvan auch ohne Knoten («nicht im Lager») | Eigenschaften-Dialog; OK legt an (eine Klammer: Ort, bei 4–6 Freigabe R-L06); Abbrechen legt nichts an | – |
| Eigenschaften | Ort gewählt (Knoten oder Container-/Liftvan-Liste); Bestand und Belegung haben keine | Dialog je Art (2.1); OK speichert mit Versionsmarke | – |
| Umbenennen (F2 oder Kontextmenü, im Original Bearbeiten im Baum) | `…edit` | Name bzw. Nummer | – |
| Umhängen (Ziehen im Baum/Inhaltsliste) und «Verschieben nach…» (ersetzt «Neuordnen») | `…edit`; R-L01 bis R-L03; Ziel im Sichtbereich | neuer übergeordneter Ort | Pfade späterer Bewegungen folgen; bestehende Bewegungen behalten ihre Momentaufnahme |
| Einchecken / Auschecken (Ziehen aus der Container-/Liftvan-Liste in den Baum bzw. zurück; Knopf «Einchecken…», «Auschecken») | Art 5/6 | R-L07 | – |
| Bereiche zuordnen | Administrator; Art 4–6 | ersetzt die Freigaben | Vorschläge R-L32 |
| Löschen | `warehouse.stock.delete`; R-L04 | weich | – |
| Artikel einlagern / auslagern / umlagern («Aktion» mit dem Titel des Unterreiters) | `…edit`; R-L20 bis R-L36 | eine Buchung (`BookStock`): Bestände, Bewegungen; Auftrag als Nachmeldung (6.1), Mietkonto in derselben Speicherung (Gesamtplan) | Auftrag: gelieferte Menge, Status 21, ggf. Ersatzposition; Mietkonto: Lieferung/Rücknahme |
| «aus Auftrag übernehmen» (Auslagern) / «Artikel einlagern» (Einlagern) | Bereich des Benutzers | füllt die Erfassung (R-L27, R-L31) | – |
| «Einzelner Artikel hinzufügen», «Zurücksetzen», «Einträge entfernen» | – | Zeile anlegen, Erfassung leeren, markierte Zeilen entfernen (nur Oberfläche) | – |
| Bestand in die Erfassung übernehmen (Ziehen eines Bestandsknotens auf die Erfassung oder Kontextmenü) | Unterreiter auslagern/umlagern | Zeile mit Artikel, Quelle = Ort, Menge = Bestand (wie `WM` nach A16 2.9) | – |
| Ziel für markierte Zeilen setzen (Ziehen eines Orts Art 4–6 auf «Ziel» oder Kontextmenü «Als Ziel setzen») | Unterreiter einlagern/umlagern; Ort im Sichtbereich | Ziel aller markierten Zeilen (wie `WM` nach A16 2.9, `:3614-3672`) | – |
| Menge einer Zeile ändern | Zeile der Liste | Menge direkt in der Liste (wie `XW:1307`) | Prüfung R-L20 neu |
| Drucken | `warehouse.stock.view` | Liste wählen, Filter, PDF (6 Listen, 2.1); neu: Buchungsbeleg einer Buchung | – |
| Abgleich (`SyncWarehouseMovements`) | Hintergrunddienst alle 15 Minuten (`IBackgroundRunner`), Administrator von Hand | sendet Bewegungen mit `OrderSync` = 1 erneut ((Gesamtplan) ohne `RentSync`) | Bericht ohne Inhalte |
| Inventur: Neu, Bezeichnung ändern, Zählung erfassen/löschen, Komprimieren, Verbuchen, Suchen, Aktualisieren (lädt den Lauf neu) | `warehouse.inventory.view/edit` | R-L40 bis R-L46 | Verbuchen erzeugt Bewegungen (Origin 3) |

**Ablauf einer Buchung über Modulgrenzen** (V 1.2, S-1/S-2; (Gesamtplan 3.3) das Mietkonto liegt im selben Modul):
(a) prüfen und lesen – Orte, Bestände, Positionen über P-L1 `GetPositionsAsync`, offene Mietmengen über
`IRentLedger.ListOpenAsync`; (b) eigene Änderungen – Bestände, Bewegungen mit `OrderSync = 1` (bei Auftrag) und
die Mietkonto-Bewegungen über `IRentLedger.RecordAsync` (ohne eigenes Speichern, dieselbe Klammer; eine Ablehnung
bricht die Buchung ab); (c) letzter Schritt, Nachmeldung – P-L1 `RecordDeliveriesAsync`; das Ergebnis setzt
`OrderSync` auf 2 oder 3. Scheitert (c), gilt die
Buchung (der physische Vorgang ist geschehen); der Abgleich holt sie nach. Der Auftrag lehnt eine
Nachmeldung nur ab, wenn die Position inzwischen verrechnet oder gelöscht ist (3 mit Regelname;
Anzeige in der Buchungsmeldung und in der Abgleichsliste).

---

## 6. Schnittstellen

### 6.1 Ports des Lagers (`…Warehouse.Application/Common/Ports/`, Muster `_auftrag-bau.md`)

(Gesamtplan 3.1, 3.2) Verbindlich ist die Liste im Gesamtplan: P-L1 und P-L5 bleiben wie unten; P-L2 entfällt
(modulinterner Vertrag `IRentLedger` des Mietkontos, ohne Ersatz-Umsetzung, ohne `RentSync`); P-L3 und P-L4 gehen
in die modulweiten Ports `IWarehouseNames` und `IWarehouseItemCatalog` auf (andere Datensätze, Gesamtplan 3.1);
neu ist `IWarehousePrintLayoutSource` für den Kopf der Drucklisten (6.2 nannte `GetEffectivePrintLayout` ohne Port).

Jeder Port trägt zuerst `bool IsAvailable { get; }`, `CancellationToken` immer zuletzt (unten
weggelassen), eine Datei je Port mit Datensätzen und `Unavailable…`.

| Nr. | Port (Datei, Paket) | Anbieter | Methoden | Adapter ruft | Ersatz-Umsetzung |
|---|---|---|---|---|---|
| P-L1 | `IWarehouseOrderGateway` (`WarehouseOrderGateway.cs`, L1; Adapter L3) | Auftrag | `ListIssueTasksAsync(Guid? schedulingDepartmentId, string? search, int page, int pageSize) : Task<Result<PagedResult<WarehouseIssueTask>>>` · `ListIssuePositionsAsync(Guid taskId) : Task<Result<IReadOnlyList<WarehousePosition>>>` · `FindTaskAsync(int orderNumber, int taskNumber) : Task<WarehouseTaskRef?>` · `ListReturnPositionsAsync(Guid taskId) : Task<Result<IReadOnlyList<WarehousePosition>>>` · `GetPositionsAsync(IReadOnlyCollection<Guid> positionIds) : Task<IReadOnlyList<WarehousePosition>>` · `RecordDeliveriesAsync(IReadOnlyList<WarehouseDelivery> deliveries) : Task<Result<IReadOnlyList<WarehouseDeliveryResult>>>` | `H/src/Helios.Api/Integration/Warehouse/Orders/WarehouseOrderGatewayAdapter.cs`: Angebote 6.4 (über 200 Ids aufgeteilt) | Listen leer, `null`; `RecordDeliveriesAsync`: Fehler `integration.warehouse_order_gateway.unavailable`. Folge: nur freie Buchungen; «aus Auftrag übernehmen» und «Artikel einlagern» ausgeblendet (`GetWarehouseCapabilities.Orders = false`) |
| P-L2 | `IWarehouseRentLedger` (`WarehouseRentLedger.cs`, L1; kein Adapter) | Mietkonto (nicht gebaut) | `GetOpenQuantitiesAsync(Guid orderId) : Task<IReadOnlyList<OpenRentQuantity>>` · `RecordAsync(IReadOnlyList<RentLedgerEntry> entries) : Task<Result<IReadOnlyList<Guid>>>` (Ids der übernommenen Bewegungen; wiederholbar über `MovementId`) | – (mit dem Mietkonto) | leer; `RecordAsync`: `Result.Ok([])` – die Bewegungen bleiben `RentSync = 1` und werden nachgeholt, sobald der Adapter besteht (A-L15); `GetWarehouseCapabilities.RentAccount = false` |
| P-L3 | `IWarehouseNames` (`WarehouseNames.cs`, L1) | Kunde, Dossier, Systemverwaltung | `GetCustomersAsync(ids) : Task<IReadOnlyList<WarehouseCustomer>>` · `GetDossiersAsync(ids) : Task<IReadOnlyList<WarehouseDossier>>` · `GetUserAsync(Guid userId) : Task<WarehouseUser?>` · `GetUsersAsync(ids)` · `GetDepartmentsAsync() : Task<IReadOnlyList<WarehouseDepartment>>` | `…/Integration/Warehouse/Core/WarehouseNamesAdapter.cs`: `ListCustomerOptionsByIds`, `GetDossierSummaries`, `GetUserOption`, `ListUserOptionsByIds`, `ListDepartmentOptions(IncludeDeleted: true)` | leer, `null`. Folge: Namen leer; Bereich des Benutzers unbekannt → nur das Recht entscheidet (wie Disposition, `BoardSupport.cs:146-149`) |
| P-L4 | `IWarehouseItemCatalog` (`WarehouseItemCatalog.cs`, L1) | Artikel | `GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language) : Task<IReadOnlyList<WarehouseItem>>` | `…/Core/WarehouseItemCatalogAdapter.cs`: `ListItemOptionsByIds` | leer; Buchen lehnt Artikel ab («Artikel nicht verfügbar») |
| P-L5 | `IWarehouseDemandSource` (`WarehouseDemandSource.cs`, L1; Adapter L6) | Auftrag | `ListDemandAsync(DateOnly from, DateOnly to, Guid departmentId, int groupTypeNumber) : Task<Result<IReadOnlyList<WarehouseDemandRow>>>` | `…/Integration/Warehouse/Printing/WarehouseDemandSourceAdapter.cs`: `ListWarehouseDemand` | Fehler `integration.warehouse_demand_source.unavailable`; die zwei Bestelllisten sind gesperrt |

Datensätze (in der Datei des Ports; nur Ids, Zahlen, Texte):

```csharp
public sealed record WarehouseIssueTask(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, DateOnly DateFrom,
    Guid? DossierId, Guid? CustomerId, int OpenPositionCount);
public sealed record WarehouseTaskRef(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, bool IsReturn,
    Guid? CustomerId, Guid DepartmentId, bool IsDeleted);
public sealed record WarehousePosition(Guid PositionId, Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, bool TaskIsReturn,
    Guid ItemId, int GroupTypeNumber, bool IsWarehouseRent, decimal Quantity, decimal DeliveredQuantity, int Status,
    Guid? CustomerId, bool IsDeleted);
public sealed record WarehouseDelivery(Guid MovementId, Guid PositionId, decimal QuantityDelta, Guid? SubstituteItemId);
public sealed record WarehouseDeliveryResult(Guid MovementId, Guid PositionId, bool Applied, string? Rule);   // PositionId: bei Ersatz die neue Position
public sealed record OpenRentQuantity(Guid OrderId, Guid ItemId, Guid? PositionId, decimal Quantity);
public sealed record RentLedgerEntry(Guid MovementId, Guid OrderId, Guid? TaskId, Guid? PositionId, Guid ItemId, Guid? CustomerId,
    decimal Quantity, bool IsReturn, DateOnly ValueDate);   // Quantity < 0 nur bei IsReturn: Korrekturbuchung
public sealed record WarehouseCustomer(Guid Id, int Number, string Name);
public sealed record WarehouseDossier(Guid Id, long? Number);
public sealed record WarehouseUser(Guid Id, string Name, Guid? DepartmentId);
public sealed record WarehouseDepartment(Guid Id, int Number, string Name, bool IsDeleted);
public sealed record WarehouseItem(Guid Id, string Number, string Name, int GroupTypeNumber, bool IsWarehouseRent,
    Guid? GroupId, Guid? CategoryId, bool HasSerialNumbers, bool IsHelperItem, bool IsActive);
public sealed record WarehouseDemandRow(Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, DateOnly DateFrom,
    Guid? CustomerId, Guid ItemId, decimal Quantity);
```

Alle fünf Port-Dateien samt Datensätzen und `Unavailable…`-Klassen legt **L1** ab (die Ports
werden von mehreren Paketen gelesen: P-L1/P-L2 von L2 für `GetWarehouseCapabilities` und von L3,
P-L5 von L6); die Adapter bauen L1 (P-L3, P-L4), L3 (P-L1) und L6 (P-L5).

Registrierung: Die Ersatz-Umsetzungen trägt L1 im Modul ein
(`services.TryAddScoped<IWarehouseOrderGateway, UnavailableWarehouseOrderGateway>();` usw. in
`…Warehouse.Infrastructure/DependencyInjection.cs`; (Gesamtplan) stattdessen in der eigenen Registrierung
`AddWarehouseStockPersistence()` des Pakets LK). Die Adapter kommen nach dem Muster
`H/src/Helios.Api/Integration/Invoice/InvoiceIntegrationRegistration.cs` in eine Datei
`H/src/Helios.Api/Integration/Warehouse/WarehouseIntegrationRegistration.cs` (L1, mit den Zeilen für
P-L3 und P-L4: `services.Replace(ServiceDescriptor.Scoped<IWarehouseNames, WarehouseNamesAdapter>());`);
die Zeilen für P-L1 (L3) und P-L5 (L6) melden die Pakete im Bericht und trägt der Koordinator ein,
ebenso die eine Zeile `services.AddHeliosWarehouseIntegration(configuration);` in
`H/src/Helios.Api/Integration/IntegrationRegistration.cs`.

### 6.2 Vorhandene Abfragen, die gebraucht werden (im Code nachgelesen)

| Modul | Abfrage | Wofür |
|---|---|---|
| Artikel | `SearchItemOptions(Search, GroupTypeNumber, GroupId, …, Language)` (`ItemQueries.cs:121-129`), `GetItemOption`, `ListItemOptionsByIds` (`ItemBatchQueries.cs:70`), `ListItemGroupOptions` (`ItemGroupQueries.cs:78`), `ListItemCategoryOptions` (`ItemQueries.cs:230`) | Auswahl Artikelgruppe, -kategorie, Artikel (Oberfläche); P-L4 |
| Kunde | `SearchCustomerOptions`, `GetCustomerOption`, `ListCustomerOptionsByIds` | «Kunde» des Lagerhauses (Oberfläche); P-L3 |
| Adresse | `ListCountryOptions(Language, IncludeDeleted)` | «Land» des Lagerhauses |
| Systemverwaltung | `ListDepartmentOptions(IncludeDeleted, SchedulingOnly)`, `GetUserOption` (mit Bereich), `ListUserOptionsByIds` | Bereich, Freigaben, Sichtbereich; P-L3 |
| Dossier | `GetDossierSummaries` | Dossier-Nummer im Dialog «aus Auftrag übernehmen» (P-L3) |
| Dokumente | `GetEffectivePrintLayout(TemplateId?, DepartmentId?)` | Kopf der Drucklisten |
| Shared | `IPdfRenderer` mit den Bausteinen aus `H/src/Helios.Shared/Helios.Shared.Application/Printing/PrintBlocks.cs` (Tabelle höchstens 5'000 Zeilen je Dokument, `:50-59`), `IBackgroundRunner` | Druck, Abgleich |
| Shared | QRCoder (Reg. C-064) steckt nur in `Helios.Shared.Printing` (intern für den Zahlteil, `PaymentSlip/SwissQrMatrix.cs`); einen QR-Baustein für Dokumente gibt es nicht | Etiketten mit QR-Code erst mit VL-5 |

### 6.3 Was in gebauten Modulen fehlt (Vorarbeiten)

| Nr. | Wo | Was | Paket |
|---|---|---|---|
| VL-1 | Artikel, `…Item.Application/Items/ItemQueries.cs` | `SearchItemOptions` um `Guid? CategoryId = null` als **letzten** Parameter ergänzen (positionaler Datensatz, `:121-129`; vorhandene Aufrufe bleiben gültig) und an `ItemSearchCriteria.CategoryId` geben (Filter «Artikelkategorie», `XW:1275-1276`; das Feld steht schon in `…Item.Domain/Items/IItemRepository.cs:22-26`) | L4 |
| VL-2 | Auftrag | Angebote 6.4, Tabelle `order_warehouse_deliveries`, `OrderPosition.ReplaceItem`, Index | L4 |
| VL-3 | Rechnung (Einstellung, Koordinator) | Mit der Inbetriebnahme des Lagers `Helios:Invoice:SalesBillableFromStatus` und `RentBillableFromStatus` auf 21, `SalesUseDeliveredQuantity` auf `true`. Die Vorgaben im Code sind schon 21/21/`true` (`H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Application/Common/InvoiceSettings.cs:25-31`); zu entfernen sind die Übergangswerte 15/15/`false` in `H/src/Helios.Api/appsettings.json:46-48` (RE 8.6). Erst, wenn die Lagerbuchung im Alltag läuft (Frage 1) | Koordinator |
| VL-4 | Systemverwaltung `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/MenuCatalog.cs` (`PermissionPrefixes`) | `["Warehouse"] = "warehouse.stock"`, `["WarehouseInventory"] = "warehouse.inventory"` (daraus `.view`, `.edit`, `.delete`) | Koordinator (Zeilen von L2, L5) |
| VL-5 | Shared Druck | Baustein `PrintQrCode(string Text, double SizeMm) : PrintBlock` in `PrintBlocks.cs` und sein Zeichnen in `Helios.Shared.Printing` (QRCoder ist dort schon eingebunden) | Koordinator; bis dahin Etiketten ohne QR-Code (A-L14) |

### 6.4 Angebote, die der Auftrag für das Lager braucht (Paket L4)

Ort: `…Order.Application/Integration/Warehouse/OrderWarehouseOffers.cs` mit Datenzugriff
`IOrderWarehouseStore` (`…/Integration/Warehouse/OrderWarehouseStore.cs`) und Umsetzung in
`…Order.Infrastructure/Persistence/Warehouse/`. Ohne Route, nur über `ISender`, nur Anmeldung (V M-9),
wiederholbar (V S-3), höchstens 200 Ids je Aufruf (V K-6). Ersetzt die Zeile «Lager» in AE 6.1.

| Angebot | Inhalt |
|---|---|
| `ListWarehouseIssueTasks(Guid? SchedulingDepartmentId, string? Search, int Page = 1, int PageSize = 50) : IQuery<PagedResult<WarehouseIssueTaskDto>>` | Etappen nach R-L27 (nicht gelöscht, `IsReturn = false`, Auftrag nicht gelöscht, mit Position Status 20, Gruppenart 1 oder 3, ohne Lagermiete); `SchedulingDepartmentId` leer = alle; `Search` = Auftragsnummer mit oder ohne Strich, optional «-M‹Etappe›»; nach Auftragsnummer, Etappennummer |
| `ListWarehouseIssuePositions(Guid TaskId) : IQuery<IReadOnlyList<WarehousePositionDto>>` | Positionen der Etappe mit Status 20, Gruppenart 1 oder 3, ohne Lagermiete; nach Reihenfolge |
| `FindWarehouseTask(int OrderNumber, int TaskNumber) : IQuery<WarehouseTaskDto?>` | Etappe zur Nummer (nicht gelöschte Etappe; auch gelöschter Auftrag mit `IsDeleted`) |
| `ListWarehouseReturnPositions(Guid TaskId) : IQuery<IReadOnlyList<WarehousePositionDto>>` | R-L31: Etappe ohne Rücknahme → ihre Positionen mit Status > 15, gelieferter Menge > 0, Gruppenart 1 oder 3 ohne Lagermiete; Rücknahme-Etappe → alle solchen Positionen des ganzen Auftrags |
| `GetWarehousePositions(IReadOnlyList<Guid> PositionIds) : IQuery<IReadOnlyList<WarehousePositionDto>>` | auch gelöschte (mit `IsDeleted`) |
| `RecordWarehouseDeliveries(IReadOnlyList<WarehouseDeliveryInput> Deliveries) : ICommand<IReadOnlyList<WarehouseDeliveryResultDto>>` | R-L28, R-L30, R-L33 je Lieferung: bereits erfasste `MovementId` → `Applied = false`, `Rule = null` (Erfolg); Position gelöscht oder Status ≥ 35 → `Applied = false`, Rule `order.warehouse.position_closed`; Menge > 0 → gelieferte Menge + Menge, Position und Etappe `RaiseStatus(21)`; Ersatzartikel nach R-L30 (Momentaufnahme über den vorhandenen Port `IItemCatalog`, Preis über `IOrderPriceSource`, Neuberechnung über `OrderRecalculator`); Menge < 0 → gelieferte Menge − Betrag, nicht unter 0, Status unverändert. Jede angewendete Lieferung als Zeile in `order_warehouse_deliveries` |
| `ListWarehouseDemand(DateOnly From, DateOnly To, Guid DepartmentId, int GroupTypeNumber) : IQuery<IReadOnlyList<WarehouseDemandRowDto>>` | R-L53; höchstens 366 Tage; Gruppenart 1 oder 3 (ohne Lagermiete); nicht gelöschte Aufträge, Etappen, Positionen; Bereich des Auftrags |

```csharp
// …Order.Application/Integration/Warehouse/OrderWarehouseOffers.cs (Felder wie die Datensätze von P-L1)
public sealed record WarehouseIssueTaskDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, DateOnly DateFrom,
    Guid? DossierId, Guid? CustomerId, int OpenPositionCount);
public sealed record WarehouseTaskDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, bool IsReturn,
    Guid? CustomerId, Guid DepartmentId, bool IsDeleted);
public sealed record WarehousePositionDto(Guid PositionId, Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, bool TaskIsReturn,
    Guid ItemId, int GroupTypeNumber, bool IsWarehouseRent, decimal Quantity, decimal DeliveredQuantity, int Status,
    Guid? CustomerId, bool IsDeleted);
public sealed record WarehouseDeliveryInput(Guid MovementId, Guid PositionId, decimal QuantityDelta, Guid? SubstituteItemId);
public sealed record WarehouseDeliveryResultDto(Guid MovementId, Guid PositionId, bool Applied, string? Rule);
public sealed record WarehouseDemandRowDto(Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, DateOnly DateFrom,
    Guid? CustomerId, Guid ItemId, decimal Quantity);

// …Order.Domain/Warehouse/OrderWarehouseDelivery.cs (neu): Tabelle orders.order_warehouse_deliveries
//   (tenant_id, movement_id) eindeutig; position_id, quantity decimal(12,2), recorded_at.
// …Order.Domain/Orders/OrderPosition.cs (ändern): public void ReplaceItem(OrderPositionItem item)
//   – nur bei DeliveredQuantity == 0 und gleicher PriceLineKind, sonst BusinessRuleViolationException
//   «order.position.replace_item_not_allowed»; Eingaben und Beträge bleiben.
```

Index (L4, `…Order.Infrastructure/Persistence/Orders/OrderTaskConfigurations.cs`, eine Zeile):
`builder.HasIndex(position => new { position.TenantId, position.TaskId }).HasFilter("status = 20 AND is_deleted = false").HasDatabaseName("ix_order_positions_ready_for_warehouse");`
(1,39 Mio. Positionen, `TBL/tblOrderDetail.sql:2`; die Liste R-L27 liest nur diese Teilmenge). Die Etappen der Liste werden über
den vorhandenen Index (`SchedulingDepartmentId`, `DateFrom`) gefiltert.

### 6.5 Was das Lager anbietet

| Name und Signatur | Recht | Route | Abnehmer |
|---|---|---|---|
| `GetItemStock(IReadOnlyList<Guid> ItemIds, Guid? DepartmentId) : IQuery<IReadOnlyList<ItemStockDto>>` mit `ItemStockDto(Guid ItemId, decimal Total, decimal AvailableInDepartment)` | Anmeldung | `POST api/v1/warehouse/stock/by-items` | Auftrag (Bestandsspalte und Mengenbegrenzung AE R-29, späteres Paket), Artikel |
| `SearchLocationOptions(IReadOnlyList<StorageLocationKind> Kinds, string? Search, bool StockOnly, Guid? ItemId, int Page, int PageSize) : IQuery<PagedResult<LocationOptionDto>>` mit `LocationOptionDto(Guid Id, StorageLocationKind Kind, string Path, bool IsBonded, bool IsFreeZone, decimal? Quantity)` | Anmeldung (Sichtbereich R-L05) | `GET api/v1/warehouse/locations/options` | Lager (Quelle, Ziel), später Kundenlager (Lagerort eines Guts, Typ 4 bis 6 wie `A08` 2.1) |
| (Gesamtplan: entfällt) `ReplaceLocationOccupancy` – das Kundenlager schreibt die Belegung über `ILocationOccupancyRepository` in seiner eigenen Speicherung (G-W04) | – | – | – |
| `GetWarehouseCapabilities : IQuery<WarehouseCapabilitiesDto>` mit `WarehouseCapabilitiesDto(bool Orders, bool Names)` ((Gesamtplan) `RentAccount` entfällt mit P-L2) | Anmeldung | `GET api/v1/warehouse/capabilities` | Oberfläche (V M-7) |

### 6.6 Andockstelle Handscanner (vorbereitet, nicht gebaut)

Im Original buchen Handscanner direkt in der ERP-Datenbank: das Programm «XSStockSD» mit
Einlagerung, Auslagerung (auf Auftrag), Hilfsmaterial, Entsorgung, Umlagerung, Inventar
(`SC/frmMain.cs:319-398`; Prozeduren `SC/clsBusinessLogic.cs:47-456`: `SDsp_WARE_SaveMoveIn`,
`…MoveOut`, `…MoveItem`, `…Removal`, `…SaveWarehouseInventoryJournal`, `SDsp_ORDE_GetOrderDetail`,
`SDsp_SYST_Authenticate`); gepflegt sind daneben `SDsp2_*` (geändert 2023 bis 2025, Aufrufer
unbekannt, `output/analysis/satellites/30-jobs-maintenance-unassigned.md:471`). Sie arbeiten mit
Seriennummern (`tblItemSerialNo` 104'522, `tblItemSerialNoJournal` 3'327'989 Zeilen) und setzen
Status 21 (`SP/SDsp_WARE_SaveMoveOut.sql:684`). Der Nachbau legt dafür an:

- `IStockBookingService.BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken)`
  (Vertrag L1, 8.3; Umsetzung L3): derselbe Buchungsweg wie die Maske, ohne Benutzer der Sitzung;
- `IInventoryCountWriter.AddAsync(Guid runId, IReadOnlyList<InventoryCountInput> counts, Guid? userId, CancellationToken)` (L5);
  gebaut in W4 (LN) als `Task<Result<IReadOnlyList<Guid>>>`: 1 bis 200 Zählungen je Aufruf, alle oder keine, ein Lauf aus
  dem Altsystem wird abgelehnt (`warehouse.inventory.history_read_only`).

Schnittstelle, Anmeldung der Geräte und Seriennummern folgen als eigenes Paket (Frage 1).

### 6.7 Abgrenzung

- **Fine Art** (`COMPANYID = 2`): In den beiden Masken gibt es keine Firmenweiche (Suche in `WM`:
  nur Mandantenparameter, `WM:310`, `:1942`ff.). Die Weichen liegen im Kundenlager (Güterstatus
  1/3/5, Auftragsschein-Pflicht, Zollfelder, OZL/ZFL-Pflicht; A08 3.2, A16 5, 7) – nicht gebaut.
  Die Kennzeichen OZL/ZFL am Fach bleiben als Felder (sie sind nicht firmenabhängig, `XW:890-891`).
- **WMS** («XS:Lager»): eigene Datenbank mit eigener Kopie der Lagertabellen (6 Lager, 3'393 Fächer),
  Mandanten, Seriennummern, Android-App, Portal (A25 2.2, A27). Gehört zum Umfang, eigener Entwurf
  im selben Modul (Annahme); er baut auf `StorageLocation`, `StockBalance`, `StockMovement` und
  `IStockBookingService` auf. Der WMS-Zusatz der Maske «Lager» (`CloseWarehouseOrderTask`,
  `SP/usp_WARE_CloseOrderTask.sql`: offene Lagerpositionen einer Etappe auf 30, A25 3.4) kommt dort.
- **Kundenlager**, **Mietkonto**, **Materialschein bearbeiten** (`DeliveryNoteMaintain`), **Lagerbox**
  (0 Zeilen): eigene Entwürfe; das Lager spricht sie nur über P-L2 und 6.5 an ((Gesamtplan) über `IRentLedger` und die Tabelle
  `location_occupancies`, Gesamtplan 2 und 3.3).

---

## 7. Übernahme der Altdaten

Mengen aus den Tabellenköpfen (Zeile 2 der Dateien in `TBL/`):

| Alt-Tabelle | Zeilen (Grösse) | Ziel | Befehl | Export |
|---|---|---|---|---|
| `tblWarehouse` | 17 | `storage_locations` (Art 1) | `warehouse-locations` | `warehouse-locations.tblWarehouse.sql` |
| `tblWarehouseFloor` | 41 | Art 2 | ″ | `….tblWarehouseFloor.sql` |
| `tblWarehouseRack` | 114 | Art 3 | ″ | `….tblWarehouseRack.sql` |
| `tblWarehouseBin` | 756 | Art 4 | ″ | `….tblWarehouseBin.sql` |
| `tblContainerLiftvan` | 46 | Arten 5/6 | ″ | `….tblContainerLiftvan.sql` |
| `tblWarehouseMapping` | 1'875 (Typen 1–7) | Baum (Typen 1–6) | ″ | `….tblWarehouseMapping.sql` |
| `tblWarehouseShare` | 820 | `storage_location_shares` | ″ | `….tblWarehouseShare.sql` |
| `tblWarehouseDetail` (+ Mapping Typ 7) | 859 | `stock_balances` | `warehouse-stock` | `warehouse-stock.tblWarehouseDetail.sql`; (Gesamtplan G-W05) kein eigener `tblItem`-Export – er überschriebe `tblItem.json` der Übernahme `items`, die `decQtyTotal` und `decQtyAtCustomer` schon führt |
| `tblWarehouseJournal` | 1'948'842 (621,9 MB) | `stock_movements` | `warehouse-movements [--from-year 2020]` | `warehouse-movements.tblWarehouseJournal.sql` |
| `tblCustRentGoods` (+ Mietkonto-Kopf und -Zeile) | 125'880 | `location_occupancies` | (Gesamtplan G-W04) entfällt: die Belegung schreibt `customer-goods` (KE 7.1) | – |
| `tblWarehouseInventory` | 6 | `inventory_runs` | `warehouse-inventories` | `warehouse-inventories.tblWarehouseInventory.sql` |
| `tblWarehouseInventoryDetail` | 0 | `inventory_lines` | ″ | `….tblWarehouseInventoryDetail.sql` |
| `tblWarehouseInventoryJournal` | 2'970 | `inventory_counts` | ″ | `….tblWarehouseInventoryJournal.sql` |

**Befehle** (Muster `H/tools/Helios.LegacyImport/Program.cs:50-117`: je Befehl eine Klasse mit
`Command` und `RunAsync`, eingetragen im Wörterbuch `tableImports` – die Zeilen in `Program.cs`
meldet L6 im Bericht; Befehle mit eigenen Schaltern wie `--from-year` bekommen `args` wie
`OfferImport`. Ausführung wie die übrigen Übernahmen durch den Koordinator):

```
Helios.LegacyImport warehouse-locations   --dir <export-ordner> --tenant <guid> [--settings <json>] [--report [<json>]] [--dry-run]
Helios.LegacyImport warehouse-stock       --dir <export-ordner> --tenant <guid> [--settings <json>] [--report [<json>]] [--dry-run]
Helios.LegacyImport warehouse-movements   --dir <export-ordner> --tenant <guid> [--from-year <jahr, Vorgabe 2020>] [--settings <json>] [--report [<json>]] [--dry-run]
# (Gesamtplan) warehouse-occupancy entfällt; die Belegung schreibt customer-goods (Kundenlager)
Helios.LegacyImport warehouse-inventories --dir <export-ordner> --tenant <guid> [--settings <json>] [--report [<json>]] [--dry-run]
```

**Reihenfolge:** nach `departments`, `countries`, `items`, `customers`, `identity` (Benutzer),
`orders`, `order-tasks`, `order-positions`. Dann `warehouse-locations` → `warehouse-stock` →
`warehouse-movements` → `warehouse-inventories` ((Gesamtplan) ohne `warehouse-occupancy`; Reihenfolge über alle Teile: Gesamtplan 5). Jeder Befehl ist wiederholbar
(vorhandene `LegacyId` werden übersprungen bzw. abgeglichen, Muster `OrderTableImport`).

**Export-Abfragen** (je eine Datei unter `H/tools/Helios.LegacyImport/exports/`, Kopf wie
`order-positions.tblOrderDetail.sql`: «Nur lesend. Ergebnis als <Export-Ordner>/<Tabelle>.json»;
alle Zeilen, auch gelöschte, aller Firmen – die Übernahme wählt die Firma des Mandanten und zählt
den Rest im Bericht):

```sql
-- warehouse-locations.tblWarehouseMapping.sql
SELECT M.intMappingID, M.intParentID, M.intElementID, M.intType, M.intCompanyID, M.dbStatus,
       M.dtmCreatedDate, CU.strUserName AS strCreatedByName, M.dtmUpdatedDate, UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouseMapping AS M
LEFT JOIN dbo.tblUser AS CU ON CU.intUserID = M.intCreatedBy
LEFT JOIN dbo.tblUser AS UU ON UU.intUserID = M.intUpdatedBy
WHERE M.intType BETWEEN 1 AND 6
ORDER BY M.intType, M.intMappingID;

-- warehouse-locations.tblWarehouse.sql
SELECT intWarehouseID, strName, strAddress1, strAddress2, strCity, strState, strZip, intCountryID, strPhone, strFax,
       intTotalRacks, intTotalBins, decTotalVolume, IsRepair, intCustomerID, intCompDepID, intCompanyID, dbStatus,
       dtmCreatedDate, dtmUpdatedDate
FROM dbo.tblWarehouse ORDER BY intWarehouseID;
-- warehouse-locations.tblWarehouseFloor.sql / .tblWarehouseRack.sql
SELECT intWFloorID, strFloorName, decVolume, intCompanyID, dbStatus, dtmCreatedDate, dtmUpdatedDate FROM dbo.tblWarehouseFloor ORDER BY intWFloorID;
SELECT intWRackID, strRackName, decVolume, intCompanyID, dbStatus, dtmCreatedDate, dtmUpdatedDate FROM dbo.tblWarehouseRack ORDER BY intWRackID;
-- warehouse-locations.tblWarehouseBin.sql
SELECT intWBinID, strBinName, decVolume, decVolumeOccupied, IsOZL, IsZFL, IsReserve, intCompanyID, dbStatus,
       dtmCreatedDate, dtmUpdatedDate
FROM dbo.tblWarehouseBin ORDER BY intWBinID;
-- warehouse-locations.tblContainerLiftvan.sql
SELECT intContainerID, intType, strNumber, strText, decLength, decBreadth, decHeight, decVolume, IsRented,
       IsCraneTransfer, intCompDepID, intCompanyID, dbStatus, dtmCreatedDate, dtmUpdatedDate
FROM dbo.tblContainerLiftvan ORDER BY intContainerID;
-- warehouse-locations.tblWarehouseShare.sql
SELECT intWShareID, intMappingID, intCompDepID, intCompanyID, dbStatus FROM dbo.tblWarehouseShare ORDER BY intWShareID;

-- warehouse-stock.tblWarehouseDetail.sql
SELECT D.intDetailID, D.intItemID, D.decQty, D.decQtyReserved, D.intRentAcountID, D.intCompanyID, D.dbStatus,
       D.dtmCreatedDate, M.intMappingID, M.intParentID, M.dbStatus AS strMappingStatus
FROM dbo.tblWarehouseDetail AS D
LEFT JOIN dbo.tblWarehouseMapping AS M ON M.intType = 7 AND M.intElementID = D.intDetailID
ORDER BY M.intParentID, D.intItemID, D.intDetailID;
-- (Gesamtplan) warehouse-stock.tblItem.sql entfällt: der Vergleich liest tblItem.json der Übernahme items
--   (exports/items.tblItem.sql führt decQtyTotal und decQtyAtCustomer); ein eigener Export überschriebe diese Datei.

-- warehouse-movements.tblWarehouseJournal.sql (rund 1,95 Mio. Zeilen; Jahr filtert die Übernahme)
SELECT J.intJournalID, J.intItemID, J.intOrderDID, OD.intOrderID, OD.intOrderTaskID, J.intMoveType, J.decQty,
       J.intWarehouseIDFrom, J.intWFloorIDFrom, J.intWRackIDFrom, J.intWBinIDFrom,
       J.intWarehouseIDTo, J.intWFloorIDTo, J.intWRackIDTo, J.intWBinIDTo,
       J.strText, J.dtmMoveDate, J.intUserID, U.strUserName AS strUserName, J.intCustomerID, J.intQueueID,
       J.intCompanyID, J.dbStatus, J.dtmCreatedDate
FROM dbo.tblWarehouseJournal AS J
LEFT JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = J.intOrderDID AND J.intOrderDID <> 0
LEFT JOIN dbo.tblUser AS U ON U.intUserID = J.intUserID
ORDER BY J.intJournalID;

-- (Gesamtplan) entfällt samt Befehl warehouse-occupancy – die Belegung entsteht in customer-goods (Kundenlager 7.1);
--   die Abfrage bleibt nur als Beleg der Mengenregel stehen und wird nicht als Exportdatei angelegt.
-- warehouse-occupancy.tblCustRentGoods.sql
SELECT G.intCustGoodsID, G.intMappingID, G.intRentAccountDID, CAD.intOrderID, O.intOrderNo, CA.intCustomerID,
       CAD.intItemID, CAD.decQty AS decAccountQty, CAD.decQtyReturned AS decAccountQtyReturned,
       G.intCompanyID, G.dbStatus, CAD.dbStatus AS strAccountStatus
FROM dbo.tblCustRentGoods AS G
LEFT JOIN dbo.tblCustRentAccountDetail AS CAD ON CAD.intRentAccountDID = G.intRentAccountDID
LEFT JOIN dbo.tblCustRentAccount AS CA ON CA.intRentAccountID = CAD.intRentAccountID
LEFT JOIN dbo.tblOrder AS O ON O.intOrderID = CAD.intOrderID
WHERE G.intMappingID <> 0
ORDER BY G.intMappingID, G.intCustGoodsID;

-- warehouse-inventories.tblWarehouseInventory.sql / .tblWarehouseInventoryDetail.sql / .tblWarehouseInventoryJournal.sql
SELECT intWarehouseInventoryID, strInventoryName, dtmInventoryDate, intStatus, intUserID, intCompDepID, intCompanyID,
       dbStatus, dtmCreatedDate FROM dbo.tblWarehouseInventory ORDER BY intWarehouseInventoryID;
SELECT intWarehouseInventoryDID, intWarehouseInventoryID, intMappingID, intItemID, decQty, intMoveType, intStatus,
       intCompDepID, intCompanyID, dbStatus FROM dbo.tblWarehouseInventoryDetail ORDER BY intWarehouseInventoryDID;
SELECT J.intInventoryJournalID, J.intWarehouseInventoryID, J.intWarehouseInventoryDID, J.intMappingID, J.intItemID,
       J.strSerialNo, J.decQty, J.intStatus, J.intUserID, U.strUserName, J.intCompDepID, J.intCompanyID, J.dbStatus,
       J.dtmCreatedDate
FROM dbo.tblWarehouseInventoryJournal AS J LEFT JOIN dbo.tblUser AS U ON U.intUserID = J.intUserID
ORDER BY J.intInventoryJournalID;
```

**Zuordnung der alten Schlüssel**

| Alt | Neu |
|---|---|
| `intMappingID` (Typ 1–6) + Schlüssel der Stammtabelle | `StorageLocation.LegacyMappingId`, `LegacyElementId` |
| `intParentID` −1 / −9 / sonst | leer (nur Art 1) / leer und `IsCheckedIn = false` (nur 5/6) / Ort über `LegacyMappingId` |
| `intCompDepID` (Lagerhaus, Freigabe) | Bereich über `LegacyId` der Bereiche (`H/tools/Helios.LegacyImport/LegacyDepartments.cs`) |
| `intCountryID`, `intCustomerID`, `intItemID`, `intUserID` | Land, Kunde, Artikel, Benutzer je über ihre `LegacyId`; 0 oder unbekannt → leer, Bericht |
| `intDetailID` (+ Mapping Typ 7, `intParentID`) | `StockBalance.LegacyDetailId`, Ort über `LegacyMappingId` des übergeordneten Knotens |
| `intOrderDID` | `OrderPosition.LegacyId` → Position, daraus Auftrag und Etappe |
| `intWBinIDFrom/To` | Ort Art 4 über `LegacyElementId`; 0 → leer, Pfad aus Lager/Stockwerk/Regal, soweit vorhanden |
| `intQueueID` | `BookingId`: je `intQueueID` > 0 ein Vorgang (neue Guid je Wert), sonst je Zeile; `LineNumber` nach `intJournalID` |
| `intWarehouseInventoryID`, `…DID`, `intInventoryJournalID` | `InventoryRun.LegacyId` und `Number`, `InventoryLine.LegacyId`, `InventoryCount.LegacyId` |
| `intCustGoodsID` | `LocationOccupancy.LegacyGoodsId` |

**Umsetzungen**

- Orte: gelöschte Zuordnungen bzw. Stammzeilen → als gelöscht übernommen (Verweise aus Journal und
  Belegung bleiben lesbar); Zuordnung ohne Stammzeile oder mit unbekanntem übergeordnetem Ort →
  nicht übernommen, Bericht; zwei Zuordnungen auf dieselbe Stammzeile → die mit dem kleinsten
  Schlüssel, Bericht; Container/Liftvan ohne Zuordnung → «nicht im Lager»; −9 bei Arten 1–4 → Bericht,
  nicht übernommen. `strState`, Summen, `decVolumeOccupied`, `IsCraneTransfer`, `intCompDepID` des
  Containers: nur gezählt (Werte ≠ 0 im Bericht).
- Freigaben: nur nicht gelöschte (`dbStatus <> 'D'`) an Arten 4–6; doppelte (Ort, Bereich) → eine;
  übrige → Bericht.
- Bestand: nur Zeilen mit Detail und Zuordnung nicht gelöscht und `decQty` > 0 (auch unter 1, F-L05);
  mehrere Zeilen je Ort und Artikel → summiert, «Bestand seit» = frühestes `dtmCreatedDate`; negative
  Mengen und Zeilen ohne Ort → Bericht. Der Bericht vergleicht die Summe je Artikel mit
  `tblItem.decQtyTotal` (nur Zählung der Abweichungen; der gespeicherte Zähler entfällt, W-L08).
- Bewegungen: nur `dbStatus <> 'D'`; Jahr von `dtmMoveDate` ≥ `--from-year` (Vorgabe 2020, wie
  Reg. C-044, C-067; Annahme A-L09); `Quantity` wie gespeichert; `IsReturn` = Einlagerung (Art 1)
  mit Positionsbezug (`intOrderDID <> 0`) oder mit «Rücknahme auf Auftrag» im Text
  (`SP/usp_WARE_SaveSimpleStorage.sql:171`; eine Rücknahme ohne Auftrag ist im Journal nicht
  erkennbar, Annahme – der Text «Rücknahme» in `:500` gehört zum Mietkonto-Journal, nicht zum
  Lagerjournal); `Origin = 9`; `OrderSync = 0` ((Gesamtplan) `RentSync` entfällt);
  `FromPath`/`ToPath` aus den heutigen Bezeichnungen. Unbekannter Artikel → nicht übernommen, Bericht.
- (Gesamtplan: entfällt, die Belegung entsteht in `customer-goods`.) Belegung: nur `G.dbStatus <> 'D'` und Ort bekannt (Arten 4–6); Menge = `decAccountQty −
  decAccountQtyReturned` (wie `SP/usp_WARE_GetRecursiveWarehouseMappingWithDetail.sql:67`), Kunde
  über das Mietkonto; `Source = 1`.
- Inventur: Status 0 → 1; Datum 1.1.1900 → Datum der Anlage; `Number` = alter Schlüssel; Zähler
  `inventory-number` = höchster Wert; Zählungen mit Ort über `LegacyMappingId` (0 → leer).
- Berichte nennen nur alte Schlüssel und Zahlen, keine Namen.

**Nicht übernommen**

| Was | Grund |
|---|---|
| `tblItemSerialNo` (104'522), `tblItemSerialNoJournal` (3'327'989; 781,9 MB) | Seriennummern gehören zum Scanner-Paket (6.6); die Bestände sind in `tblWarehouseDetail` enthalten |
| `xst_trtScannerMove` (69'258; 1'082,9 MB), `xst_PrintServiceQueue` (97'222) | Protokoll der Scanner und Druckwarteschlange (W-L09) |
| `tblCustRentAccount*` (15'910 / 74'965 / 1'609'772) | Mietkonto, eigener Entwurf |
| `tblCustRentGoods*` als Güter | Kundenlager, eigener Entwurf (hier nur die abgeleitete Belegung) |
| `tblWarehouseBox`, `tblWarehouseBoxJournal` | 0 Zeilen (A08 2.2) |
| Bewegungen vor `--from-year` | bleiben im Altsystem; Bestände am Stichtag ab 1.1.2020 bleiben rechenbar (R-L50) |

**Prüfung im Bericht:** Anzahl Orte je Art, Bestandszeilen, Summe der Mengen je Artikel gegen
Export; Bewegungen je Jahr und Art; Bewegungen mit Position ohne übernommene Position; Belegungen
ohne Ort. Abfrage für die Abnahme von VL-3: Anzahl Positionen der Gruppenarten 1 und 3 (ohne
Lagermiete) im Status 15 und 20 mit Etappendatum in den letzten 90 Tagen (danach erst nach
Auslagerung oder Lieferscheindruck fakturierbar).

---

## 8. Baupakete

(Gesamtplan 4) Paketzuschnitt und Wellen stehen im Gesamtplan: L1 → LK (W1, erweitert um die modulweiten Ports
und den Zähler; Persistenz unter `…Infrastructure/Persistence/Stock/`), L2 → LS (W2), L4 → LZ (W2, mit den Abfragen
des Kundenlagers im Auftrag), Übernahmeteil von L6 → LU (W2), L3 → LB (W3), Druckteil von L6 → LD (W3), L5 → LN (W4).
Controller unter `…Warehouse.Api/<Teil>/` statt in der Wurzel. Die Signaturen unten gelten weiter, soweit der
Gesamtplan sie nicht ändert.

### 8.1 Übersicht

| Paket | Aufgabe | Ordner (nur diese) | Tests |
|---|---|---|---|
| **L1** Grundlage | Domäne (Orte, Baum, Bestand, Bewegung, Inventur, Belegung, Regeln 4.6), Persistenz (Konfigurationen, Repositories, Leser, Zähler), `…Application/Common/**` (Rechte, Sichtbereich, Fehler, Einstellungen, **alle fünf Ports P-L1 bis P-L5** mit Ersatz-Umsetzungen, Vertrag `IStockBookingService` 8.3), Adapter P-L3/P-L4 und `WarehouseIntegrationRegistration.cs` | `src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.Domain/**`, `…Warehouse.Infrastructure/Persistence/**`, `…Warehouse.Application/Common/**`, `src/Helios.Api/Integration/Warehouse/Core/**`, `src/Helios.Api/Integration/Warehouse/WarehouseIntegrationRegistration.cs` | `tests/Helios.Modules.Warehouse.Tests/Domain/**`, `…/Persistence/**`, `tests/Helios.Api.Tests/Integration/Warehouse/Core/**` |
| **L2** Lagerstruktur | Baum, Inhaltsliste, Eigenschaften, Anlegen, Umhängen, Ein-/Auschecken, Freigaben, Löschen, Container-/Liftvan-Listen, Ortsauswahl, `GetItemStock`, Fähigkeiten ((Gesamtplan) `ReplaceLocationOccupancy` entfällt); Seite der Maske «Lager» | `…Warehouse.Application/Structure/**`, `…Warehouse.Api/WarehouseLocationsController.cs`, `…Api/WarehouseStockController.cs`, `web/src/features/warehouse/structure/**` | `…Warehouse.Tests/Structure/**` |
| **L3** Buchungen | `BookStock`, Umsetzung `StockBookingService` des Vertrags `IStockBookingService`, Vorschläge «aus Auftrag übernehmen», «Artikel einlagern», Quellen, Abgleich mit Hintergrunddienst, Adapter P-L1; Reiter «Artikel-Lagerung» | `…Warehouse.Application/Bookings/**`, `…Warehouse.Infrastructure/Bookings/WarehouseSyncWorker.cs` (Muster `…Quotation.Infrastructure/OfferMailing/OfferFollowUpWorker.cs`), `…Warehouse.Api/WarehouseBookingsController.cs`, `src/Helios.Api/Integration/Warehouse/Orders/**`, `web/src/features/warehouse/bookings/**` | `…Warehouse.Tests/Bookings/**`, `tests/Helios.Api.Tests/Integration/Warehouse/Orders/**` |
| **L4** Zulieferungen Auftrag und Artikel | Angebote 6.4, Tabelle `order_warehouse_deliveries`, `OrderPosition.ReplaceItem`, Index; VL-1 | `src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Integration/Warehouse/**`, `…Order.Infrastructure/Persistence/Warehouse/**`, `…Order.Domain/Warehouse/**`; benannte Änderungen: `…Order.Domain/Orders/OrderPosition.cs`, `…Order.Infrastructure/Persistence/Orders/OrderTaskConfigurations.cs` (eine Zeile), `…Item.Application/Items/ItemQueries.cs` | `tests/Helios.Modules.Order.Tests/Integration/Warehouse/**`, `tests/Helios.Modules.Item.Tests/Items/` (eine Testdatei `SearchItemOptionsCategoryTests.cs`) |
| **L5** Inventur | Läufe, Zählung von Hand, Komprimieren, Vergleich, Verbuchen (über `IStockBookingService`), Suche, `IInventoryCountWriter`; Maske «Lager Inventur» | `…Warehouse.Application/Inventory/**`, `…Warehouse.Api/WarehouseInventoriesController.cs`, `web/src/features/warehouse/inventory/**` | `…Warehouse.Tests/Inventory/**` |
| **L6** Druck und Übernahme | Sechs Listen und Buchungsbeleg (PDF), Adapter P-L5; Übernahmebefehle und Exporte (7) | `…Warehouse.Application/Printing/**`, `…Warehouse.Api/WarehouseListsController.cs`, `src/Helios.Api/Integration/Warehouse/Printing/**`, `web/src/features/warehouse/print/**`, `tools/Helios.LegacyImport/Warehouse*.cs`, `tools/Helios.LegacyImport/exports/warehouse-*.sql` | `…Warehouse.Tests/Printing/**`, `tests/Helios.Api.Tests/Integration/Warehouse/Printing/**`; Übernahme mit `--dry-run` gegen die Exporte (zentral) |

Gemeinsame Dateien (nur Zeilen im Bericht): `…Warehouse.Infrastructure/DependencyInjection.cs`
(L1 schreibt Kontext-Registrierungen, Repositories, Leser und Ersatz-Umsetzungen; L3 meldet
`AddHostedService<WarehouseSyncWorker>()` und `StockBookingService`), `IntegrationRegistration.cs`,
`MenuCatalog.cs`, `web/src/app/screens.tsx`, `tools/Helios.LegacyImport/Program.cs`,
`…Order.Infrastructure/DependencyInjection.cs` (`services.AddOrderWarehouse();`, Muster
`…Order.Infrastructure/Persistence/Invoicing/OrderInvoicingRegistration.cs`),
`tests/Helios.Modules.Warehouse.Tests/Helios.Modules.Warehouse.Tests.csproj` (Verweis auf
`…Warehouse.Infrastructure` für die Persistenz-Tests, L1; (Gesamtplan G-W24) setzt der Koordinator vor W1), Migrationen (`Warehouse` neu, `Order`
eine Tabelle und ein Index). Damit überschneiden sich die Ordner nicht: In `…Application/Common/**`
schreibt nur L1; L3 und L6 bauen nur Adapter ausserhalb des Moduls.

### 8.2 Reihenfolge und erster nutzbarer Stand

Alle sechs Pakete beginnen gleichzeitig. L1 legt zuerst die Domäne, die fünf Ports und den
Buchungsvertrag nach 8.3 und 6.1 ab (die übrigen programmieren gegen diese Signaturen und bauen,
sobald sie vorliegen; meldet der Build Fehler in L1-Dateien, warten). L4 hängt von keinem anderen
Paket ab. Adapter P-L1 (L3) ruft die Angebote von L4 nach 6.4. Die Seite «Lager» (L2) bindet
`ItemStorageTab` (L3) und `WarehousePrintDialog` (L6) nach den Signaturen in 8.5 ein; L5 bucht über
`IStockBookingService` (Vertrag L1, Umsetzung L3).

Erster nutzbarer Stand: L1 + L2 + Übernahme `warehouse-locations`, `warehouse-stock` (Baum mit
Beständen). Danach L3 (Buchen ohne Auftrag), mit L4 die Auslagerung auf Auftrag (Status 21) – dann
VL-3. L5 und L6 schliessen ab.

### 8.3 Signaturen von L1 (Domäne; Namensraum `Helios.Modules.Warehouse.Domain.…`)

```csharp
// Locations/
public enum StorageLocationKind { Warehouse = 1, Floor = 2, Rack = 3, Bin = 4, Container = 5, Liftvan = 6 }
public readonly record struct StorageLocationId(Guid Value) : IGuidStronglyTypedId<StorageLocationId>;   // Muster OrderIds.cs
public sealed record StorageLocationData
{
    public string Name { get; init; } = ""; public string Number { get; init; } = ""; public decimal VolumeM3 { get; init; }
    public Guid? DepartmentId { get; init; } public Guid? CustomerId { get; init; }
    public string Street1 { get; init; } = ""; public string Street2 { get; init; } = ""; public string PostalCode { get; init; } = "";
    public string City { get; init; } = ""; public Guid? CountryId { get; init; } public string Phone { get; init; } = ""; public string Fax { get; init; } = "";
    public bool IsRepair { get; init; } public bool IsBonded { get; init; } public bool IsFreeZone { get; init; } public bool IsReserved { get; init; }
    public decimal LengthM { get; init; } public decimal BreadthM { get; init; } public decimal HeightM { get; init; }
}
public sealed class StorageLocation : AuditableEntity<StorageLocationId>
{
    public StorageLocationKind Kind { get; } public StorageLocationId? ParentId { get; } public bool IsCheckedIn { get; }
    public string Name { get; } public string Number { get; } /* … Felder nach 3.1 … */ public bool IsRented { get; }
    public IReadOnlyList<StorageLocationShare> Shares { get; } public int? LegacyMappingId { get; } public int? LegacyElementId { get; }
    public bool IsStockLocation { get; }                                  // Arten 4–6
    public static StorageLocation Create(StorageLocationId id, StorageLocationKind kind, StorageLocation? parent, StorageLocationData data,
        Guid? creatorDepartmentId, int? legacyMappingId = null, int? legacyElementId = null, bool isRented = false);   // R-L01, R-L02, R-L06
    public void Update(StorageLocationData data);                         // Art bleibt
    public void Rename(string nameOrNumber);
    public void MoveTo(StorageLocation? newParent, IReadOnlyCollection<StorageLocationId> descendantIds);   // R-L01–R-L03, R-L07 (null = auschecken, nur 5/6)
    public void SetShares(IEnumerable<Guid> departmentIds);               // nur 4–6
}
public sealed class StorageLocationShare : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{ public StorageLocationId LocationId { get; } public Guid DepartmentId { get; } }
public interface IStorageLocationRepository
{
    Task<StorageLocation?> GetAsync(StorageLocationId id, CancellationToken ct = default);
    Task<IReadOnlyList<StorageLocation>> ListStructureAsync(CancellationToken ct = default);          // alle Arten 1–6, ohne gelöschte (≈ 1'000)
    Task<IReadOnlyList<StorageLocation>> ListChildrenAsync(StorageLocationId parentId, CancellationToken ct = default);
    Task<(IReadOnlyList<StorageLocation> Items, int Total)> ListContainersAsync(StorageLocationKind kind, string? search, int skip, int take, CancellationToken ct = default);
    void Add(StorageLocation location); void Update(StorageLocation location);
}
// Baum als Wert (rein, getestet): eine Abfrage je Aufruf lädt ihn über IWarehouseTreeReader (unten).
public sealed record LocationNode(StorageLocationId Id, StorageLocationId? ParentId, StorageLocationKind Kind, string Name, string Number,
    bool IsBonded, bool IsFreeZone, bool IsCheckedIn, Guid? DepartmentId /* nur Art 1 */, IReadOnlyList<Guid> ShareDepartmentIds, uint Version);
public sealed class LocationTree
{
    public LocationTree(IReadOnlyList<LocationNode> nodes);
    public IReadOnlyList<LocationNode> Nodes { get; }
    public LocationNode? Find(StorageLocationId id);
    public IReadOnlyList<LocationNode> ChildrenOf(StorageLocationId? parentId);                       // null = Wurzeln (Lagerhäuser)
    public IReadOnlyCollection<StorageLocationId> DescendantsOf(StorageLocationId id);                // R-L03
    public LocationNode? WarehouseOf(StorageLocationId id);                                            // Lagerhaus über dem Ort; null bei nicht eingelagerten 5/6
    public string PathOf(StorageLocationId id);                                                        // R-L10 ohne Zusätze, «/»
}

// Stock/
public readonly record struct StockBalanceId(Guid Value) : IGuidStronglyTypedId<StockBalanceId>;
public sealed class StockBalance : AggregateRoot<StockBalanceId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp   // ohne weiches Löschen (3)
{
    public StorageLocationId LocationId { get; } public Guid ItemId { get; } public decimal Quantity { get; } public DateTimeOffset StoredSince { get; }
    public int? LegacyDetailId { get; }
    public static StockBalance Open(StockBalanceId id, StorageLocationId locationId, Guid itemId, decimal quantity, DateTimeOffset now, int? legacyDetailId = null);
    public void Add(decimal quantity);                                     // > 0
    public void Remove(decimal quantity);                                  // > 0 und ≤ Quantity, sonst «warehouse.stock.insufficient»
    public bool IsEmpty { get; }                                           // Quantity == 0
}
public enum StockMovementKind { Inbound = 1, Outbound = 2, Transfer = 3 }
public enum StockMovementOrigin { Mask = 1, Scanner = 2, Inventory = 3, Migration = 9 }
public enum SyncState { None = 0, Pending = 1, Done = 2, Rejected = 3 }
public readonly record struct StockMovementId(Guid Value) : IGuidStronglyTypedId<StockMovementId>;
public sealed record StockMovementDraft(Guid BookingId, int LineNumber, StockMovementKind Kind, Guid ItemId, decimal Quantity,
    StorageLocationId? FromLocationId, string FromPath, StorageLocationId? ToLocationId, string ToPath, DateOnly ValueDate,
    Guid? BookedByUserId, Guid? CustomerId, Guid? OrderId, Guid? TaskId, Guid? PositionId, bool IsReturn,
    StockMovementOrigin Origin, Guid? InventoryRunId, string Text, bool NeedsOrderSync);   // (Gesamtplan) ohne NeedsRentSync
public sealed class StockMovement : Entity<StockMovementId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    public static StockMovement Record(StockMovementId id, StockMovementDraft draft, DateTimeOffset bookedAt, int? legacyId = null, string bookedByName = "");
    public void MarkOrderSync(SyncState state, string? note = null);   // (Gesamtplan) MarkRentSync entfällt
    /* Felder nach 3.3 */
}
public interface IStockRepository
{
    Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default);
    Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default);
    Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default);   // GetItemStock (6.5)
    Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default);
    Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default);
    Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default);
    Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default);
    void Add(StockBalance balance); void Remove(StockBalance balance); void Add(StockMovement movement);
}
// Leser des Journals für Listen und Stichtag (L6, L2): nur lesen, geblättert.
public sealed record StockMovementFilter(DateOnly? ValueFrom, DateOnly? ValueTo, StockMovementKind? Kind, Guid? ItemId, Guid? CustomerId,
    Guid? OrderId, Guid? TaskId, IReadOnlyCollection<StorageLocationId>? LocationIds);
public interface IStockJournalReader
{
    Task<(IReadOnlyList<StockMovement> Items, int Total)> SearchAsync(StockMovementFilter filter, int skip, int take, CancellationToken ct = default);   // nach Valuta, Buchungszeit
    Task<IReadOnlyList<MovementDelta>> ListAfterAsync(DateOnly valueDate, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default);           // Valuta > Stichtag (R-L50)
    Task<IReadOnlyDictionary<Guid, decimal>> JournalTotalsAsync(IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default);                   // Σ Ein − Aus je Artikel (Abgleich R-L50)
}

// Inventory/
public enum InventoryStatus { Captured = 1, Compressed = 2, Booked = 3, ClosedWithoutBooking = 4 }
public readonly record struct InventoryRunId(Guid Value) : IGuidStronglyTypedId<InventoryRunId>;
public sealed class InventoryRun : AuditableEntity<InventoryRunId>
{
    public int Number { get; } public string Name { get; } public DateOnly InventoryDate { get; } public InventoryStatus Status { get; }
    public Guid? DepartmentId { get; } public IReadOnlyList<InventoryCount> Counts { get; } public IReadOnlyList<InventoryLine> Lines { get; }
    public static InventoryRun Create(InventoryRunId id, int number, string name, DateOnly date, Guid? departmentId, Guid? userId);   // R-L40
    public static InventoryRun Import(InventoryRunId id, int number, string name, DateOnly date, InventoryStatus status,
        Guid? departmentId, Guid? userId, int legacyId);                   // nur Übernahme (7)
    public void Rename(string name);                                       // R-L45
    public InventoryCount AddCount(StorageLocationId? locationId, Guid? itemId, decimal quantity, string serialNumber,
        Guid? userId, InventoryCountOrigin origin, DateTimeOffset at, int? legacyId = null, string countedByName = "", int status = 1);   // R-L41
    public void RemoveCount(Guid countId);                                 // nur Status 1
    public IReadOnlyList<InventoryLine> Compress();                        // R-L42
    public void MarkBooked(IReadOnlyList<InventoryLineBooking> bookings);  // R-L44
}
public enum InventoryCountOrigin { Hand = 1, Scanner = 2, Migration = 9 }
public sealed class InventoryCount : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{ public InventoryRunId RunId { get; } public StorageLocationId? LocationId { get; } public Guid? ItemId { get; } public string SerialNumber { get; }
  public decimal Quantity { get; } public int Status { get; } public Guid? LineId { get; } public Guid? CountedByUserId { get; }
  public string CountedByName { get; } public DateTimeOffset CountedAt { get; } public InventoryCountOrigin Origin { get; } public int? LegacyId { get; } }
public sealed class InventoryLine : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{ public InventoryRunId RunId { get; } public StorageLocationId LocationId { get; } public Guid ItemId { get; } public decimal CountedQuantity { get; }
  public int Status { get; } public StockMovementKind? MoveKind { get; } public decimal? SystemQuantity { get; } public decimal? CorrectedQuantity { get; }
  public StockMovementId? MovementId { get; } public int? LegacyId { get; } }
public sealed record InventoryLineBooking(Guid LineId, decimal SystemQuantity, decimal CorrectedQuantity, StockMovementKind? Kind, StockMovementId? MovementId);
public interface IInventoryRunRepository { Task<InventoryRun?> GetAsync(InventoryRunId id, CancellationToken ct = default);
    Task<(IReadOnlyList<InventoryRun> Items, int Total)> SearchAsync(InventorySearch criteria, int skip, int take, CancellationToken ct = default);
    void Add(InventoryRun run); void Update(InventoryRun run); }
public sealed record InventorySearch(Guid? DepartmentId, string? Name, DateOnly? Date, InventoryStatus? Status);
public interface IWarehouseCounter { Task<int> NextInventoryNumberAsync(CancellationToken ct = default); }

// Occupancy/
public sealed class LocationOccupancy : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{ public StorageLocationId LocationId { get; } public Guid? CustomerId { get; }
    public Guid? OrderId { get; } public int? OrderNumber { get; } public Guid? ItemId { get; } public decimal Quantity { get; } public int Source { get; }
    public int? LegacyGoodsId { get; }
    public static LocationOccupancy Create(Guid id, StorageLocationId locationId, Guid? customerId, Guid? orderId, int? orderNumber,
        Guid? itemId, decimal quantity, int source, int? legacyGoodsId = null); }
public interface ILocationOccupancyRepository { Task<IReadOnlyList<LocationOccupancy>> ListAtAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default);
    Task<IReadOnlySet<StorageLocationId>> OccupiedAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default);
    Task ReplaceAsync(StorageLocationId locationId, IReadOnlyList<LocationOccupancy> entries, CancellationToken ct = default); }

// Rules/ (rein, ohne Datenzugriff)
public static class LocationRules
{
    public static bool CanContain(StorageLocationKind parent, StorageLocationKind child);              // R-L01
    public static bool IsStockLocation(StorageLocationKind kind);                                      // 4–6
    public static string Label(StorageLocationKind kind, string name, string number, bool isBonded, bool isFreeZone);   // R-L09
    public static string Path(IReadOnlyList<string> labels);                                           // «/»
    public static string SelectionPath(string path, bool isBonded, bool isFreeZone, decimal? quantity); // R-L10
    public static string? CannotDeleteRule(bool hasChildren, bool hasStock, bool hasOccupancy);        // R-L04; null = löschbar, sonst Regelname
}                                                                                                      // (die Domäne kennt FluentResults nicht)
public enum BookingMode { Store = 1, Remove = 2, Move = 3 }
public sealed record BookingLineFacts(int LineNumber, BookingMode Mode, Guid? ItemId, decimal Quantity, string Description,
    StorageLocationKind? SourceKind, bool SourceUsable, decimal SourceStock, StorageLocationKind? TargetKind, bool TargetUsable, bool SameLocation);
public sealed record BookingIssue(int LineNumber, string Rule, string Message);
public static class BookingLineRules { public static IReadOnlyList<BookingIssue> Validate(BookingLineFacts line); }        // R-L20–R-L22
public sealed record IssueLine(int LineNumber, Guid PositionId, Guid PositionItemId, Guid ItemId, decimal Quantity);
public sealed record PositionIssue(Guid PositionId, Guid? SubstituteItemId, decimal Quantity, IReadOnlyList<int> LineNumbers);
public static class IssueConsolidation { public static IReadOnlyList<PositionIssue> Consolidate(IReadOnlyList<IssueLine> lines); }   // R-L29, R-L30
public sealed record ReturnCandidate(Guid PositionId, int TaskNumber, decimal DeliveredQuantity, int Status);
public sealed record ReturnAllocation(IReadOnlyList<(Guid PositionId, decimal Delta)> Deltas, decimal Unallocated);
public static class SalesReturnAllocation { public static ReturnAllocation Allocate(decimal quantity, IReadOnlyList<ReturnCandidate> candidates); }   // R-L33
public sealed record SourceCandidate(StorageLocationId LocationId, string Path, decimal Quantity);
public static class SourceSuggestion { public static SourceCandidate? Pick(IReadOnlyList<SourceCandidate> candidates); }   // R-L32
public sealed record MovementDelta(Guid ItemId, StockMovementKind Kind, decimal Quantity, DateOnly ValueDate, StorageLocationId? From, StorageLocationId? To);
public static class StockAtDate
{
    public static decimal Total(decimal currentTotal, IEnumerable<MovementDelta> movementsAfter);                    // R-L50
    public static decimal AtLocation(decimal current, StorageLocationId location, IEnumerable<MovementDelta> movementsAfter);
}
public sealed record ComparisonRow(StorageLocationId LocationId, Guid ItemId, Guid? LineId, decimal Counted, decimal System, bool IsUncounted);
public static class InventoryComparison { public static IReadOnlyList<ComparisonRow> Build(IReadOnlyList<InventoryLine> lines, IReadOnlyList<StockBalance> balancesAtCountedLocations); }   // R-L43
public sealed record CorrectionPlan(Guid? LineId, StorageLocationId LocationId, Guid ItemId, StockMovementKind Kind, decimal Quantity);
public static class InventoryCorrection { public static IReadOnlyList<CorrectionPlan> Plan(IReadOnlyList<(ComparisonRow Row, decimal? Corrected)> rows); }   // R-L44
public static class BookingDescription { public static string Format(BookingMode mode, DateTimeOffset at, string userName); }   // R-L25
public static class LocationTotals { public static (int Racks, int Bins, decimal Volume) Of(StorageLocation warehouse, IReadOnlyList<StorageLocation> structure); }   // R-L08
```

`…Application/Common/` (L1): `WarehousePermissions` (`StockView = "warehouse.stock.view"`,
`StockEdit = "…edit"`, `StockDelete = "…delete"`, `InventoryView = "warehouse.inventory.view"`,
`InventoryEdit = "…edit"`, `Administrator = "system.administrator"`), `WarehouseAccess`
(Sichtbereich nach R-L05: `static Task<WarehouseScope> GetScopeAsync(ICurrentUser user, IWarehouseNames names, CancellationToken ct)`
mit `WarehouseScope(bool IsAdministrator, Guid? DepartmentId)` – `DepartmentId` leer = alle – und
`bool CanSee(LocationTree tree, StorageLocationId locationId)`: Ort unter einem Lagerhaus des
Bereichs; nicht eingelagerte Container/Liftvans sind sichtbar), `WarehouseErrors` (Regelnamen
`warehouse.<bereich>.<regel>`), `WarehouseSettings` (Abschnitt `Helios:Warehouse`:
`SyncEnabled = true` (in der Entwicklung aus, wie `OfferFollowUpWorker`), `SyncIntervalMinutes = 15`,
`MaxListRangeDays = 366`, `MaxListRows = 5000` (Grenze von `PrintTable`), `ItemStockNumberBelow =
"4000"` (R-L50)), dazu die Lese-Schnittstellen und der Buchungsvertrag:

```csharp
// …Application/Common/IWarehouseTreeReader.cs (L1; Umsetzung in …Infrastructure/Persistence/, eine Abfrage je Aufruf)
public interface IWarehouseTreeReader { Task<LocationTree> LoadAsync(CancellationToken ct = default); }   // Arten 1–6 ohne gelöschte, mit Freigaben

// …Application/Common/Bookings/StockBookingContracts.cs (L1; Umsetzung StockBookingService in L3, benutzt von L3 und L5)
public sealed record StockBookingLineInput(int LineNumber, Guid ItemId, decimal Quantity, Guid? SourceLocationId, Guid? TargetLocationId,
    string Description, Guid? OrderId, Guid? TaskId, Guid? PositionId);
public sealed record StockBookingRequest(Guid BookingId, BookingMode Mode, DateOnly ValueDate, bool IsReturn,
    IReadOnlyList<StockBookingLineInput> Lines, Guid? InventoryRunId, bool SkipScopeCheck);
public sealed record StockBookingResult(Guid BookingId, int MovementCount, IReadOnlyList<BookingIssue> Issues, IReadOnlyList<string> Warnings,
    bool OrderSynced, IReadOnlyList<Guid> MovementIds);   // (Gesamtplan) ohne RentPending;   // MovementIds in Zeilenfolge (L5 hält sie an der Inventurzeile fest)
public interface IStockBookingService
{
    Task<Result<StockBookingResult>> BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken ct);
}
```

### 8.4 Signaturen von L2, L3, L5, L6 (Anwendung und Routen unter `api/v1/warehouse/`)

| Paket | Name und Signatur | Recht | Route |
|---|---|---|---|
| L2 | `GetLocationTree : IQuery<IReadOnlyList<LocationNodeDto>>` – Orte 1–6 im Sichtbereich mit `LocationNodeDto(Guid Id, Guid? ParentId, StorageLocationKind Kind, string Label, bool IsCheckedIn, bool HasContent, uint Version)` | `stock.view` | `GET locations/tree` |
| L2 | `ListLocationContent(Guid Id) : IQuery<IReadOnlyList<ContentRowDto>>` – `ContentRowDto(string RowKind /* location, stock, occupancy */, Guid Id, Guid? LocationId, Guid? ItemId, string Name, decimal? Quantity, int? OrderNumber, string CustomerName, DateTimeOffset? StoredSince)` | `stock.view` | `GET locations/{id}/content` |
| L2 | `GetLocation(Guid Id) : IQuery<LocationDetailDto>` (Felder 3.1, Freigaben mit Namen, Summen R-L08, `CanEditFlags`) | `stock.view` | `GET locations/{id}` |
| L2 | `CreateLocation(StorageLocationKind Kind, Guid? ParentId, StorageLocationData Data) : ICommand<Guid>` · `UpdateLocation(Guid Id, uint ExpectedVersion, StorageLocationData Data) : ICommand` · `RenameLocation(Guid Id, uint ExpectedVersion, string Name) : ICommand` · `MoveLocation(Guid Id, uint ExpectedVersion, Guid? TargetParentId) : ICommand` · `SetLocationShares(Guid Id, uint ExpectedVersion, IReadOnlyList<Guid> DepartmentIds) : ICommand` (Administrator) · `DeleteLocation(Guid Id, uint ExpectedVersion) : ICommand` (`stock.delete`) | `stock.edit` | `POST locations`, `PUT locations/{id}`, `PUT locations/{id}/name`, `POST locations/{id}/move`, `PUT locations/{id}/shares`, `DELETE locations/{id}?version=` |
| L2 | `ListContainers(StorageLocationKind Kind, string? Search, int Page, int PageSize) : IQuery<PagedResult<ContainerRowDto>>` (Nummer, Name, im Lager, Vermietet, Länge, Breite, Höhe, Pfad) | `stock.view` | `GET locations/containers?kind=` |
| L2 | `SearchLocationOptions(…)`, `GetItemStock(…)`, `ReplaceLocationOccupancy(…)` ((Gesamtplan) entfällt), `GetWarehouseCapabilities` (6.5) | 6.5 | 6.5 |
| L3 | `ListItemSources(Guid ItemId) : IQuery<IReadOnlyList<LocationOptionDto>>` (Orte mit Bestand im Sichtbereich, R-L10) | `stock.view` | `GET bookings/item-sources?itemId=` |
| L3 | `ListIssueTasks(string? Search, int Page, int PageSize) : IQuery<PagedResult<IssueTaskDto>>` (`IssueTaskDto(Guid TaskId, long? DossierNumber, int OrderNumber, int TaskNumber, DateOnly DateFrom, string CustomerName)`) · `ProposeIssueLines(Guid TaskId) : IQuery<IReadOnlyList<BookingLineProposalDto>>` · `ProposeReturnLines(int OrderNumber, int TaskNumber) : IQuery<ReturnProposalDto>` (`ReturnProposalDto(Guid TaskId, bool IsReturnTask, IReadOnlyList<BookingLineProposalDto> Lines, IReadOnlyList<string> Notes)`) mit `BookingLineProposalDto(Guid ItemId, decimal Quantity, Guid? SourceLocationId, Guid? TargetLocationId, string OrderTaskText, Guid? OrderId, Guid? TaskId, Guid? PositionId)` | `stock.view` | `GET bookings/issue-tasks`, `GET bookings/issue-tasks/{taskId}/lines`, `GET bookings/return-lines?orderNumber=&taskNumber=` |
| L3 | `BookStock(Guid BookingId, BookingMode Mode, DateOnly? ValueDate, bool IsReturn, IReadOnlyList<StockBookingLineInput> Lines) : ICommand<StockBookingResult>` (Datensätze `StockBookingLineInput`, `StockBookingResult` aus L1, 8.3); ruft `IStockBookingService` mit `Origin = Mask` | `stock.edit` | `POST bookings` |
| L3 | `StockBookingService : IStockBookingService` (Vertrag L1, 8.3; 6.6; auch von L5 benutzt; `SkipScopeCheck` nur für Inventur und Scanner) | – | – |
| L3 | `SyncWarehouseMovements(int Take = 500) : ICommand<SyncResult>` (`SyncResult(int Orders, int Rejected, int Failed)`; (Gesamtplan) ohne `Rent`); Hintergrund `WarehouseSyncWorker` | Administrator | `POST bookings/sync` |
| L5 | `SearchInventoryRuns(Guid? DepartmentId, string? Name, DateOnly? Date, int? Status, int Page, int PageSize) : IQuery<PagedResult<InventoryRunRowDto>>` · `GetInventoryRun(Guid Id) : IQuery<InventoryRunDto>` (Kopf, Vergleich, Zeilen; Zählungen geblättert über `ListInventoryCounts(Guid RunId, int Page, int PageSize)`) | `inventory.view` | `GET inventories`, `GET inventories/{id}`, `GET inventories/{id}/counts` |
| L5 | `CreateInventoryRun(string Name) : ICommand<Guid>` · `RenameInventoryRun(Guid Id, uint ExpectedVersion, string Name)` · `AddInventoryCount(Guid RunId, Guid LocationId, Guid ItemId, decimal Quantity, string? SerialNumber) : ICommand<Guid>` · `RemoveInventoryCount(Guid RunId, Guid CountId)` · `CompressInventoryRun(Guid Id, uint ExpectedVersion)` · `BookInventoryCorrections(Guid Id, uint ExpectedVersion, IReadOnlyList<InventoryCorrectionInput> Corrections) : ICommand<StockBookingResult>` mit `InventoryCorrectionInput(Guid LocationId, Guid ItemId, decimal? CorrectedQuantity)` | `inventory.edit` | `POST inventories`, `PUT inventories/{id}/name`, `POST inventories/{id}/counts`, `DELETE inventories/{id}/counts/{countId}`, `POST inventories/{id}/compress`, `POST inventories/{id}/book` |
| L6 | `BuildWarehouseList(WarehouseListKind Kind, WarehouseListFilter Filter) : IQuery<WarehouseListPdf>` mit `WarehouseListKind { Journal = 1, RentOrders = 2, SalesOrders = 3, ItemAccount = 4, ItemStock = 5, BinLabels = 6 }`, `WarehouseListFilter(DateOnly? From, DateOnly? To, DateOnly? ValueDate, StockMovementKind? Kind, Guid? ItemId, Guid? CustomerId, int? OrderNumber, int? TaskNumber, Guid? DepartmentId, Guid? LocationId)`, `WarehouseListPdf(byte[] Content, string FileName, int PageCount)` (Muster `BuildDispositionList`) · `BuildBookingReceipt(Guid BookingId) : IQuery<WarehouseListPdf>` | `stock.view` | `POST lists/{kind}`, `GET lists/bookings/{bookingId}` |

Filter der Listen (aus den Parametern der Prozeduren, `SP/usp_RPLL_1514_GetWarehouseJournal.sql:3-12`,
`…GetItemAccountBalanceSheet.sql:3-12`, `…GetItemOnStock.sql:3-5`, `usp_WARE_LL_InitRentItemsPerDay.sql:3-7`):
Journal und Kontoblatt – Zeitraum, Art, Artikel, Kunde, Auftrag/Etappe, Bereich; Lagerbestand –
Stichtag; Bestelllisten – Zeitraum, Bereich; Etiketten – gewählter Ort und darunter (Pfad gross,
eine Zeile je Ort; QR-Code mit der Id des Orts erst mit VL-5). Daten über `IStockJournalReader`,
`IWarehouseTreeReader`, `IStockRepository` (L1) und P-L5. Eine Liste hat höchstens
`MaxListRows` = 5'000 Zeilen (Grenze von `PrintTable`); mehr → Fehler «Bitte Zeitraum oder Filter
einschränken» (Regel `warehouse.list.too_many_rows`). Spaltenbild nach den Prozeduren
(Layout-Dateien `.lst` liegen nicht vor, Annahme).

### 8.5 Oberfläche (Bausteine `web/src/components/ui/`, `docs/gestaltung/gestaltungsgrundlage.md` 4.1, Registerkarten 4.6)

Registerkarten heissen im Projekt `TabBar` mit `TabButton` (`web/src/components/ui/Tabs.tsx`; einen
Baustein `Tabs` gibt es nicht); Leisten `Toolbar` mit `ToolbarButton`, Bereiche `Screen`, `Split`,
`SidePane`, `MainPane`, `PaneTitle` (`Layout.tsx`), Baumeinträge `TreeItem`.

**«Lager» (L2 Seite `web/src/features/warehouse/structure/WarehousePage.tsx`, L3 Reiter, L6 Dialog).** `Screen` → `Toolbar` («Neu» als Menü mit den sechs
Arten in der Reihenfolge des Originals, Eigenschaften, Umbenennen, Löschen, Drucken, Aktualisieren;
Baumansicht, Expandieren, Kollabieren) → `Split`: `SidePane` `w-80` mit Baum (`TreeItem`, Einrückung
je Ebene, Sinnbild je Art, Ziehen mit Zeiger-Ereignissen ohne neue Abhängigkeit) → `MainPane`: oben
Inhaltsliste (`Table singleLine`: Name Rest, Menge `w-20` rechtsbündig, Auftrag `w-24`, Kunde `w-48`,
«LD Cre.-Datum» `w-28`; 30 % der Höhe, mindestens 4 Zeilen), darunter `TabBar` «Container»,
«Palettenplatz/Liftvan», «Artikel-Lagerung» (die zwei Listen mit Leiste «Hinzufügen», Blättern
über `Pager`, Suchfeld). Rechnung bei 1280 × 760: Seitenspalte 320 px, Hauptteil
rund 940 px; Erfassung im Reiter «Artikel-Lagerung» in drei Zeilen mit Beschriftung über dem Feld:
(1) Artikelgruppe 200 · Artikelkategorie 200 · Artikel* 380 · Menge* 120, (2) Quelle* 460 · Ziel* 460
(Pfade enden mit «…», ganzer Text als Titel), (3) Bestellung 300 (nur lesen) · Beschreibung* Rest;
je Unterreiter nur die Felder und Spalten nach 2.1 (einlagern: Ziel; auslagern: Quelle, Bestellung;
umlagern: Quelle, Ziel; frei werdende Breite nimmt das verbleibende Feld);
darüber die Leiste mit Valuta (neu, Feld statt Dialog) und den vier Knöpfen; darunter die Leiste
der Liste («Einträge entfernen», Anzahl) und die Liste
(`Table singleLine`: Artikel, Bestellung `w-32`, Quelle, Ziel, Menge `w-20` als Zahlenfeld,
Beschreibung; Zeichen für gültig/ungültig `w-8`) und rechts unten der Knopf mit dem Titel des
Unterreiters. Höhe: 3 × 56 +
Leisten 3 × 32 + Liste ≥ 4 Zeilen + Knopf ≈ 420 px – passt unter die Inhaltsliste. Die Spalte «Menge
(Rücknahme)» entfällt (W-L18). Gemeinsamer Typ zwischen L2 und L3:

```ts
// web/src/features/warehouse/structure/warehouseTypes.ts (L2)
export type LocationKind = 1 | 2 | 3 | 4 | 5 | 6
export interface WarehouseNodeRef { kind: LocationKind | 'stock' | 'occupancy'; locationId: string; itemId?: string; quantity?: number; path: string }
// web/src/features/warehouse/bookings/ItemStorageTab.tsx (L3)
export interface ItemStorageTabProps { selectedNode: WarehouseNodeRef | null; droppedNode: WarehouseNodeRef | null; onBooked: () => void }
export function ItemStorageTab(props: ItemStorageTabProps): JSX.Element
// web/src/features/warehouse/print/WarehousePrintDialog.tsx (L6)
export function WarehousePrintDialog(props: { open: boolean; onClose: () => void; locationId?: string }): JSX.Element
```

**«Lager Inventur» (L5, `web/src/features/warehouse/inventory/WarehouseInventoryPage.tsx`).** `Screen` → `Toolbar` (Neu, Suchen, Aktualisieren) → Kopf mit Bezeichnung (`PaneTitle`)
und Status → Leiste «Speichern» (Korrekturen verbuchen), «Inventardaten komprimieren», «Bezeichnung
ändern», neu «Zählung erfassen» → `TabBar` mit den drei Reitern (`Table singleLine`; im Vergleich die
Korrektur als Zahlenfeld `w-36`, Artikel Rest, Mengen `w-28`, Lagerort `w-[22rem]`). Beim Öffnen
leer mit Hinweis «Inventur suchen oder neu anlegen»; Suchen als `Dialog` mit den Feldern und der
Trefferliste des Originals (Titel richtig «Inventur suchen»).

`screens.tsx`: `['Warehouse', { component: WarehousePage }]`,
`['WarehouseInventory', { component: WarehouseInventoryPage }]` (Zeilen von L2 und L5). Die Aufrufe der Schnittstelle liegen – anders als bei der Disposition
(`web/src/features/disposition/api/`), damit sich die Ordner nicht überschneiden – im Ordner des
Pakets: `structure/structureApi.ts` (L2), `bookings/bookingsApi.ts` (L3), `inventory/inventoryApi.ts`
(L5), `print/printApi.ts` (L6), je über `web/src/lib/api.ts`. Status-Bezeichnungen der
Auftragspositionen über `web/src/lib/orderStatus.ts`, Auftragsnummern über `web/src/lib/orderNumber.ts`.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-L01 | Lager, Inventur | Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen, Alle auswählen, «Editor öffnen», Menü «Ansicht» (`XW:1095-1118`, `XI:354-377`) | Funktionen des Browsers bzw. des Fensters (Reg. D-007, D-020) | vorgesehen |
| W-L02 | Lager | `xsWarehouseManagerExt`, `ReorderWarehouseDialogExt`, `usp_WARE_GetWarehouseFloorRackByParent` | In Welti nicht verwendet, Prozedur fehlt (A16 3) | vorgesehen |
| W-L03 | Lager | Kopieren mit Ctrl, `CopyString`, `HasWarehouseAccess`, `ItemStorageItemList_Leave`, Umbenennen in der Inhaltsliste | ohne Wirkung bzw. Aufrufer (A16 2.6, 2.7, 2.9) | vorgesehen |
| W-L04 | Lagerort | «Verfügbar (total)», «Belegt (total)», Fach «Volumen (belegt)» | Kein Schreiber, keine Rechnung (A16 2.10); Gestelle, Fächer, Volumen werden berechnet (R-L08) | vorgesehen |
| W-L05 | Lagerort | `strState`, `strAbbr`, `strRemarks`, Palettenzahl, Fachmasse | nicht in der Welti-Maske (A16 2.6) | vorgesehen |
| W-L06 | Container/Liftvan | «Transfer (Kran)» und Datum; `usp_CRANE_*` | Prozeduren fehlen überall (A08 3.5) | vorgesehen |
| W-L07 | Bestand | `decQtyReserved`, `intRentAcountID` | nur 0 geschrieben (`SP/usp_WARE_SaveSimpleStorage.sql:226-237`) | vorgesehen |
| W-L08 | Artikel | gespeicherte Zähler `tblItem.decQtyTotal`, `decQtyAtCustomer`; `usp_ITEM_SyncItemQtyWith*` | fehlerhaft geführt (F-L09); Bestand aus dem Lager, beim Kunden aus dem Mietkonto | vorgesehen |
| W-L09 | Buchen | Druckwarteschlange `xst_PrintServiceQueue` je Einlagerung («Lager\Smart Device Journal», `BL:74`, `:141`; Abarbeitung unbekannt, A08 3.1) | Buchungsbeleg auf Verlangen (L6, Annahme) | vorgesehen |
| W-L10 | Buchen | Dialog «Valuta» in der Geschäftslogik | Feld in der Maske | vorgesehen |
| W-L11 | Buchen | Trigger-Abschaltung über `xst_TriggerExecution` (`SP/usp_WARE_SaveNewOrderDetail.sql:40`, `:240`) | kein Trigger im Nachbau | vorgesehen |
| W-L12 | Buchen | zweite Position im Referenzauftrag eines anderen Dossiers (`SP/usp_WARE_SaveNewOrderDetail.sql:149-235`) | Kopie in einen anderen Bereich nicht gebaut (Reg. C-048) | vorgesehen |
| W-L13 | Inventur | Ankreuzspalte «Vergleich», `decUpdatedQty`, `GetRentAccountSelectList`, `dlgGoods`/`BookRentAccountDetail`, Drucken, Menü «Speichern» (gesperrt) und «Löschen» | ohne Wirkung oder nicht definiert (`XI:70`, `:133`, `:348`, `:350`, `:363`, `:415`) | vorgesehen |
| W-L14 | Lager | sieben ausgeblendete Suchfelder und «Zurücksetzen» im Dialog «aus Auftrag übernehmen» | `visible="false"` (`XW:670-687`, `:708`); ersetzt durch ein Suchfeld | vorgesehen |
| W-L15 | Lager | «Zurück», «Vorwärts», «Übergeordnet» der Baumleiste | `visible="false"` (`XW:1146-1148`) | vorgesehen |
| W-L16 | Container/Liftvan | `intCompDepID` | nicht in der Maske; Freigaben übernehmen die Rolle | Kandidat |
| W-L17 | Baum | Zählung der Seriennummern | im Original auskommentiert (A16 10) | vorgesehen |
| W-L18 | Buchen | Spalte «Menge (Rücknahme)» | sichtbar nur im Einlagern nach «aus Auftrag übernehmen» (`WM:2686-2694`, sonst ausgeblendet `:1041-1094`); sie überschreibt dort «Menge» (`SP/usp_WARE_SaveSimpleStorage.sql:103`, `:230`, `:256`, `:666`); eine Menge je Zeile genügt (R-L33) | vorgesehen |
| W-L19 | Lager | Speichern-Knopf, Speichern beim Schliessen (`XW:71-86`, `:519-534`) | jede Änderung wird mit ihrem Befehl gespeichert (A-L04) | vorgesehen |

### 9.2 Abweichungen (Korrekturen und Schutz)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-L01 | Modell | sechs Stammtabellen, polymorphe Zuordnung, −1/−9 | ein Lagerort-Modell mit Art, Ort und «im Lager» | vorgesehen |
| A-L02 | Modell | Bestand als Baumknoten Typ 7 | eigene Tabelle; der Baum zeigt ihn weiter | vorgesehen |
| A-L03 | Rechte | Bereichssicht nur beim Laden | Server prüft Sicht, Admin-Felder, Buchungsorte | vorgesehen |
| A-L04 | Struktur | Änderungen gesammelt, «Speichern»; Doppelklick «Neuordnen» | Befehl je Änderung; «Verschieben nach…» nur für Orte | vorgesehen |
| A-L05 | Umlagern | Aus- und Einlagerung mit Hilfszeilen, die wieder gelöscht werden | eine Bewegung | vorgesehen |
| A-L06 | Journal | Koordinaten nur für Fächer | Ort und Pfad je Bewegung (F-L16) | vorgesehen |
| A-L07 | Lagerhaus | Summenfelder ohne Schreiber | berechnet (R-L08) | vorgesehen |
| A-L08 | Verbund | Auftrag und Mietkonto in derselben Datenbanktransaktion | Nachmeldung mit Abgleich (V S-2) | vorgesehen |
| A-L09 | Übernahme, Berichte | ganzes Journal; Bestand am Stichtag aus der Summe des Journals | Journal ab 2020 (Annahme wie C-044, C-067); Stichtag rückwärts vom heutigen Bestand (R-L50) | vorgesehen |
| A-L10 | Status | Maske setzt nur die Position (fest 21), der Scanner auch die Etappe | Position und Etappe angehoben | vorgesehen |
| A-L11 | Auslagern | je weitere Zeile eine neue Position; Ersatzartikel überschreibt still | summiert; Ersatz nach R-L30 (Annahme) | vorgesehen |
| A-L12 | Inventur | Zählung nur per Scanner | zusätzlich Zählung von Hand (neu) | vorgesehen |
| A-L13 | Inventur | Vergleich unvollständig, Korrektur auf 0 unmöglich, nur einmal komprimieren | R-L42 bis R-L44 | vorgesehen |
| A-L14 | Druck | «Lagerfach Etiketten» nicht lauffähig | aus eigenen Daten; QR-Code mit der Id des Orts, sobald VL-5 besteht | vorgesehen |
| A-L15 | Mietkonto | Buchung direkt | Port; ohne Mietkonto vorgemerkt und nachgeholt | vorgesehen |
| A-L16 | Belegung | Pseudoknoten der Lade-Prozedur | abgeleitete Zeilen, aus der Übernahme, später vom Kundenlager | vorgesehen |
| A-L17 | Buchen | stille Abbrüche, Kürzungen, falsche Mengen (F-L01 bis F-L15, F-L33) | Meldungen je Zeile, Berichtigungen nach 4.5 | vorgesehen |
| A-L18 | Inventur, Listen | Suchdialog, Journalspalte, «Bezeichnung ändern», Stichtagsbestand fehlerhaft (F-L30 bis F-L32, F-L34) | berichtigt nach 4.5 | vorgesehen |

Die Pakete tragen W-L und A-L bei der Zusammenführung ins Register ein (Abschnitte A und D).

---

## 10. Fragen an den Auftraggeber

(Gesamtplan 6) Zusammengeführt mit den übrigen Entwürfen: Frage 1 ist dort G-2 und G-3, Frage 2 ist G-8.

| Nr. | Frage | Warum | Vorläufige Annahme |
|---|---|---|---|
| 1 | Wird im ERP-Lager heute mit Handscannern gebucht (Programm «XSStockSD» bzw. ein neuerer Stand mit den Prozeduren `SDsp2_*`), und wenn ja, für Auslagerung auf Auftrag, Rücknahme und Inventur? | Die Scanner schreiben Lagerjournal, Seriennummern (3,3 Mio. Bewegungen) und setzen Status 21; ohne Ersatz setzt nach der Umstellung nur noch die Maske Status 21, und Seriennummern fehlen. | Ja; eigenes Paket «Lager-Scanner» nach diesem (API statt Datenbankzugriff, Anmeldung der Geräte, Seriennummern), angedockt an 6.6. Bis dahin bucht die Maske; die Grenzen der Rechnung bleiben auf 15 (VL-3 erst, wenn die Lagerbuchung im Alltag läuft), sonst würden Verkauf und Miete ohne Lagerbuchung nicht mehr fakturierbar. |
| 2 | Wird die «Lager Inventur» gebraucht? Im Altsystem bestehen 6 Läufe mit 2'970 Zählungen, aber keine einzige komprimierte Zeile (`TBL/tblWarehouseInventoryDetail.sql:2`) – verbucht wurde nie. | Bestimmt, ob L5 jetzt gebaut wird und ob von Hand gezählt werden soll. | Wird nachgebaut, mit Zählung von Hand; Scanner-Zählung mit Frage 1. |

### 10.1 Annahmen, bei der Abnahme zu bestätigen

- Auslagerung über die Maske nur für Positionen im Status 20 (Rüstschein gedruckt), wie Original.
- Ersatzartikel nach R-L30; Aufteilung bei gleichem Artikel entfällt.
- Lagerjournal ab 2020 (wie Offerten und Rechnungen).
- Buchungsbeleg auf Verlangen statt automatischer Druck je Buchung.
- Benutzer ohne Bereich sehen alle Lager (wie Original).
- Belegung durch Kundengüter aus der Übernahme, bis das Kundenlager gebaut ist.
- WMS als eigener Entwurf im Modul `Helios.Modules.Warehouse`.
- Container- und Liftvan-Listen zeigen allen alle (wie Original); ändern nur im Sichtbereich (R-L05).
- Eine Menge je Buchungszeile; «Menge (Rücknahme)» entfällt (W-L18, R-L33); Korrektur einer
  Rücknahme (negative Menge) nur für Mietartikel.
- «Artikel Lagerbestand»: Nummerngrenze «4000» als Einstellung; Stichtag = Ende des Tages (R-L50).
- Lagerfach-Etiketten zuerst ohne QR-Code (VL-5).
- Übernahme: «Rücknahme» im Journal = Einlagerung mit Positionsbezug oder Text «Rücknahme auf
  Auftrag» (7).

### 10.2 Nicht gelesen oder offen geblieben

- Spaltenbild der sechs Drucklisten (List-&-Label-Dateien liegen nicht vor); Aufbau von
  `usp_RPLL_1514_GetItemAccountBalanceSheet` und `…GetWarehouseJournal` nur in den Köpfen gelesen.
- Scanner-Programm «XSStockSD» und `SDsp_*`/`SDsp2_*` nur in Köpfen und Ausschnitten; Bedeutung der
  Seriennummer-Status im ERP.
- Verhalten des Rahmens bei `getDate` eines nicht angekreuzten Datumsfelds (F-L30) und beim
  Löschen neu angelegter Zeilen (F-L33): aus dem Code nicht entscheidbar.
- Verteilung der Daten (Firmen, Status, Anteil Scanner am Journal, offene Positionen im Status 20):
  ohne Datenbank nicht prüfbar; der Bericht der Übernahme liefert die Zahlen.
- WMS-Stand der Maske «Lager» (`output/sys/XS_WMS_SYS_Welti/contexts/Warehouse.resolved.xml`) nur
  über A25 3.4.
- Mietkonto und Kundenlager: nur, soweit Lager-Prozeduren sie schreiben; ihre Masken haben eigene
  Entwürfe.
