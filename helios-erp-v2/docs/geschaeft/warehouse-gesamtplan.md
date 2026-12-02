# Gesamtplan Modul `Helios.Modules.Warehouse` (Lager, Mietkonto, Kundenlager) mit Materialschein

Stand: 26.11.2026. Zusammenführung der vier unabhängig entstandenen Entwürfe für das Modul Lager und die
Materialschein-Masken des Auftrags; geprüft gegen das gebaute Gerüst (`src/Modules/Helios.Modules.Warehouse/**`),
den Auftrag und die gebaute Rechnung (`src/Modules/Helios.Modules.Invoice/**`, Port P-R10). Am selben Tag gegengeprüft
gegen die Entwürfe, das Register (Abschnitt C) und den Code; Berichtigungen G-W22 bis G-W25.

**Vorrang.** Dieser Gesamtplan geht den Einzelentwürfen vor: `lager-entwurf.md` (`LE`), `mietkonto-entwurf.md`
(`ME`), `kundenlager-entwurf.md` (`KE`) und – soweit er das Lager berührt – `materialschein-entwurf.md` (`MS`).
Verbindlich sind hier der Aufbau des Moduls (1), das Eigentum der Tabellen (2), die Ports und Verträge (3), der
Paketzuschnitt mit den Wellen (4), die Reihenfolge der Übernahme (5) und die Fragen (6). Fachregeln (Abschnitte 4
der Entwürfe), Datenmodelle und Signaturen der Entwürfe gelten weiter, soweit dieser Plan sie nicht ausdrücklich
ändert; die geänderten Stellen tragen in den Entwürfen den Vermerk «(Gesamtplan)» (Liste in 7). Über allem stehen
weiterhin der Vertrag (`geschaeftskern-vertrag.md`, `V`) für die Mechanik zwischen Modulen und `_auftrag-bau.md`.

**Kürzel.** `RE` = `rechnung-entwurf.md`. Pfade relativ zu `helios-erp-v2/`:

| Kürzel | Pfad |
|---|---|
| `W/` | `src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.` – danach die Schicht (`Domain/`, `Application/`, `Infrastructure/`, `Api/`) |
| `O/`, `IT/`, `IN/` | `src/Modules/Helios.Modules.Order/Helios.Modules.Order.`, `src/Modules/Helios.Modules.Item/Helios.Modules.Item.`, `src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.` |
| `I/` | `src/Helios.Api/Integration/` |
| `TW/`, `TO/`, `TIT/`, `TI/` | `tests/Helios.Modules.Warehouse.Tests/`, `tests/Helios.Modules.Order.Tests/`, `tests/Helios.Modules.Item.Tests/`, `tests/Helios.Api.Tests/Integration/` |
| `IMP/` | `tools/Helios.LegacyImport/` |
| `WEB/` | `web/src/features/` |

Inhalt: 1 Aufbau · 2 Eigentum und Widersprüche · 3 Schnittstellen · 4 Bauwellen · 5 Übernahme · 6 Fragen ·
7 Änderungen an den Entwürfen.

---

## 1. Aufbau des Moduls

### 1.1 Entscheid: ein Modul, ein Schema, ein Kontext

**Ein Modul `Helios.Modules.Warehouse`, ein Schema `warehouse`, ein `WarehouseDbContext`** (vorhanden,
`W/Infrastructure/Persistence/WarehouseDbContext.cs`). Alle Bereiche – Lagerkern, Artikellager mit Inventur,
Mietkonto, Kundenlager, später WMS – liegen darin; jeder Befehl speichert genau einmal.

Gründe:

1. Zwei Buchungen müssen atomar sein: Lagerbewegung mit Mietkonto (LE R-L28, R-L33; ME 3.0 Grund 2) und Gut mit
   Güterjournal, Lagermiete-Zeile und Belegung (KE R-KL-16, R-KL-19). Mehrere Kontexte bräuchten eine
   übergreifende Transaktion, die es im Projekt nicht gibt.
2. Die Bereiche teilen Daten: den Lagerortbaum (Lager, Kundenlager, WMS) und das Mietkonto beider Arten
   (Art 1 Miete aus dem Lager, Art 2 Lagermiete aus dem Kundenlager; ME 3.0, KE 3.1).
3. Das Gerüst steht und ist eingebunden: vier Projekte, Kontext mit Schema und Migrationstabelle, Registrierung
   `AddWarehouseInfrastructure` (`W/Infrastructure/DependencyInjection.cs`), Verweise im Host
   (`src/Helios.Api/Program.cs:1`, `:44`, `:66`) und in der Übernahme (`IMP/Program.cs:1`, `:154`), Testprojekt
   (verweist bisher nur auf Domain und Application). Der Kontext findet die Konfigurationen in seiner Assembly;
   neue Tabellen brauchen keine Änderung am Kontext.

Verworfen: je Bereich ein eigener Kontext (bricht Grund 1) und je Bereich ein eigenes Modul (jede Lagerbewegung
über eine Modulgrenze mit Nachmeldung statt Atomarität; zweites und drittes Gerüst).

**Folge:** Zwischen den Bereichen gibt es **keine Ports und keinen Aufruf über `ISender`**. Ein Befehl, der über
`ISender` einen weiteren Befehl schickt, speichert dabei alle Kontexte
(`src/Helios.Shared/Helios.Shared.Application/Behaviors/UnitOfWorkBehavior.cs`) – auch die halbe Buchung des
Aufrufers. Die Bereiche rufen einander über die modulinternen Verträge aus 3.3, die verfolgte Entitäten ändern
und nicht speichern. Ports gibt es nur zu anderen Modulen (Vertrag Abschnitt 1).

### 1.2 Bereiche, Ordner und Namensräume

Namensraum = Ordner: `Helios.Modules.Warehouse.<Schicht>.<Ordner>` (z. B. `…Domain.Locations`,
`…Application.Rental.Common.Ports`, `…Application.CustomerStorage.Storage`). `Application/Common/` ist
modulgemeinsam und gehört dem Lagerkern.

| Schicht | Lagerkern (modulgemeinsam) | Lager-Teile | Mietkonto `Rental` | Kundenlager `CustomerStorage` |
|---|---|---|---|---|
| `W/Domain/` | `Locations/`, `Stock/`, `Inventory/`, `Occupancy/`, `Rules/`, `Counters/` | – | `Rental/` (mit `Rules/`) | `CustomerStorage/` (mit `Rules/`) |
| `W/Application/` | `Common/` (mit `Ports/`, `Bookings/`) | `Structure/`, `Bookings/`, `Inventory/`, `Printing/` | `Rental/Common/` (mit `Ports/`), `Rental/Accounts/`, `Rental/Printing/`, `Rental/Integration/`, `Rental/Jobs/`, `Rental/Transfers/`, `Rental/Ledger/` | `CustomerStorage/Common/` (mit `Ports/`), `CustomerStorage/Storage/`, `…/Goods/`, `…/Corrections/` |
| `W/Infrastructure/` | `Persistence/Stock/` | `Bookings/` | `Persistence/Rental/`; `Rental/<Teil>/` (Lesespeicher, Läufe) | `Persistence/CustomerStorage/`; `CustomerStorage/<Teil>/` (Lesespeicher) |
| `W/Api/` | – | `Structure/`, `Bookings/`, `Inventory/`, `Printing/` | `Rental/Accounts/`, `Rental/Transfers/`, `Rental/Ledger/` | `CustomerStorage/Storage/`, `CustomerStorage/Goods/` |
| `I/Warehouse/` | `WarehouseIntegrationRegistration.cs`, `Core/` | `Orders/`, `Printing/` | `Rental/` (dazu `I/Invoice/Rental/`) | `CustomerStorage/` |
| `WEB/warehouse/` | – | `structure/`, `bookings/`, `inventory/`, `print/` | `rentaccounts/`, `renttransfer/` | `customer-storage/` |
| `TW/` | `Domain/`, `Persistence/` | `Structure/`, `Bookings/`, `Inventory/`, `Printing/` | `Rental/<Teil>/` | `CustomerStorage/<Teil>/` |
| Tabellen | `storage_locations`, `storage_location_shares`, `stock_balances`, `stock_movements`, `inventory_runs`, `inventory_counts`, `inventory_lines`, `location_occupancies`, `warehouse_counters` | – | `rent_*` | `customer_goods`, `customer_goods_journal`, `customer_storage_positions` |
| Rechte | – | `warehouse.stock`, `warehouse.inventory` | `warehouse.rentaccounts` (mit `.manage`), `warehouse.renttransfer` | `warehouse.customerstorage`, `warehouse.goods`, `warehouse.goodscorrections` |
| Routen `api/v1/warehouse/…` | – | `locations`, `stock`, `capabilities`, `bookings`, `inventories`, `lists` | `rent-accounts`, `rent-transfers`, `rent-project-bookings` | `customer-storage`, `goods`, `goods-corrections` |

**WMS** (später, eigener Entwurf; LE 6.7, KE 3.2): Bereich `Wms` mit `…/Wms/` in jeder Schicht,
`I/Warehouse/Wms/`, `WEB/warehouse/wms/`, Rechte `warehouse.wms…`; baut auf Lagerort, Bestand, Bewegung und
`IStockBookingService`. Er muss vor der Einführung stehen, weil das heutige WMS direkt in die ERP-Datenbank
schreibt und Helios ohne Parallelbetrieb umstellt (KE 3.2 Punkt 5).

**Erlaubte Abhängigkeiten im Modul** (ohne Port): Kundenlager → Lagerkern (Orte, Baum, Sichtbereich, Belegung,
Zähler, modulweite Ports) und → Mietkonto (Konto, Zeile, Repositories); Lager-Buchungen → Mietkonto
(`IRentLedger`); Mietkonto → modulweite Ports und Zähler. Nicht umgekehrt: Das Mietkonto kennt weder Lagerorte
noch Güter, der Lagerkern kennt die Kundengüter nur als Belegung.

**Gemeinsame Dateien** (ändert nur der Koordinator; die Pakete melden die Zeilen im Bericht):
`W/Infrastructure/DependencyInjection.cs`, `W/Infrastructure/Persistence/WarehouseDbContext.cs`, die Migrationen,
`I/IntegrationRegistration.cs`, `I/Invoice/InvoiceIntegrationRegistration.cs`,
`I/Warehouse/WarehouseIntegrationRegistration.cs` (nach W1), `O/Infrastructure/DependencyInjection.cs`,
`O/Infrastructure/Persistence/Orders/OrderFoundationRegistration.cs` (Ersatz-Umsetzungen des Auftrags),
`…SystemAdmin.Application/Navigation/MenuCatalog.cs`, `web/src/app/screens.tsx`, `IMP/Program.cs`,
`src/Helios.Api/appsettings.json`, `src/Helios.Shared/Helios.Shared.Printing/PrintingServiceCollectionExtensions.cs`,
die Projektdateien (`TW/Helios.Modules.Warehouse.Tests.csproj` erhält **vor W1** einmal die Verweise auf
`…Warehouse.Infrastructure` und `IMP/Helios.LegacyImport.csproj`, Muster `tests/Helios.Modules.Invoice.Tests`; G-W24) und ab W3
`WEB/warehouse/structure/WarehousePage.tsx` (zwei Einsatzstellen, 4.4).

**Registrierung.** Jeder Kern registriert sich selbst: `AddWarehouseStockPersistence()` (LK),
`AddRentalPersistence()` (MK), `AddCustomerStorageFoundation()` (KK) – je mit Repositories, Lesern, Zählern und den
`TryAddScoped`-Ersatz-Umsetzungen seiner Ports; die Teile melden ihre `Add…()`-Zeile für `DependencyInjection.cs`.
Im Host ruft `AddHeliosWarehouseIntegration(configuration)` (Datei von LK) die Registrierungen der Bereiche auf
(`AddWarehouseRentalIntegration(configuration)` von MV, `AddWarehouseCustomerStorageIntegration()` von KV) und
trägt die Adapter von LK, LB und LD ein; `IntegrationRegistration.cs` erhält nur
`services.AddHeliosWarehouseIntegration(configuration);`.

**Migrationen** des `WarehouseDbContext`: eine je Welle durch den Koordinator (W1: Tabellen von LK und MK; W2:
Kundenlager). Auftrag: eine Migration in W2 (`order_warehouse_deliveries`, zwei Indizes). Materialschein: keine.

---

## 2. Eigentum je Tabelle und Aggregat

### 2.1 Tabellen

«Legt an» = Paket mit Entität, Konfiguration und Repository; «schreibt» und «liest» = Pakete, die sie benutzen.
Kein Paket ändert eine Klasse eines anderen Pakets; fehlt eine Methode, nennt es sie im Bericht.

| Tabelle (Schema `warehouse`) | Aggregat / Entität | legt an | schreibt | liest |
|---|---|---|---|---|
| `storage_locations`, `storage_location_shares` | `StorageLocation` mit `StorageLocationShare` (LE 3.1) | LK | LS (Befehle LE 8.4 «L2»), LU (Übernahme) | LS, LB, LD, LN; Kundenlager über `IWarehouseTreeReader` und `SearchLocationOptions`; später WMS |
| `stock_balances` | `StockBalance` (LE 3.2) | LK | nur `IStockBookingService` (Umsetzung LB; aufgerufen von LB, LN, später Scanner); LU | LS (Baum, Inhalt, `GetItemStock`), LB, LN, LD |
| `stock_movements` | `StockMovement` (LE 3.3), nur anhängen | LK | `IStockBookingService` (LB); `OrderSync`/`SyncNote` nur der Abgleich (LB); LU | LB (Beleg, Abgleich), LD (Journal, Kontoblatt, Stichtag) |
| `inventory_runs`, `inventory_counts`, `inventory_lines` | `InventoryRun` (LE 3.4) | LK | LN; LU | LN |
| `location_occupancies` | `LocationOccupancy` (LE 3.5) | LK | **nur das Kundenlager**: KS und KG über `IOccupancyWriter` (KK), KV (Übernahme Schritt 3) | LS (Baum, Inhaltsliste, Löschsperre LE R-L04) |
| `warehouse_counters` | Zähler (3.3) | LK | je Schlüssel ein Bereich: `inventory-number` LN, LU; `rent-export-key` MA, MU; `goods-unique`, `goods-label:…` KS, KG, KV | dieselben |
| `rent_accounts` | `RentAccount` (ME 3.1) | MK | Art 1: MA (`IRentLedger`); Art 2: KS (`OpenStorageAccount`); MU (Übernahme beider Arten) | MM, MT, MA, KS, KG |
| `rent_account_lines`, `rent_journal_entries` | `RentAccountLine` mit `RentJournalEntry` (ME 3.2, 3.3) | MK | Art 1: MA (`IRentLedger`, Nachtläufe), MM (Buchung, schliessen, öffnen, Verkauf), MT (Umzug); Art 2: KS (Zeile anlegen, Buchung, schliessen, öffnen); beide Arten: MA (`ConfirmRentInvoiced`, Anzeigekopien ME R-27), MU (Übernahme) | MM, MA (Periodenquelle der Rechnung), MT, KS, KG |
| `rent_history_runs`, `rent_history_entries` | `RentHistoryRun` (ME 3.4) | MK | MA (Nachtlauf ME R-50 bis R-54), MU (`ConfirmRentProjectBookings`) | MU |
| `rent_transfers`, `rent_transfer_steps` | `RentTransfer` (ME 3.5) | MK | MT | MT |
| `customer_goods` | `CustomerGood` (KE 3.6) | KK | KS (ein-, um-, auslagern, KE R-KL-16), KG (Stamm, Transfer, Löschen), KV (Übernahme) | KS, KG |
| `customer_goods_journal` | `GoodsJournalEntry` (KE 3.6), nur anhängen | KK | KS; KG nur Valuta und Text (KE R-KL-42); KV | KS, KG |
| `customer_storage_positions` | `CustomerStoragePosition` (KE 3.6) | KK | KS (`OpenStorageAccount`), KV (Übernahme Schritt 2) | KS, KG |
| `orders.order_warehouse_deliveries` | `OrderWarehouseDelivery` im Auftrag (LE 6.4) | LZ | LZ (`RecordWarehouseDeliveries`) | LZ |
| `invoice.invoice_line_periods.rent_account_line_id` | Spalte der Rechnung (gebaut) | – | Rechnung; MU (`rent-links` füllt leere Verweise, ME 7.4) | Rechnung (Serie RE R-86), MV (`ListRentLineBillings`) |

### 2.2 Geteilte Tabellen von Mietkonto und Kundenlager

1. `RentAccount`, `RentAccountLine`, `RentJournalEntry` und ihre Repositories gehören MK. Das Kundenlager ruft
   ihre Methoden (`Create`, `Deliver`, `Return`, `Close`, `Reopen`), ändert die Klassen aber nicht.
2. Die Kontoart bestimmt, wer bucht: Art 1 nur die Mietkonto-Pakete (MA, MM, MT); Art 2 nur das Kundenlager
   (KS). Für beide Arten schreiben nur die Nachmeldung der Rechnung und das Nachführen der Anzeigekopien (MA)
   sowie die Übernahme (MU).
3. Die Maske «Mietkonto» zeigt und bucht nur Art 1 (ME R-20), die Maske «Kundenlager» nur die Art-2-Zeilen ihrer
   Lagermiete-Positionen (KE R-KL-10 bis R-KL-12). Dossier-Abschluss, Debitor-Sperre und Periodenquelle lesen
   beide Arten (ME R-30, R-43, R-44).
4. `RentAccountLine.Close` prüft keinen Saldo (KE R-KL-18); die Bedingung «Saldo > 0» der Maske «Mietkonto»
   (ME R-11) prüft der Befehl von MM. `Deliver` setzt bei Lagermiete-Zeilen ohne Journal den Beginn auf die Valuta
   (VK-1, KE 3.5; gebaut von MK).
5. Ein Befehl, eine Speicherung: Lagerbuchung = Bestand + Bewegung + Mietkonto; Güterbuchung = Gut + Güterjournal
   + Lagermiete-Zeile + Belegung.
6. `location_occupancies` gehört als Tabelle dem Lagerkern, ihr Inhalt dem Kundenlager (`Source = 2`, auch aus
   Schritt 3 der Übernahme `customer-goods`; der Wert 1 «Übernahme» aus LE 3.5 bleibt ungenutzt); der Lagerkern liest sie nur.

### 2.3 Widersprüche und Entscheide

| Nr. | Widerspruch | Entscheid | Begründung |
|---|---|---|---|
| G-W01 | Ordneransprüche: LE L1 beansprucht ganz `W/Domain/**`, `W/Infrastructure/Persistence/**`, `W/Application/Common/**`; ME M1 darin `Rental/**` und `Common/Ports/Rent*.cs`; ME M5 ganz `I/Warehouse/**`, wo LE `Core/`, `Orders/`, `Printing/` und KE `CustomerStorage/` anlegen (KE 8.0) | Ordner je Bereich und Teil nach 1.2; die Ports des Mietkontos in `W/Application/Rental/Common/Ports/` | gleichzeitige Pakete ohne gemeinsamen Ordner |
| G-W02 | Mietkonto-Buchung aus dem Lager: LE P-L2 als Port mit Nachmeldung und `RentSync` (LE 5, A-L08, A-L15) gegen ME 3.0 Grund 2 (atomar im Modul) mit den Befehlen `RecordRentDelivery`/`RecordRentReturn` (ME 6.2) | modulinterner Vertrag `IRentLedger` (3.3), gerufen in Schritt (b) der Lagerbuchung, dieselbe Speicherung. P-L2, `RentSync`, `NeedsRentSync`, `MarkRentSync`, `RentPending`, `GetWarehouseCapabilities.RentAccount` und die zwei Befehle entfallen. Lehnt das Mietkonto eine Zeile ab (Regeln `warehouse.rent.ledger.*`, Menge, Bezug; R-03 und R-05 lehnen nicht mehr ab), wird die ganze Buchung abgelehnt (LE R-L20) | ein Kontext (1.1); ein Befehl über `ISender` speichert die halbe Lagerbuchung mit; Nachmeldung bleibt nur zum Auftrag |
| G-W03 | Dieselben Nachschlage-Ports dreifach mit eigenen Namen und Datensätzen: LE P-L3 `IWarehouseNames`, P-L4 `IWarehouseItemCatalog`; ME `IRentCustomerDirectory`, `IRentOrganisation`, `IRentItemCatalog.GetManyAsync`, `IRentDossierDirectory.GetManyAsync`, `IRentPrintLayoutSource`; KE P-W2, P-W3, P-W5. LE hat für den Kopf der Drucklisten keinen Port (LE 6.2 nennt `GetEffectivePrintLayout` direkt) | drei modulweite Ports `IWarehouseNames`, `IWarehouseItemCatalog`, `IWarehousePrintLayoutSource` (3.1), gebaut mit ihren Adaptern von LK in W1 | ein Name, ein Adapter, eine Bündelung über 200 Ids (V K-6) |
| G-W04 | Belegung: LE füllt `location_occupancies` aus der eigenen Übernahme `warehouse-occupancy` und später über den Befehl `ReplaceLocationOccupancy` (LE 3.5, 6.5); KE schreibt sie in derselben Speicherung über das Repository und in Schritt 3 von `customer-goods`; beide Exporte schreiben `tblCustRentGoods.json` (KE 7.1) | nur das Kundenlager schreibt den Inhalt; `warehouse-occupancy`, sein Export und `ReplaceLocationOccupancy` entfallen; die Tabelle legt LK an | eine Quelle, atomar mit der Güterbuchung, kein überschriebener Export |
| G-W05 | LE-Export `warehouse-stock.tblItem.sql` (vier Spalten) überschriebe `tblItem.json` der Übernahme `items` (das Exportskript benennt nach der Tabelle) | entfällt; `warehouse-stock` liest den Vergleich mit `decQtyTotal`, `decQtyAtCustomer` aus `tblItem.json` von `items` (`IMP/exports/items.tblItem.sql:52-53`) | die Übernahme `items` bliebe sonst beschädigt |
| G-W06 | VK-1: KE K1 ändert nach M1 die fremde Datei `W/Domain/Rental/RentAccountLine.cs` | MK baut VK-1 gleich mit (Test in `TW/Rental/Domain/`) | keine fremde Datei; die Regel gehört zur Zeile |
| G-W07 | Konto schliessen: ME R-11 verlangt Saldo > 0, KE R-KL-18 schliesst ohne Bedingung (beides wie im Original) | `Close` ohne Bedingung; R-11 im Befehl der Maske «Mietkonto» (2.2 Punkt 4) | beide Originale bleiben |
| G-W08 | Drei Zähler: LE `warehouse_counters` (`inventory-number`), KE eigene Tabelle `customer_goods_counters`, ME `IRentExportKeyCounter` «Sperre wie `InvoiceNumberCounter`» ohne Tabelle | eine Tabelle `warehouse_counters` (LK) mit `WarehouseCounterStore.ReserveAsync` (3.3); Schlüssel je Bereich | ein Vergabeweg, eine Anweisung, ein Test |
| G-W09 | Sichtbereich zweimal: LE `WarehouseAccess.GetScopeAsync` (Bereich unbekannt: nur das Recht entscheidet, LE R-L05 wie die Disposition), KE `ICustomerStorageAccess` (Ersatz: Nicht-Administratoren sehen nichts) | `WarehouseAccess` für alle Bereiche, Regel LE R-L05; `ICustomerStorageAccess` entfällt | ein Sichtbereich je Lagerort; der Adapter besteht ab W1, die Ersatz-Umsetzung wirkt nur in Tests |
| G-W10 | Administrator: ME aus dem Port (`RentUser.IsAdministrator` über `GetUserInvoiceFlags`), LE, KE und MS über das Recht `system.administrator` | Recht über `ICurrentUser.HasPermission` | Rechte prüft der Server (`_auftrag-bau.md`, Regel 7) |
| G-W11 | Negative Menge als «Korrekturbuchung einer Rücknahme» (LE R-L33, 3.3) gegen LE R-L20 (Menge > 0) und ME `Return` (Menge > 0) | entfällt in Maske und `IRentLedger`; negative Mengen nur aus der Übernahme; berichtigt wird im Mietkonto mit «Buchung» (ME R-07, R-08) | widerspruchsfrei, ohne neue Regel des Mietkontos |
| G-W12 | Paketkürzel M1 bis M4 (MS) und M1 bis M6 (ME) | neue Kürzel je Paket (4) | eindeutige Berichte und Verweise |
| G-W13 | Status 20: LE 3.7 beschreibt den gebauten Rüstschein (Verkauf, Miete und Lagermiete auf 20); MS N-01, V-01 berichtigen auf Material ohne Lagermiete und nur gedruckte Zeilen | MS gilt (Paket PS, W1); LE R-L27 liest ohnehin nur Art 1 und 3 ohne Lagermiete, keine Regeländerung im Lager | Fehler des Nachbaus, im Original richtig |
| G-W14 | LE L1 trägt seine Registrierungen direkt in `DependencyInjection.cs` ein, ME und KE über eigene `Add…()` | jeder Kern mit eigener Registrierung (1.2) | die gemeinsame Datei bleibt beim Koordinator |
| G-W15 | Lesespeicher mehrerer Pakete in einem Ordner (`…/Persistence/Rental/ReadStores/`: ME M2, M3, M4, M6; `…/Persistence/CustomerStorage/Reads/`: KE K3, K4 unter dem Ordner von K1); alle Controller in der Wurzel von `W/Api/` | `W/Infrastructure/<Bereich>/<Teil>/` und `W/Api/<Teil>/` (1.2) | Ordnerregel der Wellen |
| G-W16 | Beide neuen Indizes auf `order_positions` (LE 6.4, KE 6.2) gehören in `O/Infrastructure/Persistence/Orders/OrderTaskConfigurations.cs`; LE L4 und KE K2 laufen gleichzeitig | ein Paket LZ baut beide Indizes und die Abfragen beider Entwürfe im Auftrag | eine Datei, ein Paket |
| G-W17 | Einstieg im Host: KE `AddHeliosCustomerStorageIntegration()` in `IntegrationRegistration.cs`, LE und ME `AddHeliosWarehouseIntegration(configuration)`; LE L1 und ME M5 legen beide `WarehouseIntegrationRegistration.cs` an | eine Datei von LK; die Bereiche mit eigener Registrierung in ihrem Unterordner (1.2) | ein Eintrag im Host |
| G-W18 | Kurzname von P-W1 `customer_storage_orders` gegen die Regel «Portname ohne I in snake_case» (`_auftrag-bau.md`, Muster 2) | `customer_storage_order_directory` | Regel |
| G-W19 | KE 3.5 ruft `Deliver` und `Return` ohne den Parameter `movementId` der Signatur ME 8.3 | Aufruf mit `movementId: null` | die Signatur des Mietkontos gilt |
| G-W20 | Umstellung der Fakturierbarkeit auf 21 (LE VL-3) hängt in LE an Frage 1, in MS an Frage 2, in RE 8.6 am Lager | eine Frage G-2; Umstellung durch den Koordinator nach LB | ein Entscheid |
| G-W21 | ME 6.3 legt `DossierRentLink` unter `I/Warehouse/Dossiers/` und `RentalConfiguration.cs` in die Wurzel `I/Warehouse/` | beide unter `I/Warehouse/Rental/` | Ordner des Pakets |
| G-W22 | (Gegenprüfung) Die Route `open-goods` entsteht mit dem Controller von MM in W2, die Oberfläche von VM-5 (`OrderHeaderForm.tsx`, ME 6.4) war MV in W1 zugeteilt: das Feld hätte eine Route gerufen, die es noch nicht gibt | Prüfung im Server (`UpdateOrder` über `IOrderRentGoods`) baut MV in W1; `OrderHeaderForm.tsx` ändert MM in W2 zusammen mit der Route (3.5, 4.2, 4.3, 4.6) | keine Abhängigkeit auf eine spätere Welle |
| G-W23 | (Gegenprüfung) Zähler: `WarehouseCounterStore` ist `internal` in `…Warehouse.Infrastructure`, die Übernahmen in `IMP/` setzen den Stand aber selbst (LU `inventory-number` LE 7, MU `rent-export-key` ME 7.4, KV `goods-unique` KE 7.1); eine Tabelle ohne Klasse im Modell legt die Migration nicht an | öffentliche Klasse `WarehouseCounter` im Modell (3.3); die Übernahmen heben den Stand wie `IMP/InvoiceNumberCounterImport.cs`; LK registriert `WarehouseCounterStore` in `AddWarehouseStockPersistence()` | Muster `InvoiceNumberCounter` |
| G-W24 | (Gegenprüfung) Projektverweise des Testprojekts: LE 8.1 setzt sie in L1, KE 8.1 in K1 «falls L1 nicht», ME 8.8 beim Koordinator, 1.2 und 4.7 nach W1 – die Persistenz- und Übernahmetests von LK, MK und MU in W1 übersetzten so nicht | der Koordinator setzt beide Verweise vor W1 (1.2, 4.7) | Projektdateien ändert kein Paket (`_auftrag-bau.md`, Regel 1) |
| G-W25 | (Gegenprüfung) 3.6 nahm an, die Serie erkenne fakturierte Perioden genau über (Zeile, von, bis); `SeriesRules.IsBilled` prüft die Überschneidung (beide Grenzen eingeschlossen) und verwirft die ganze Periode | Folgerung in 3.6 berichtigt: Beginn am Tag nach «fakturiert bis», Ende auf einem Rasterende; «fakturiert bis» mit `LegacyBilledThrough` (Rechnungen erst ab 2020, Reg. C-067) | Code der Rechnung |

---

## 3. Schnittstellen (verbindlich)

Alle Ports nach `_auftrag-bau.md` («Muster für Ports»): zuerst `bool IsAvailable { get; }`, `CancellationToken`
immer zuletzt, eine Datei je Port mit Datensätzen und `Unavailable<Port ohne I>`, Fehler
`IntegrationErrors.Unavailable("<kurzname>")`, Adapter `internal sealed class …Adapter(ISender sender)` mit
`services.Replace(...)`, Listen über 200 Ids aufgeteilt.

### 3.1 Modulweite Ports (`W/Application/Common/Ports/`, Paket LK, Welle W1)

```csharp
// Namensraum Helios.Modules.Warehouse.Application.Common.Ports
// WarehouseNames.cs – ersetzt LE P-L3, ME IRentCustomerDirectory und IRentOrganisation, KE P-W2 (ohne Artikel) und P-W3
public interface IWarehouseNames
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken);
    Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken);      // Systembenutzer, unbekannt: null
    Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken);   // auch gelöschte, mit Sparten
}
public sealed record WarehouseCustomer(Guid Id, int Number, string Name, Guid? AddressId, bool IsActive, bool IsDeleted);
public sealed record WarehouseAddress(Guid Id, string Line, string Language);   // «Name Vorname Strasse Nr PLZ Ort» (KE 8.3)
public sealed record WarehouseDossier(Guid Id, long? Number, string Name1, Guid DepartmentId, Guid? BranchId, Guid? CustomerId,
    Guid? ResponsibleUserId, bool IsActive, bool IsOpen, bool IsLocked, bool IsDeleted);
public sealed record WarehouseUserName(Guid Id, string DisplayName, string Initials, Guid? DepartmentId, int? AbacusNumber);
public sealed record WarehouseDepartment(Guid Id, int? LegacyId, int Number, string Name, bool IsDeleted, IReadOnlyList<WarehouseBranch> Branches);
public sealed record WarehouseBranch(Guid Id, int? LegacyId, int Number, string Name);

// WarehouseItemCatalog.cs – ersetzt LE P-L4, ME IRentItemCatalog.GetManyAsync, KE P-W2.GetItemsAsync
public interface IWarehouseItemCatalog
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken);
}
public sealed record WarehouseItem(Guid Id, string Number, string Name, int GroupTypeNumber, bool IsWarehouseRent, Guid? GroupId,
    Guid? CategoryId, bool HasSerialNumbers, bool IsHelperItem, bool IsWarehouseBox, bool IsActive);

// WarehousePrintLayoutSource.cs – ersetzt ME IRentPrintLayoutSource, KE P-W5; neu für die Listen des Lagers (LE 6.2)
public interface IWarehousePrintLayoutSource
{
    bool IsAvailable { get; }
    Task<Result<WarehousePrintLayout?>> GetAsync(Guid? departmentId, CancellationToken cancellationToken);
}
public sealed record WarehousePrintLayout(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    public PrintDocument ApplyTo(PrintDocument document);   // document with { Page, Letterhead }; Typen aus Helios.Shared.Application.Printing
}
```

| Port | Kurzname | Ersatz-Umsetzung | Adapter (LK, `I/Warehouse/Core/`) ruft |
|---|---|---|---|
| `IWarehouseNames` | `warehouse_names` | leer, `null`; Namen leer; Bereich unbekannt → Sichtbereich nach LE R-L05 (nur das Recht) | `WarehouseNamesAdapter`: `ListCustomerOptionsByIds`, `ListAddressOptionsByIds` (Zeile wie KE 8.3), `GetDossierSummaries` (`Responsibles.ResponsibleUserId`), `GetUserOption` (`DepartmentId`; `NotFoundError` → `null`), `ListUserOptionsByIds` und `ListUserInvoiceFlagsByIds` (Abacus-Nr.), `ListDepartmentOptions(IncludeDeleted: true)` |
| `IWarehouseItemCatalog` | `warehouse_item_catalog` | leer; das Lager bucht dann nicht («Artikel nicht verfügbar», LE P-L4), Mietkonto und Kundenlager zeigen leere Namen | `WarehouseItemCatalogAdapter`: `ListItemOptionsByIds(Ids, Language)` |
| `IWarehousePrintLayoutSource` | `warehouse_print_layout_source` | `Result.Ok(null)`: Druck ohne Briefkopf | `WarehousePrintLayoutSourceAdapter`: `GetEffectivePrintLayout(TemplateId: null, DepartmentId)`, Zuordnung von `EffectivePrintLayoutDto` Feld für Feld (Muster `I/Invoice/Documents/InvoicePrintLayoutSourceAdapter.cs`) |

Dazu in `I/Warehouse/Core/`: `WarehouseConfiguration.cs` (liest `Helios:Warehouse` in `WarehouseSettings`, LE 8.3).

### 3.2 Ports der Bereiche zu anderen Modulen

| Port (Datei) | Bereich, Ordner | Methoden | Kurzname | Adapter (Paket) |
|---|---|---|---|---|
| P-L1 `IWarehouseOrderGateway` | Lager, `W/Application/Common/Ports/` (LK) | unverändert LE 6.1 | `warehouse_order_gateway` | `I/Warehouse/Orders/WarehouseOrderGatewayAdapter.cs` (LB) → Angebote LE 6.4 (LZ) |
| P-L5 `IWarehouseDemandSource` | Lager, `W/Application/Common/Ports/` (LK) | unverändert LE 6.1 | `warehouse_demand_source` | `I/Warehouse/Printing/WarehouseDemandSourceAdapter.cs` (LD) → `ListWarehouseDemand` (LZ) |
| `IRentOrderDirectory` | Mietkonto, `W/Application/Rental/Common/Ports/` (MK) | unverändert ME 8.4 | `rent_order_directory` | `I/Warehouse/Rental/RentOrderDirectoryAdapter.cs` (MV) → VM-1 bis VM-3 |
| `IRentItemPricing` (bisher `IRentItemCatalog`) | Mietkonto (MK) | `FindSaleItemsAsync(IReadOnlyCollection<Guid> rentItemIds) : Task<IReadOnlyList<RentSaleItem>>` · `GetRatesAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, int? priceListLegacyId) : Task<IReadOnlyList<RentItemRate>>` (Datensätze ME 8.4; `RentItem` entfällt) | `rent_item_pricing` | `I/Warehouse/Rental/RentItemPricingAdapter.cs` (MV) → `ListRentSaleItems` (VM-6), `FindItemPrices` |
| `IRentDossierDirectory` | Mietkonto (MK) | ME 8.4 ohne `GetManyAsync`; `RentDossierPage(IReadOnlyList<WarehouseDossier> Items, int TotalCount)`; `RentDossier` entfällt | `rent_dossier_directory` | `I/Warehouse/Rental/RentDossierDirectoryAdapter.cs` (MV) |
| `IRentInvoicedPeriods` | Mietkonto (MK) | unverändert ME 8.4 | `rent_invoiced_periods` | `I/Warehouse/Rental/RentInvoicedPeriodsAdapter.cs` (MV) → `ListRentLineBillings` (VM-4) |
| `IRentSerialNumbers` | Mietkonto (MK) | unverändert ME 8.4 | `rent_serial_numbers` | keiner (WMS, später) |
| P-W1 `ICustomerStorageOrderDirectory` | Kundenlager, `W/Application/CustomerStorage/Common/Ports/` (KK) | unverändert KE 6.1, 8.2 | `customer_storage_order_directory` | `I/Warehouse/CustomerStorage/CustomerStorageOrderDirectoryAdapter.cs` (KV) → KE 6.2 (LZ) |
| P-W4 `ICustomerStorageInvoiceLookup` | Kundenlager (KK) | unverändert KE 6.1 | `customer_storage_invoice_lookup` | `I/Warehouse/CustomerStorage/CustomerStorageInvoiceLookupAdapter.cs` (KV) → `FindDossierIdsByInvoiceNumber` |

**Entfallen:** LE P-L2 `IWarehouseRentLedger` (→ 3.3 `IRentLedger`), P-L3, P-L4 (→ 3.1); ME `IRentCustomerDirectory`,
`IRentOrganisation`, `IRentPrintLayoutSource`, `IRentItemCatalog` (→ 3.1 und `IRentItemPricing`); KE P-W2, P-W3,
P-W5 (→ 3.1). Damit trägt `AddRentalPersistence()` fünf und `AddCustomerStorageFoundation()` zwei
Ersatz-Umsetzungen.

**Ports anderer Module, die hier bedient werden:**

| Port | Modul | Adapter (Paket) |
|---|---|---|
| P-R10 `IInvoiceRentSource` (gebaut) | Rechnung | `I/Invoice/Rental/InvoiceRentSourceAdapter.cs` (MV), 3.6 |
| P-5 `IDossierClosingFacts` (gebaut) | Dossier | benannte Änderung `I/Project/Business/DossierClosingFactsAdapter.cs` mit `IDossierRentLink` aus `I/Warehouse/Rental/DossierRentLink.cs` (MV; ME 6.3, 8.6) |
| `IOrderRentGoods` (neu, ME VM-5) | Auftrag, `O/Application/Common/Ports/OrderRentGoods.cs` | `I/Order/Orders/OrderRentGoodsAdapter.cs` (MV) → `GetOrderRentGoods` |
| `IEmptySlipItemCatalog`, `IPaperListUsers` (neu, MS 8.3) | Auftrag | `I/Order/PaperLists/` (PL) |

### 3.3 Verträge innerhalb des Moduls

```csharp
// W/Application/Rental/Common/RentLedger.cs   Namensraum Helios.Modules.Warehouse.Application.Rental.Common
// Vertrag: MK (W1). Umsetzung: MA, W/Application/Rental/Integration/RentLedger.cs, Registrierung in AddRentalOffers() (MA).
// Ersetzt LE P-L2 (IWarehouseRentLedger, RentLedgerEntry, OpenRentQuantity) und ME RecordRentDelivery/RecordRentReturn/RentMovementInput.
public sealed record RentLedgerMovement(Guid MovementId, bool IsReturn, Guid OrderId, Guid? TaskId, Guid? PositionId, Guid ItemId,
    decimal Quantity, DateOnly ValueDate, string Text);   // Quantity > 0 (G-W11); TaskId und PositionId Pflicht bei der Lieferung (ME R-01, R-02)
public sealed record RentLedgerOutcome(Guid MovementId, bool Applied, IReadOnlyList<Guid> RentAccountLineIds, string? Rule);
    // Applied = false, Rule = null: dieselbe Bewegung ist schon gebucht (ME R-04); Rule gesetzt: abgelehnt (warehouse.rent.ledger.*, quantity_invalid, reference_mismatch); Rest einer Rücknahme übergangen (R-03), Lieferung auf geschlossene Position legt eine neue an (R-05)
public sealed record OpenRentQuantity(Guid OrderId, Guid TaskId, Guid? PositionId, Guid ItemId, Guid RentAccountLineId, decimal Balance);
public interface IRentLedger
{
    /// Offene Mietmengen eines Auftrags (LE R-L31, ME R-03): nicht geschlossene Zeilen der Art 1 mit Saldo > 0.
    Task<IReadOnlyList<OpenRentQuantity>> ListOpenAsync(Guid orderId, CancellationToken cancellationToken);
    /// ME R-01 bis R-05. Liest über IRentOrderDirectory und IWarehouseItemCatalog, ändert verfolgte RentAccount/RentAccountLine
    /// und speichert NICHT – der Befehl des Aufrufers speichert alles einmal. Fail nur, wenn der Auftrag nicht erreichbar ist.
    Task<Result<IReadOnlyList<RentLedgerOutcome>>> RecordAsync(IReadOnlyList<RentLedgerMovement> movements, CancellationToken cancellationToken);
}
// Welche Positionen ins Mietkonto gehören (ME R-01), als reine Regel in W/Domain/Rental/Rules/RentLineRules.cs (MK):
//   public static bool BelongsToRentAccount(int groupTypeNumber, bool isWarehouseRent, Guid? positionId);

// W/Domain/Counters/WarehouseCounterKeys.cs (LK)
public static class WarehouseCounterKeys
{
    public const string InventoryNumber = "inventory-number", RentExportKey = "rent-export-key", GoodsUnique = "goods-unique";
    public static string GoodsLabel(Guid customerId, bool isCrate);   // "goods-label:<Kunden-Id>:object" bzw. ":crate" (höchstens 55 Zeichen)
}
// W/Infrastructure/Persistence/Stock/WarehouseCounter.cs (LK, G-W23): public sealed class WarehouseCounter (TenantId, Key, Value) mit Konfiguration;
//   steht im Modell, damit die Migration die Tabelle anlegt (Muster IN/Infrastructure/Persistence/Invoices/InvoiceNumberCounter.cs). Geschrieben nur
//   über WarehouseCounterStore und von den Übernahmen (LU, MU, KV): eine Anweisung hebt den Stand auf das Grösste aus altem Stand, höchster
//   übernommener Nummer und Stand im Modul (Muster IMP/InvoiceNumberCounterImport.cs); WarehouseCounterStore ist internal und für IMP nicht sichtbar.
// W/Infrastructure/Persistence/Stock/WarehouseCounterStore.cs (LK, registriert in AddWarehouseStockPersistence()); Tabelle warehouse.warehouse_counters
// (tenant_id, key varchar(100), value bigint), Schlüssel (tenant_id, key); eine Anweisung INSERT … ON CONFLICT … DO UPDATE … RETURNING (Muster O/Infrastructure/Persistence/Orders/OrderNumberAllocator.cs)
internal sealed class WarehouseCounterStore(WarehouseDbContext context)
{
    /// Reserviert count fortlaufende Nummern; die erste ist max(Zählerstand, floor) + 1.
    public Task<long> ReserveAsync(string key, long floor, int count, CancellationToken cancellationToken);
}
// Darauf: IWarehouseCounter (LE 8.3, Umsetzung LK), IRentExportKeyCounter (ME 8.3, Umsetzung MK), IGoodsNumberAllocator (KE 8.2, Umsetzung KK).
```

Weitere Verträge (Signaturen in den Entwürfen, unverändert ausser den Vermerken):

| Vertrag | Signatur | Anbieter | Benutzer |
|---|---|---|---|
| `IStockBookingService.BookAsync` mit `StockBookingRequest`, `StockBookingResult` | LE 8.3 (ohne `RentPending`) | Vertrag LK, Umsetzung LB | LB (`BookStock`), LN (Verbuchen), später Scanner |
| `IInventoryCountWriter.AddAsync` | LE 6.6 | LN | später Scanner |
| `IWarehouseTreeReader`, `LocationTree`, `LocationRules`, `WarehouseAccess`/`WarehouseScope` | LE 8.3 | LK | LS, LB, LD, LN, KK, KS, KG |
| `IStorageLocationRepository`, `IStockRepository`, `IStockJournalReader` | LE 8.3 | LK | LS, LB, LD, LN |
| `LocationOccupancy`, `ILocationOccupancyRepository` | LE 8.3 «Occupancy/» | LK | schreibt nur KK (`IOccupancyWriter`), liest LS |
| `RentAccount`, `RentAccountLine`, `IRentAccountRepository`, `IRentAccountLineRepository`, `RentLineReference`, `RentItemSnapshot` | ME 8.3 | MK | MA, MM, MT, MU, KK, KS, KG |
| `RentalOfferContracts.cs` (Datensätze der Angebote 3.4) | ME 8.5 «M1» ohne die Befehle für das Lager | MK | MA (Handler), MV, MM |
| `CustomerGood`, `GoodsJournalEntry`, `CustomerStoragePosition`, Repositories, `IOccupancyWriter`, `IStorageLocations` | KE 8.2 | KK | KS, KG, KV |

Ablauf einer Lagerbuchung mit Auftrag (ersetzt LE 5, letzter Absatz): (a) lesen – Orte, Bestände, Positionen
über P-L1, offene Mietmengen über `IRentLedger.ListOpenAsync`; (b) eigene Änderungen – Bestände, Bewegungen mit
`OrderSync = 1`, Mietkonto über `IRentLedger.RecordAsync` (eine Ablehnung bricht die Buchung ab, nichts wird
gespeichert); (c) Nachmeldung an den Auftrag über P-L1 `RecordDeliveriesAsync`, Ergebnis setzt `OrderSync` auf 2
oder 3; scheitert (c), gilt die Buchung und der Abgleich holt nach (V S-2).

### 3.4 Angebote des Moduls an andere Module (ohne Route nur Anmeldung, V M-9)

| Angebot | Signatur | Handler (Paket) | Aufrufer |
|---|---|---|---|
| `ListOpenRentPeriods` | ME 8.5 «M3» | MA | Rechnung (3.6) |
| `ConfirmRentInvoiced` | ME 8.5 | MA | Rechnung (3.6) |
| `GetDossierRentFacts` | ME 8.5 | MA | Dossier (P-5 über `IDossierRentLink`), Rechnung |
| `GetOrderRentGoods` | ME 8.5; Route `GET api/v1/warehouse/rent-accounts/orders/{orderId}/open-goods` im Controller von MM | MA | Auftrag (VM-5), Oberfläche |
| `GetRentItemQuantitiesAtCustomer` | ME 8.5 | MA | später Auftrag (AE R-29) |
| `GetItemStock` | LE 6.5, Route `POST api/v1/warehouse/stock/by-items` | LS | später Auftrag, Artikel |
| `SearchLocationOptions` | LE 6.5, Route `GET api/v1/warehouse/locations/options` | LS | Lager, Kundenlager (KO) |
| `GetWarehouseCapabilities` | LE 6.5 mit `WarehouseCapabilitiesDto(bool Orders, bool Names)` | LS | Oberfläche |

Entfallen: `RecordRentDelivery`, `RecordRentReturn` (→ `IRentLedger`), `ReplaceLocationOccupancy` (G-W04).

### 3.5 Zulieferungen in anderen Modulen

| Modul | Ordner / Datei | Inhalt | Paket, Welle |
|---|---|---|---|
| Auftrag | `O/Application/Integration/Rental/**` (bei Bedarf Lesezugriff in `O/Infrastructure/Persistence/Rental/**`) | ME VM-1 bis VM-3 (`ListRentalTaskReferences`, `ListRentalPositions`, `AddRentalSalePosition`, `TransferRentalOrder`), ME 8.6 | MV, W1 |
| Auftrag | `O/Application/Common/Ports/OrderRentGoods.cs`; benannt `O/Application/Orders/OrderCommands.cs` (Handler `UpdateOrder`) | ME VM-5 (Debitor-Sperre im Server) | MV, W1 |
| Auftrag, Oberfläche | benannt `WEB/order/orders/OrderHeaderForm.tsx` | ME VM-5: Feld «Debitor» gesperrt nach `GET api/v1/warehouse/rent-accounts/orders/{orderId}/open-goods` (Route im Controller von MM, G-W22) | MM, W2 |
| Rechnung | `IN/Application/Rental/RentLineBillingQueries.cs` | ME VM-4 `ListRentLineBillings` | MV, W1 |
| Artikel | `IT/Application/Items/RentSaleItemQueries.cs` | ME VM-6 `ListRentSaleItems` | MV, W1 |
| Auftrag | `O/Domain/Papers/**`, `O/Application/Papers/**` | MS 8.2 (Rüst- und Lieferschein berichtigt) | PS, W1 |
| Auftrag | `O/Application/Integration/Warehouse/**`, `O/Domain/Warehouse/**`, `O/Infrastructure/Persistence/Warehouse/**`; benannt `O/Domain/Orders/OrderPosition.cs` (`ReplaceItem`) | LE 6.4 (VL-2) | LZ, W2 |
| Auftrag | `O/Application/Integration/CustomerStorage/**`, `O/Infrastructure/Persistence/CustomerStorage/**` | KE 6.2, 8.3 (`SearchStorageRentOrders`, `ListStorageRentOrders`, `ListStorageRentPositions`) | LZ, W2 |
| Auftrag | benannt `O/Infrastructure/Persistence/Orders/OrderTaskConfigurations.cs` | zwei Indizes: `ix_order_positions_ready_for_warehouse` (LE 6.4) und `(order_id)` gefiltert `is_warehouse_rent AND NOT is_deleted` (KE 6.2) | LZ, W2 |
| Artikel | benannt `IT/Application/Items/ItemQueries.cs` | LE VL-1 (`SearchItemOptions` mit `CategoryId`) | LZ, W2 |
| Shared, Artikel | `IPdfMerger`, `PdfMerger`; `IT/Application/Items/EmptyMaterialSlipItemQueries.cs` | MS 8.4 | PZ, W3 |
| Auftrag | `O/Domain/PaperLists/**`, `O/Application/PaperLists/**`, `O/Infrastructure/Persistence/PaperLists/**`, `O/Application/Common/Ports/EmptySlipItemCatalog.cs` und `PaperListUsers.cs`, `O/Api/OrderPaperListsController.cs`; benannt `O/Domain/Orders/OrderTask.cs` (`SetLocation`) | MS 8.3 | PL, W4 |
| Shared Druck | `PrintQrCode` (LE VL-5) | Koordinator, ohne Welle; bis dahin Etiketten ohne QR-Code | – |
| Rechnung | Einstellungen (LE VL-3) | Grenzen 21/21/`true` statt 15/15/`false` (`src/Helios.Api/appsettings.json:46-48`) | Koordinator nach LB und G-2 |

### 3.6 `IInvoiceRentSource` – geprüft am gebauten Code

Der Port (`IN/Application/Common/Ports/InvoiceRentSource.cs`) ist mit Ersatz-Umsetzung eingetragen
(`IN/Application/Invoices/InvoiceRegistration.cs:36`) und wird benutzt von der Einzelrechnung
(`IN/Application/Invoices/InvoiceProposalQueries.cs`, nur mit `IsAvailable`, nur Perioden mit Etappe), der Serie
(`IN/Application/Series/SeriesProposalBuilder.cs`; `SeriesAccess.EnsureCanPropose` verlangt `IsAvailable`), dem
Abschliessen (`IN/Application/Invoices/InvoiceFinalizer.cs`) und dem täglichen Abgleich
(`IN/Application/Invoices/InvoiceReconcile.cs`); Stand 26.11.2026, die Aufrufer werden gerade weiter bearbeitet, der
Port selbst ist unverändert. Die Angebote aus ME 8.5 passen; der Adapter
`I/Invoice/Rental/InvoiceRentSourceAdapter.cs` (MV) bildet so ab:

| Port (gebaut) | Angebot des Mietkontos | Regel im Adapter |
|---|---|---|
| `bool IsAvailable` | – | `true` |
| `ListOpenPeriodsAsync(Guid dossierId, IReadOnlyCollection<Guid>? orderIds, DateOnly periodEnd, CancellationToken) : Task<IReadOnlyList<RentPeriodLine>>` | `ListOpenRentPeriods(Guid DossierId, IReadOnlyList<Guid>? OrderIds, DateOnly PeriodEnd) : IQuery<IReadOnlyList<RentPeriodDto>>` | Sammlung als Liste; mehr als 200 Aufträge in Teilen, Ergebnisse aneinander; `RentPeriodDto` → `RentPeriodLine` Feld für Feld in gleicher Reihenfolge (`OrderId, TaskId, RentAccountLineId, ItemId, Quantity, Period, DateFrom, DateTo, IsFinalInvoice, HasReturns`); `TaskId` ist immer gesetzt (die Einzelrechnung übergeht Perioden ohne Etappe); der Port kennt kein `Result`: Fehler → Ausnahme über `InvoiceIntegrationFailure.Of` (`I/Invoice/InvoiceIntegrationSupport.cs`) |
| `ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods, CancellationToken) : Task<Result>` | `ConfirmRentInvoiced(Guid InvoiceId, IReadOnlyList<RentInvoicedPeriodInput> Periods) : ICommand` | `InvoicedRentPeriod` → `RentInvoicedPeriodInput` gleichnamig; Fehler mit `Result.Fail(r.Errors)` durchreichen; wiederholbar (ME R-41), unbekannte Zeilen kein Fehler. Als Befehl über `ISender` speichert er wie die vorhandene Nachmeldung an den Auftrag (V S-2) |
| `HasOpenRentItemsAsync(Guid dossierId, CancellationToken) : Task<bool?>` | `GetDossierRentFacts(Guid DossierId) : IQuery<DossierRentFactsDto>` | `HasOpenRentItems`; Fehler → `null` |

Folgerungen für das Mietkonto (ME bleibt in den Signaturen unverändert; G-W25): Die Serie verwirft eine offene
Periode ganz, sobald sie sich mit einer Periode derselben Zeile auf einer nicht gelöschten Rechnung (auch einem
Entwurf) überschneidet, beide Grenzen eingeschlossen (`SeriesRules.IsBilled`, RE R-86), und nimmt nur Perioden mit
`DateFrom ≤ Periodenende`. Jede Periode beginnt deshalb am Tag nach «fakturiert bis» und endet auf einem Rasterende
(ME R-31, R-38); eine Periode, die in eine fakturierte hineinragt, ginge sonst ganz verloren. «Fakturiert bis» ist das
Späteste aus `LegacyBilledThrough` (Übernahme, `dtmLastDateTo`), `LastInvoicedThrough` und dem «bis» aus
`ListRentLineBillings` (`invoice_line_periods.rent_account_line_id`, Index besteht,
`IN/Infrastructure/Persistence/Invoices/InvoiceLinePeriodConfiguration.cs:41`); `LegacyBilledThrough` trägt die Zeit vor
2020, weil Rechnungen erst ab 2020 übernommen werden (Reg. C-067) und `rent-links` nur deren Perioden verknüpft. Die
Kette Rechnung → Mietkonto → Rechnung ist nur lesend. Registrierung (Koordinator): `services.Replace(ServiceDescriptor.Scoped<IInvoiceRentSource,
InvoiceRentSourceAdapter>());` in `InvoiceIntegrationRegistration.cs`, dazu die Bemerkung dort («Ohne Adapter
bleiben: IInvoiceRentSource») anpassen. Danach meldet `GetInvoiceCapabilities.RentAccount = true`.

### 3.7 Einheitliche Namen (alt → verbindlich)

| Alt (Entwurf) | Verbindlich |
|---|---|
| `IWarehouseRentLedger`, `RentLedgerEntry`, `OpenRentQuantity` (LE); `RecordRentDelivery`, `RecordRentReturn`, `RentMovementInput` (ME) | `IRentLedger`, `RentLedgerMovement`, `RentLedgerOutcome`, `OpenRentQuantity` (3.3) |
| `WarehouseCustomer` (LE), `RentCustomer` (ME), `StorageCustomer` (KE) | `WarehouseCustomer` (3.1) |
| `WarehouseDossier` (LE), `RentDossier` (ME), `StorageDossier` (KE) | `WarehouseDossier` (3.1) |
| `WarehouseUser`, `GetUserAsync` (LE); `RentUser`, `GetCurrentUserAsync` (ME); `GetDepartmentIdAsync` (KE P-W3) | `GetUserDepartmentIdAsync`; Administrator = Recht (G-W10) |
| `RentUserName` (ME), `GetUsersAsync` (LE) | `WarehouseUserName` |
| `WarehouseDepartment` (LE), `RentDepartment`, `RentBranch` (ME) | `WarehouseDepartment`, `WarehouseBranch` |
| `StorageAddress` (KE) | `WarehouseAddress` |
| `WarehouseItem` (LE), `RentItem` (ME), `StorageItem` (KE) | `WarehouseItem` |
| `RentPrintLayout` (ME), `StoragePrintLayout` (KE) | `WarehousePrintLayout` |
| `IRentItemCatalog` (ME) | `IRentItemPricing` |
| `ICustomerStorageAccess` (KE) | `WarehouseAccess.GetScopeAsync` (LE) |
| `customer_goods_counters` (KE), Sperre des Export-Schlüssels (ME) | `warehouse_counters` mit `WarehouseCounterStore` |
| Pakete L1 bis L6, M1 bis M6 (ME), K1 bis K6, M1 bis M4 (MS) | Kürzel aus 4 |

---

## 4. Bauwellen

### 4.1 Übersicht

Regel: In einer Welle ändern keine zwei Pakete denselben Ordner (auch nicht mit neuen Dateien) oder dieselbe
Datei; gemeinsame Dateien (1.2) nur der Koordinator. Ein Paket darf gegen die Signaturen eines Pakets derselben
Welle programmieren (`_auftrag-bau.md`, Regel 1) und Dateien früherer Wellen benutzen.

| Welle | Pakete | Nutzbar danach |
|---|---|---|
| **W1** | LK Lagerkern · MK Mietkonto-Kern · MA Mietkonto-Angebote und -Läufe · MV Mietkonto-Verbund · MU Mietkonto-Übernahme und Projektbuchungen · PS Materialschein-Papier | mit `rent-accounts`, `rent-journal`: **Serienfakturierung** und Mietperioden der Einzelrechnung, Nachmeldung beim Abschliessen, Abschlussprüfung des Dossiers, Debitor-Sperre im Server, Nachtläufe, Projektbuchungen bereitgestellt; richtige Rüst- und Lieferscheine |
| **W2** | LS Lagerstruktur · LZ Zulieferungen Auftrag und Artikel · LU Lager-Übernahme · MM Maske Mietkonto · MT Transfer Mietartikel · KK Kundenlager-Kern | Masken «Mietkonto» und «Transfer Mietartikel»; Feld «Debitor» der Maske «Auftrag» bei offenen Gütern gesperrt; Maske «Lager» mit Baum, Struktur und Beständen aus den Altdaten |
| **W3** | LB Lagerbuchungen · LD Lagerdruck · KV Kundenlager-Verbund und -Übernahme · KS Kundenlager-Server · KG Güter und Korrektur · PZ Zulieferungen Materialschein | Ein-, Aus-, Umlagern, Auslagern auf Auftrag (Status 21, Lieferung ins Mietkonto), Rücknahme, Abgleich; sechs Drucklisten; Kundengüter übernommen, Belegung im Baum; danach VL-3 nach G-2 |
| **W4** | KO Kundenlager-Oberfläche · LN Lager-Inventur · PL Materialschein-Listen und Druckaufträge · PO Materialschein-Oberfläche | Masken «Kundenlager», «Güter», «Kunden-Güter Buchungen korrigieren», «Lager Inventur» und die vier Materialschein-Masken |
| später | Lager-Scanner (G-3), WMS (eigener Entwurf, G-4), `PrintQrCode` (VL-5); Übergabe der Projektbuchungen (Tagesbestände und Verkäufe, ME 2.5, 4.10) an die Abacus-Zwischendatenbank mit dem Abacus-Paket (Reg. C-070: Helios schreibt sie wie XS:Dispo; liest `ListRentProjectBookings`, bestätigt mit `ConfirmRentProjectBookings`) – vor der Einführung | – |

### 4.2 Welle W1

| Paket | aus | Ordner (nur diese) | Voraussetzung | Signaturen |
|---|---|---|---|---|
| **LK** Lagerkern | LE L1, erweitert | `W/Domain/Locations/**`, `W/Domain/Stock/**`, `W/Domain/Inventory/**`, `W/Domain/Occupancy/**`, `W/Domain/Rules/**`, `W/Domain/Counters/**`; `W/Application/Common/**`; `W/Infrastructure/Persistence/Stock/**`; `I/Warehouse/Core/**`, `I/Warehouse/WarehouseIntegrationRegistration.cs`; Tests `TW/Domain/**`, `TW/Persistence/**`, `TI/Warehouse/Core/**` | – | LE 8.3 (Domäne, `…Application/Common/`, `IStockBookingService` ohne `RentPending`, `StockMovementDraft` ohne `NeedsRentSync`), LE 6.1 (nur P-L1, P-L5), Gesamtplan 3.1 (Ports und Adapter), 3.3 (Zähler); `AddWarehouseStockPersistence()` |
| **MK** Mietkonto-Kern | ME M1, VK-1 | `W/Domain/Rental/**`; `W/Application/Rental/Common/**` (mit `Ports/`); `W/Infrastructure/Persistence/Rental/**`; Tests `TW/Rental/Domain/**`, `TW/Rental/Persistence/**` | Signaturen LK (3.1, Zähler) | ME 8.3 (mit `Close` ohne Saldo-Bedingung, `RentLineRules.BelongsToRentAccount`), ME 8.4 geändert nach 3.2, ME 8.5 «M1» ohne Befehle für das Lager, ME 8.7; KE 3.5 VK-1; Gesamtplan 3.3 (`IRentLedger` nur Vertrag, `IRentExportKeyCounter` über `WarehouseCounterStore`); `AddRentalPersistence()` |
| **MA** Mietkonto-Angebote und -Läufe | ME M3 | `W/Application/Rental/Integration/**`, `W/Application/Rental/Jobs/**`; `W/Infrastructure/Rental/Integration/**`, `W/Infrastructure/Rental/Jobs/**`; Tests `TW/Rental/Integration/**`, `TW/Rental/Jobs/**` | Signaturen MK, LK | ME 4.1, 4.6 bis 4.10, 8.5 «M3»; Gesamtplan 3.3 (Umsetzung `RentLedger`); `AddRentalOffers()` (Lesespeicher, `IRentLedger`), `AddRentalJobs()` |
| **MV** Mietkonto-Verbund | ME M5, verengt | `I/Warehouse/Rental/**`, `I/Invoice/Rental/**`, `I/Order/Orders/OrderRentGoodsAdapter.cs`; benannt `I/Project/Business/DossierClosingFactsAdapter.cs`; `O/Application/Integration/Rental/**`, `O/Infrastructure/Persistence/Rental/**` (nur bei Bedarf), `O/Application/Common/Ports/OrderRentGoods.cs`; benannt `O/Application/Orders/OrderCommands.cs` (die Oberfläche von VM-5 baut MM, G-W22); `IN/Application/Rental/**`; `IT/Application/Items/RentSaleItemQueries.cs`; Tests `TI/Warehouse/Rental/**` (auch Rechnungs-, Dossier- und Auftragsadapter), `TO/Integration/Rental/**`, `tests/Helios.Modules.Invoice.Tests/Rental/**`, `TIT/Items/RentSaleItemQueriesTests.cs` | Signaturen MK; MA (Handler zur Laufzeit) | ME 6.3 ohne die Adapter der modulweiten Ports (LK), ME 6.4 (VM-1 bis VM-6), ME 8.6; Gesamtplan 3.2, 3.6; `AddWarehouseRentalIntegration(configuration)` mit `RentalConfiguration.Read` in `I/Warehouse/Rental/` |
| **MU** Mietkonto-Übernahme und Projektbuchungen | ME M6 | `IMP/Rent*.cs`, `IMP/exports/rent-*.sql`; `W/Application/Rental/Ledger/**`; `W/Infrastructure/Rental/Ledger/**`; `W/Api/Rental/Ledger/**`; Tests `TW/Rental/Import/**`, `TW/Rental/Ledger/**` | Signaturen MK, LK (Zähler) | ME 7, 8.5 «M6»; Zähler `rent-export-key`: im Lauf über `IRentExportKeyCounter`, in der Übernahme über `WarehouseCounter` (3.3, G-W23) |
| **PS** Materialschein-Papier | MS M1 | `O/Domain/Papers/**`, `O/Application/Papers/**` (mit `MaterialSlips/`; benannte Dateien MS 8.2); Tests `TO/Papers/**`, `TO/Extras/OrderPaperTests.cs`, `TO/Extras/OrderPaperTestDoubles.cs`, `TI/Order/Papers/OrderPaperSampleTests.cs` | – | MS 8.2, 4.1, 4.2, 4.7 |

Zusammenführung W1: LK und MK zuerst (mit der Migration), dann MA, MV, MU, PS.

### 4.3 Welle W2

| Paket | aus | Ordner (nur diese) | Voraussetzung | Signaturen |
|---|---|---|---|---|
| **LS** Lagerstruktur | LE L2 | `W/Application/Structure/**`, `W/Api/Structure/**`, `WEB/warehouse/structure/**`; Tests `TW/Structure/**` | LK | LE 8.4 «L2» ohne `ReplaceLocationOccupancy`, LE 6.5 (Capabilities ohne `RentAccount`), LE 8.5 «Lager»: in `WarehousePage.tsx` zwei markierte Einsatzstellen `{/* Gesamtplan: ItemStorageTab (LB) */}` (Reiter «Artikel-Lagerung» bis dahin leer) und `{/* Gesamtplan: WarehousePrintDialog (LD) */}` («Drucken» bis dahin gesperrt) |
| **LZ** Zulieferungen Auftrag und Artikel | LE L4 mit VL-1, Auftragsteil von KE K2 | `O/Application/Integration/Warehouse/**`, `O/Application/Integration/CustomerStorage/**`, `O/Domain/Warehouse/**`, `O/Infrastructure/Persistence/Warehouse/**`, `O/Infrastructure/Persistence/CustomerStorage/**`; benannt `O/Domain/Orders/OrderPosition.cs`, `O/Infrastructure/Persistence/Orders/OrderTaskConfigurations.cs` (zwei Index-Zeilen), `IT/Application/Items/ItemQueries.cs`; Tests `TO/Integration/Warehouse/**`, `TO/Integration/CustomerStorage/**`, `TIT/Items/SearchItemOptionsCategoryTests.cs` | – | LE 6.4, 6.3 VL-1; KE 6.2, 8.3 (Abfragen, `IOrderCustomerStorageStore`, `AddOrderCustomerStorage()`) |
| **LU** Lager-Übernahme | Übernahmeteil von LE L6 | `IMP/Warehouse*.cs`, `IMP/exports/warehouse-*.sql` | LK zusammengeführt | LE 7 ohne `warehouse-occupancy` und ohne `warehouse-stock.tblItem.sql` (G-W04, G-W05); Zähler `inventory-number` über `WarehouseCounter` (3.3) |
| **MM** Maske Mietkonto | ME M2 | `W/Application/Rental/Accounts/**`, `W/Application/Rental/Printing/**`, `W/Infrastructure/Rental/Accounts/**`, `W/Api/Rental/Accounts/**`, `WEB/warehouse/rentaccounts/**`; benannt `WEB/order/orders/OrderHeaderForm.tsx` (VM-5, G-W22); Tests `TW/Rental/Accounts/**`, `TW/Rental/Printing/**` | MK, MA, MV | ME 8.5 «M2», 8.8, 6.4 VM-5 (Oberfläche); Kopf über `IWarehousePrintLayoutSource`; R-11 im Befehl |
| **MT** Transfer Mietartikel | ME M4 | `W/Application/Rental/Transfers/**`, `W/Infrastructure/Rental/Transfers/**`, `W/Api/Rental/Transfers/**`, `WEB/warehouse/renttransfer/**`; Tests `TW/Rental/Transfers/**` | MK, MV | ME 4.11, 5, 8.5 «M4»; Dossiers über `IWarehouseNames.GetDossiersAsync` |
| **KK** Kundenlager-Kern | KE K1, verengt | `W/Domain/CustomerStorage/**`, `W/Application/CustomerStorage/Common/**` (mit `Ports/`), `W/Infrastructure/Persistence/CustomerStorage/**`; Tests `TW/CustomerStorage/Domain/**`, `TW/CustomerStorage/Persistence/**` | LK, MK | KE 8.2 ohne VK-1, ohne P-W2, P-W3, P-W5, ohne `ICustomerStorageAccess`, `IGoodsNumberAllocator` über `WarehouseCounterStore`; `AddCustomerStorageFoundation()` |

Zusammenführung W2: KK und LZ zuerst (Migrationen Lager und Auftrag), dann LS, LU, MM, MT.

### 4.4 Welle W3

| Paket | aus | Ordner (nur diese) | Voraussetzung | Signaturen |
|---|---|---|---|---|
| **LB** Lagerbuchungen | LE L3 | `W/Application/Bookings/**`, `W/Infrastructure/Bookings/**`, `W/Api/Bookings/**`, `I/Warehouse/Orders/**`, `WEB/warehouse/bookings/**`; Tests `TW/Bookings/**`, `TI/Warehouse/Orders/**` | LK, LZ, MA (`IRentLedger`), LS | LE 8.4 «L3» (`SyncResult` ohne `Rent`), LE 8.5 (`ItemStorageTab`), Ablauf 3.3; meldet die Zeilen für die Einsatzstelle in `WarehousePage.tsx` |
| **LD** Lagerdruck | Druckteil von LE L6 | `W/Application/Printing/**`, `W/Api/Printing/**`, `I/Warehouse/Printing/**`, `WEB/warehouse/print/**`; Tests `TW/Printing/**`, `TI/Warehouse/Printing/**` | LK, LZ (`ListWarehouseDemand`) | LE 8.4 «L6», 4.4; Kopf über `IWarehousePrintLayoutSource`; meldet die Zeilen für `WarehousePrintDialog` |
| **KV** Kundenlager-Verbund und -Übernahme | Adapter von KE K2, KE K6 | `I/Warehouse/CustomerStorage/**`, `IMP/CustomerGoodsImport.cs`, `IMP/CustomerGoodsImportSupport.cs`, `IMP/exports/customer-goods.*.sql`; Tests `TI/Warehouse/CustomerStorage/**` | KK, LZ; zum Lauf `warehouse-locations` (LU) und `rent-accounts` (MU) | KE 8.3 «Adapter» (nur P-W1, P-W4), KE 7, 8.7; `AddWarehouseCustomerStorageIntegration()`; Zähler `goods-unique` über `WarehouseCounter` (3.3) |
| **KS** Kundenlager-Server | KE K3 | `W/Application/CustomerStorage/Storage/**`, `W/Infrastructure/CustomerStorage/Storage/**`, `W/Api/CustomerStorage/Storage/**`; Tests `TW/CustomerStorage/Storage/**` | KK, LK, MK | KE 8.4 |
| **KG** Güter und Korrektur | KE K4 | `W/Application/CustomerStorage/Goods/**`, `W/Application/CustomerStorage/Corrections/**`, `W/Infrastructure/CustomerStorage/Goods/**`, `W/Infrastructure/CustomerStorage/Corrections/**`, `W/Api/CustomerStorage/Goods/**` (beide Controller); Tests `TW/CustomerStorage/Goods/**`, `TW/CustomerStorage/Corrections/**` | KK | KE 8.5 |
| **PZ** Zulieferungen Materialschein | MS M3 | `src/Helios.Shared/Helios.Shared.Application/Printing/IPdfMerger.cs`, `src/Helios.Shared/Helios.Shared.Printing/PdfMerger.cs`, `IT/Application/Items/EmptyMaterialSlipItemQueries.cs`; Tests `tests/Helios.Shared.Printing.Tests/Merging/**`, `TIT/Items/EmptyMaterialSlipItemQueriesTests.cs` | – | MS 8.4 |

Zusammenführung W3: LB zuerst, dann LD, KS, KG, KV, PZ; danach setzt der Koordinator die Zeilen von LB und LD in
`WarehousePage.tsx` ein.

### 4.5 Welle W4

| Paket | aus | Ordner (nur diese) | Voraussetzung | Signaturen |
|---|---|---|---|---|
| **KO** Kundenlager-Oberfläche | KE K5 | `WEB/warehouse/customer-storage/**` | KS, KG, LS (`SearchLocationOptions`) | KE 8.6 |
| **LN** Lager-Inventur | LE L5 | `W/Application/Inventory/**`, `W/Api/Inventory/**`, `WEB/warehouse/inventory/**`; Tests `TW/Inventory/**` | LK, LB (`IStockBookingService`) | LE 8.4 «L5», 8.5 «Lager Inventur»; Zähler `inventory-number` |
| **PL** Materialschein-Listen und Druckaufträge | MS M2 | `O/Domain/PaperLists/**`, `O/Infrastructure/Persistence/PaperLists/**`, `O/Application/PaperLists/**`, `O/Application/Common/Ports/EmptySlipItemCatalog.cs`, `O/Application/Common/Ports/PaperListUsers.cs`, `O/Api/OrderPaperListsController.cs`, `I/Order/PaperLists/**`; benannt `O/Domain/Orders/OrderTask.cs`; Tests `TO/PaperLists/**`, `TI/Order/PaperLists/**` | PS, PZ | MS 8.3 |
| **PO** Materialschein-Oberfläche | MS M4 | `WEB/order/papers/**`; benannt `web/src/lib/orderStatus.ts`, `WEB/order/orders/papers/orderPaperApi.ts` | PL (Signaturen, gleichzeitig) | MS 8.5 |

### 4.6 Prüfung: Ordner, die mehrere Pakete brauchen

| Ordner | W1 | W2 | W3 | W4 |
|---|---|---|---|---|
| `IT/Application/Items/`, `TIT/Items/` | MV | LZ | PZ | – |
| `O/Application/Common/Ports/` | MV | – | – | PL |
| `O/Domain/Orders/` | – | LZ (`OrderPosition.cs`) | – | PL (`OrderTask.cs`) |
| `O/Infrastructure/Persistence/Orders/` | Koordinator (Zeile in `OrderFoundationRegistration.cs`) | LZ (`OrderTaskConfigurations.cs`) | – | – |
| `O/Application/Integration/` (Unterordner) | MV `Rental/` | LZ `Warehouse/`, `CustomerStorage/` | – | – |
| `IMP/`, `IMP/exports/` | MU | LU | KV | – |
| `I/Warehouse/` (Wurzel) | LK | Koordinator | Koordinator | – |
| `I/Warehouse/<Unterordner>` | LK `Core/`, MV `Rental/` | – | LB `Orders/`, LD `Printing/`, KV `CustomerStorage/` | – |
| `I/Order/<Unterordner>` | MV `Orders/` (eine Datei) | – | – | PL `PaperLists/` |
| `W/Application/Rental/<Teil>` | MK `Common/`, MA `Integration/`, `Jobs/`, MU `Ledger/` | MM `Accounts/`, `Printing/`, MT `Transfers/` | – | – |
| `W/Infrastructure/Rental/<Teil>` | MA `Integration/`, `Jobs/`, MU `Ledger/` | MM `Accounts/`, MT `Transfers/` | – | – |
| `W/Application/CustomerStorage/<Teil>` | – | KK `Common/` | KS `Storage/`, KG `Goods/`, `Corrections/` | – |
| `WEB/order/orders/` und `…/papers/` | – | MM (`OrderHeaderForm.tsx`, G-W22) | – | PO (`papers/orderPaperApi.ts`) |
| `WEB/warehouse/structure/` | – | LS | Koordinator (`WarehousePage.tsx`) | – |

### 4.7 Was der Koordinator je Welle zusammenführt

- **Vor W1:** Verweise des Testprojekts auf `…Warehouse.Infrastructure` und `IMP/Helios.LegacyImport.csproj` (G-W24).
- **Nach W1:** Migration `WarehouseFoundation` (Tabellen LK mit `warehouse_counters`, MK); in
  `DependencyInjection.cs` `AddWarehouseStockPersistence()`, `AddRentalPersistence()`, `AddRentalOffers()`,
  `AddRentalJobs()` und die Lesespeicher-Zeile von MU; `IntegrationRegistration.cs`
  `services.AddHeliosWarehouseIntegration(configuration);`; in `WarehouseIntegrationRegistration.cs`
  `services.AddWarehouseRentalIntegration(configuration);`; `InvoiceIntegrationRegistration.cs` (3.6);
  `OrderFoundationRegistration.cs` `services.TryAddScoped<IOrderRentGoods, UnavailableOrderRentGoods>();` und, falls MV
  einen Lesezugriff baut, dessen Zeile in `O/Infrastructure/DependencyInjection.cs`; `IMP/Program.cs` (fünf
  `rent-…`-Befehle); `appsettings.json` Abschnitte `Helios:Warehouse`, `Helios:Warehouse:Rental` (Nachtläufe in der
  Entwicklung aus); `MenuCatalog.cs` noch nichts (keine Maske). Erster Controller des Moduls (MU): Hinweis zu
  `MvcApplicationPartsAssemblyInfo` in `_auftrag-bau.md`.
- **Nach W2:** Migration `WarehouseCustomerStorage` (KK); Migration des Auftrags (`order_warehouse_deliveries`, zwei
  Indizes); `O/Infrastructure/DependencyInjection.cs` `services.AddOrderWarehouse();`,
  `services.AddOrderCustomerStorage();`; `DependencyInjection.cs` (KK, Lesespeicher MM, MT); `MenuCatalog.cs`
  `["Warehouse"] = "warehouse.stock"`, `["RentAccount"] = "warehouse.rentaccounts"` mit
  `ExtraPermissions` `(".manage", rights => rights.MayDelete)`, `["ProjectTransferRentItem"] = "warehouse.renttransfer"`;
  `screens.tsx` `Warehouse`, `RentAccount`, `ProjectTransferRentItem`; `IMP/Program.cs` (vier `warehouse-…`-Befehle).
- **Nach W3:** Einsatzstellen in `WarehousePage.tsx`; `DependencyInjection.cs` (`StockBookingService`,
  `AddHostedService<WarehouseSyncWorker>()`, Lesespeicher KS, KG); `WarehouseIntegrationRegistration.cs` (Adapter P-L1,
  P-L5, `AddWarehouseCustomerStorageIntegration()`); `PrintingServiceCollectionExtensions.cs`
  `services.TryAddSingleton<IPdfMerger, PdfMerger>();`; `IMP/Program.cs` (`customer-goods`).
- **Nach W4:** `MenuCatalog.cs` `["WarehouseInventory"] = "warehouse.inventory"`, die drei Präfixe des Kundenlagers
  (KE 8.1), die vier des Materialscheins (MS 8.6); `screens.tsx` acht Masken (KO drei, LN eine, PO vier);
  `O/Infrastructure/DependencyInjection.cs` `services.AddOrderPaperListReader();`, `services.AddOrderPaperLists();`,
  `IntegrationRegistration.cs` (Block Auftrag) und `appsettings.json` (`Helios:Order:Papers`) nach MS 8.6.

---

## 5. Reihenfolge der Übernahme

Exporte laufen nur lesend über das Exportskript des Koordinators (`python scripts/20_export_masterdata.py --only <befehl>`
im Projektstamm `XS Analyzer/`, Ausgabe `output/export/masterdata/<Tabelle>.json`). Jeder Befehl läuft zuerst mit
`--dry-run --report`, dann ohne `--dry-run`; alle sind wiederholbar über `LegacyId`. Aufruf:
`Helios.LegacyImport <befehl> --dir <Export-Ordner> --tenant <Guid> [--report]`.

| Schritt | nach | Exporte (`--only`) | Befehle in dieser Reihenfolge | Bemerkung |
|---|---|---|---|---|
| 0 | Voraussetzung | – | `identity`, `departments`, `countries`, `item-groups`, `items`, `customers`, `addresses`, `dossiers`, `orders`, `order-tasks`, `order-positions`, `order-task-addresses` …, `invoices --from-year 2020`, `invoice-number-counter` | `tblItem.json` aus `items` führt `decQtyTotal`, `decQtyAtCustomer` (für `warehouse-stock`); `invoices --from-year 2020` muss vor `rent-links` gelaufen sein (war am 26.11.2026 laut Übernahmestand noch offen; vor Schritt 1 prüfen) |
| 1 | W1 | `rent-accounts`, `rent-journal` (376 MB), `rent-history-counter` | `rent-accounts` → `rent-journal` → `rent-history-counter` → `rent-links` → `rent-period-check` | ME 7.2; `rent-period-check` schreibt nichts und ist Grundlage für G-1; erst danach Mietrechnungen aus Helios verschicken. Danach Rechte: «Löschen» der Maske «Mietkonto» nur bei den Rollen 1 und 35 (G-5). Nachtlauf «Mietverlauf» erst nach `rent-history-counter` einschalten (R-54); sonst meldet `rent-history-counter` Fehler (Rückgabewert 2). «Automatisch schliessen» erst nach Zählung der R-46-Kandidaten ohne Journal und Freigabe des Auftraggebers einschalten (sonst meldet der Mietverlauf sie als «Verkauf» an Abacus, F-11) |
| 2 | W2 | `warehouse-locations` (sieben Dateien), `warehouse-stock` (nur `tblWarehouseDetail`), `warehouse-movements` (622 MB), `warehouse-inventories` | `warehouse-locations` → `warehouse-stock` → `warehouse-movements --from-year 2020` → `warehouse-inventories` | LE 7 ohne `warehouse-occupancy` und ohne eigenen `tblItem`-Export (G-W04, G-W05); setzt `inventory-number` |
| 3 | W3 | `customer-goods` (`tblCustRentGoods`, `tblCustRentGoodsJournal`, `xst_AutoId`) | `customer-goods` (Schritt 1 Güter und Journal, Schritt 2 `customer_storage_positions`, Schritt 3 Belegung) | braucht `warehouse-locations` und `rent-accounts`; einzige Quelle von `tblCustRentGoods.json` und der Belegung; setzt `goods-unique` |
| 4 | W3, im Alltag | – | – | Koordinator: VL-3 (Grenzen 21/21/`true`, Übergangswerte in `appsettings.json:46-48` entfernen) nach G-2 |
| 5 | W4 | – | – | Materialschein und Inventur ohne weitere Übernahme |

`xst_AutoId.json` schreiben `rent-history-counter`, `customer-goods`, `invoice-number-counter`,
`order-number-counters` und `offers` mit wörtlich derselben Abfrage (geprüft: die drei vorhandenen Dateien in
`IMP/exports/` haben dieselbe Abfrage, nur die Kommentare unterscheiden sich); die neuen Exporte übernehmen sie unverändert. Berichte nennen nur alte Schlüssel und
Zahlen.

---

## 6. Fragen an den Auftraggeber (zusammengeführt, nach Wichtigkeit)

| Nr. | Frage | aus | Vorläufige Annahme |
|---|---|---|---|
| G-1 | **Abrechnung der Mietperioden.** Heute rechnen Einzelrechnung und Serie verschieden, in der Serie hängt die Periodenzahl vom Lauftag ab. Gilt künftig eine Regel: Mietartikel in Halbmonaten (je 0.5), Lagermiete in Monaten (je 1), angebrochen zählt ganz, Menge = höchster Bestand der Zelle, fakturiert bis zum letzten abgeschlossenen Rasterende, die Zelle der Rückgabe zählt? | ME 10 Frage 1 | **Entschieden 26.11.2026 (Reg. C-078):** Ja; der Prüflauf `rent-period-check` zeigt vor dem ersten Versand, wie stark das von den fakturierten Beträgen abweicht |
| G-2 | **Fakturierbarkeit von Verkauf und Miete erst nach dem Lagerausgang.** Heute ab Status 21 (Lagerbuchung) bzw. 22 (Lieferschein); der Lieferschein zeigt die gelieferte Menge, nur die Bereiche 305 und 307 die bestellte. Ab wann gilt das im Nachbau, und bleibt der Lieferschein so? | LE 10 Frage 1 (Teil), LE VL-3, MS 10 Frage 2 | Übergangswerte 15/15/`false` bis die Lagerbuchungen (LB, W3) im Alltag laufen, dann 21/21/`true`; Lieferschein wie heute, die Bereiche mit bestellter Menge sind eine Einstellung |
| G-3 | **Handscanner im ERP-Lager und Strichcode.** Wird heute mit Handscannern gebucht (XSStockSD, `SDsp2_*`) – Auslagerung auf Auftrag, Rücknahme, Inventur –, und wird der Strichcode auf Material- und Auftragsschein dafür gescannt? | LE 10 Frage 1, MS 10 Frage 3 | **Entschieden 26.11.2026 (Reg. C-080):** Gescannt wird heute in XS:Lager (WMS), das über eine Schnittstelle an XS:Dispo bucht. Die Scanner gehören in Helios zum WMS (eigener Entwurf, vor der Einführung gebaut); die Maske «Lager» des ERP bucht von Hand. Das Paket «Lager-Scanner» entfällt als eigenes Paket und geht im WMS auf (Anbindung an `IStockBookingService` und `IInventoryCountWriter` bleibt der Weg); Strichcode mit dem WMS |
| G-4 | **WMS-Kundenportal und Android-Scanner bei der Umstellung.** Müssen beide unverändert weiterarbeiten (alte Schnittstelle nachbauen) oder dürfen sie eine neue erhalten? | KE 10 Frage 1 | **Entschieden 26.11.2026 (Reg. C-079):** XS:Lager wird gleichzeitig mit XS:Dispo abgelöst; das WMS wird vor der Einführung in Helios gebaut (alles in einem System), XS:Lager läuft bis zum Stichtag unverändert, keine Übergangsbrücke. Ob Portal und Android-App eine neue Schnittstelle erhalten oder die alte nachgebaut wird, klärt der WMS-Entwurf (vorläufig: neue, gesicherte Schnittstelle). Hält W1 bis W4 nicht auf |
| G-5 | **Rechte im Mietkonto.** «Buchung», «Konto schliessen», «Konto öffnen» sehen heute nur die Rollen «System Admin» und «Disposition mit Rechnugstellung», «Offener Saldo Verkauf» jeder Benutzer der Maske. Wer soll was dürfen? | ME 10 Frage 2 | **Entschieden 26.11.2026 (Reg. C-085):** Verkauf mit «Ändern», die drei anderen mit «Löschen» der Maske «Mietkonto»; nach der Übernahme «Löschen» nur bei den Rollen 1 und 35 |
| G-6 | **Automatisches Schliessen.** Soll der Nachtlauf weiter jede Nacht alle Mietartikel ohne Seriennummer zurückbuchen, schliessen und als «Verkauf» an Abacus melden? | ME 10 Frage 4 | **Entschieden 26.11.2026 (Reg. C-086):** Ja, wie heute |
| G-7 | **Transfer Mietartikel.** Sollen auch geschlossene und ausgeglichene Mietpositionen samt fakturierter Auftragsposition wandern, und darf das Ziel ein abgeschlossenes Dossier sein? | ME 10 Frage 5 | **Entschieden 26.11.2026 (Reg. C-087):** Nur offene Positionen; Ziel offen und nicht gesperrt |
| G-8 | **Lager Inventur.** Im Altsystem gibt es 6 Läufe mit 2'970 Zählungen, aber keine verbuchte Zeile. Wird die Maske gebraucht? | LE 10 Frage 2 | **Entschieden 26.11.2026 (Reg. C-088):** Ja, mit Zählung von Hand (Paket LN, W4) |
| G-9 | **Materialschein bearbeiten.** Nie ein Standort gesetzt, Status 20 an einer Etappe einmal (2016). Wird die Maske benutzt? | MS 10 Frage 1 | **Entschieden 26.11.2026 (Reg. C-082):** Ja, gebaut mit beiden Ansichten |
| G-10 | **Mietverlauf.** 6,2 Mio. Tageszeilen (1,3 GB) für die Excel-Listen übernehmen oder im Altsystem lassen? | ME 10 Frage 3 | **Entschieden 26.11.2026 (Reg. C-089):** Nicht übernommen; Helios beginnt mit dem ersten eigenen Lauf, der Schlüssel der Projektbuchung setzt den alten Zähler fort |

Durch den Gesamtplan erledigt: ME 10 Frage 6 (Erfassung von Mietkonto-Lieferungen von Hand, solange das Lager
fehlt) – die Lagerbuchungen kommen in W3, vor der Einführung ohne Parallelbetrieb; keine Erfassung von Hand.

Die «Annahmen, bei der Abnahme zu bestätigen» der Entwürfe (LE 10.1, ME 10.1, KE 10, MS 9.2) bleiben dort; neu
dazu: Sichtbereich ohne bekannten Bereich nach LE R-L05 auch im Kundenlager (G-W09), keine Korrekturbuchung mit
negativer Menge im Lager (G-W11).

---

## 7. Änderungen an den Entwürfen (mit «(Gesamtplan)» vermerkt)

| Datei | Stelle | Änderung |
|---|---|---|
| `lager-entwurf.md` | Kopf | Vorrang des Gesamtplans |
| ″ | 3 Kopf | ein Kontext für alle Bereiche, Persistenz unter `Persistence/Stock/` |
| ″ | 3.3 | `Quantity` negativ nur aus der Übernahme; `RentSync` und sein Index entfallen |
| ″ | 3.5 | Belegung nur vom Kundenlager; `warehouse-occupancy`, `ReplaceLocationOccupancy` entfallen |
| ″ | 3.6 | Bewegung ohne `RentSync`; `warehouse_counters` für alle Bereiche |
| ″ | 3.7 | Status 20 und 22 nach MS N-01, V-01, V-02 |
| ″ | 4.2 R-L28, R-L33 | Mietkonto über `IRentLedger` in derselben Speicherung; Korrekturbuchung mit negativer Menge entfällt |
| ″ | 5 | Nebenwirkung der Buchung und Abgleich ohne `RentSync`; Ablauf über Modulgrenzen mit `IRentLedger` |
| ″ | 6.1 | P-L2 entfällt, P-L3/P-L4 → modulweite Ports, neu `IWarehousePrintLayoutSource`; Ersatz-Umsetzungen in `AddWarehouseStockPersistence()` |
| ″ | 6.5, 6.7 | `ReplaceLocationOccupancy` entfällt; Capabilities ohne `RentAccount`; Abgrenzung über `IRentLedger` |
| ″ | 7 | `warehouse-occupancy` samt Export und `warehouse-stock.tblItem.sql` entfallen; Reihenfolge ohne `warehouse-occupancy` |
| ″ | 8 Kopf, 8.3, 8.4 | neuer Paketzuschnitt; `NeedsRentSync`, `MarkRentSync`, `RentPending`, `SyncResult.Rent` entfallen; `ReplaceLocationOccupancy` entfällt |
| ″ | 10 | Fragen → G-2, G-3, G-8 |
| `mietkonto-entwurf.md` | Kopf, 3.0 | Vorrang; Ordner der Ports, Lesespeicher, Controller |
| ″ | 2.6, 4.1 | Lager bucht über `IRentLedger` statt über Befehle |
| ″ | 4.3 R-11 | Saldo-Bedingung im Befehl der Maske, `Close` ohne Bedingung |
| ″ | 5 | Dossiers des Transfers über `IWarehouseNames` |
| ″ | 6.1, 6.2, 6.3 | entfallene Ports und Adapter; `IRentItemPricing`; Befehle für das Lager → `IRentLedger`; Registrierung unter `I/Warehouse/Rental/` |
| ″ | 8 Kopf, 8.3, 8.4, 8.5, 8.8 | neuer Paketzuschnitt; `Close`, `Deliver` (VK-1), Zähler; Ordner der Ports; Befehle für das Lager entfallen; Registrierungszeilen |
| ″ | 10 | Fragen → G-1, G-5, G-6, G-7, G-10; Frage 6 erledigt |
| `kundenlager-entwurf.md` | Kopf | Vorrang |
| ″ | 3.1, 3.3, 3.7, 3.8 | Zähler in `warehouse_counters` |
| ″ | 3.5 | VK-1 baut MK; Aufrufe mit `movementId: null` |
| ″ | 4.2 R-KL-18 | `Close` ohne Saldo-Bedingung |
| ″ | 6.1 | nur P-W1, P-W4; modulweite Ports; `WarehouseAccess` |
| ″ | 7.1 | `warehouse-occupancy` entfällt; Zähler |
| ″ | 8.0, 8.1, 8.2 | neuer Paketzuschnitt; Ordner; Registrierung über `WarehouseIntegrationRegistration`; entfallene Datensätze und `ICustomerStorageAccess` |
| ″ | 10 | Frage → G-4 |
| `materialschein-entwurf.md` | Kopf, 8.1, 10 | Paketkürzel PS, PZ, PL, PO und Wellen; Fragen → G-2, G-3, G-9 |
| `rechnung-entwurf.md` | 2.3 | Adapter P-R10 mit MV in W1; Lager mit LB in W3, Umstellung nach G-2 |
| `_auftrag-bau.md` | neuer Abschnitt vor «Muster für Ports» | Lager-Wellen W1 bis W4: Gesamtplan geht den Entwürfen vor, keine Ports zwischen den Bereichen |
| `lager-entwurf.md` | 7 Umsetzungen, 8.1 (Gegenprüfung) | `RentSync` der übernommenen Bewegungen entfällt; `ReplaceLocationOccupancy` aus L2 gestrichen; Testverweis vor W1 (G-W24) |
| `mietkonto-entwurf.md` | 6.4 VM-5, 8.6, 8.8, 10.2 (Gegenprüfung) | Oberfläche von VM-5 mit MM in W2 (G-W22); `DossierRentLink` unter `I/Warehouse/Rental/`; Testverweise vor W1; Abbildung auf `IRentLedger` |
| `kundenlager-entwurf.md` | 3.1, 6.1, 7.4, 8.1, 8.3 (Gegenprüfung) | Belegung und VK-1 nach Gesamtplan; Fehlercode von P-W1 mit dem neuen Kurznamen; Testverweis vor W1; nur die Adapter P-W1, P-W4 mit `AddWarehouseCustomerStorageIntegration()` |
