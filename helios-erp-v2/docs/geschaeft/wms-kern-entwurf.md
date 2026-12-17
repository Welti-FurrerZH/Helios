# Entwurf Bereich «WMS-Kern» (Lagerkunden, Kundenartikel, Seriennummern, Lageraufträge, Buchungen, Übernahme) – Bauplan

Stand: 17.12.2026 (WMS-Welle W6 mit Nachzug 1 und Nachzug W6b nachgeführt, Register A-148 bis A-163; davor 08.12.2026
mit den Entscheiden C-095 und 26.11.2026). Teil 1 der Gliederung
`docs/geschaeft/wms-gliederung.md` (`WG` 4.2). Grundlage:
`docs/geschaeft/warehouse-gesamtplan.md` (`GP`), `geschaeftskern-vertrag.md` (`V`), `_auftrag-bau.md` und das Register
`docs/abweichungen-vom-original.md` Abschnitt C. Gebaut wird in den Paketen WK, WS, WL, WB, WA, WH, WU (Abschnitt 8),
Welle W5 nach W1 bis W4 des `GP` (8.0).

**Vorrang.** Der Gesamtplan geht diesem Entwurf vor (ein Modul `Helios.Modules.Warehouse`, ein Schema `warehouse`, ein
`WarehouseDbContext`, keine Ports und kein `ISender` zwischen den Bereichen, `GP` 1.1, 1.2); der Bereich heisst `Wms`
(`GP:81-84`). Verbindlich sind C-079 (WMS vor der Einführung in Helios gebaut, XS:Lager läuft bis zum Stichtag
unverändert, keine Brücke), C-080 (gescannt wird im WMS) und C-081 (`H/docs/abweichungen-vom-original.md:231-233`).
Ziel des Auftraggebers: alles in einem System; am Stichtag ersetzt Helios XS:Dispo **und** XS:Lager, die Daten beider
Datenbanken liegen danach in der einen PostgreSQL-Datenbank.

Festlegungen, die durchgehend gelten:

- **Teil 1 baut nur Server**: Datenmodell, Regeln, Befehle, Abfragen, Nachtlauf, Übernahme des Bereichs `Wms`. Ohne
  Oberfläche (Teil 2), ohne Geräteschnittstelle und Scanner-Zwischenstände (Teil 3), ohne Portal (Teil 4), ohne
  Tracking-Stufen über 20/30 hinaus (Teil 5).
- Lagerort, Bestand, Bewegung, Inventur und die Maske «Lager» besitzt `LE` (Pakete LK, LS, LB, LN). Teil 1 liefert dort
  nur Spalten (3.7) und bucht Bestand **ausschliesslich** über `IStockBookingService` (`GP` 3.3). Seit dem Entscheid vom
  08.12.2026 liefert Teil 1 dazu den Server der **Handbuchung der Kundenartikel** im Reiter «Artikel-Lagerung» der Maske
  «Lager» (4.12, Paket WH); die Oberfläche baut Teil 2.
- Mit dem Kundenlager (`KE`) gibt es keine gemeinsamen Daten; `location_occupancies` bleibt dort (`KE:278`). Das
  Mietkonto (`ME`) wird nicht gebucht; Teil 1 bedient nur `IRentSerialNumbers` (`GP:259`, `ME:1118-1123`).
- Der WMS-«Mandant» heisst in Helios **Lagerkunde** («Mandant» ist in Helios die Firma, «Bereich» die `Department`;
  `WG` 3.3).
- Rechte-Präfix `warehouse.wms…`, Routen `api/v1/warehouse/wms/…`, Ordner `…/Wms/` je Schicht und `I/Warehouse/Wms/`
  (`GP:81-82`). Mengen `decimal(12,2)` wie `LE`, Beträge `decimal(18,2)`.

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`; `W/`, `O/`, `IT/`, `I/`, `TW/`, `TO/`, `TI/`, `IMP/` wie `GP`
Kopf, dazu `P/` = `helios-erp-v2/src/Modules/Helios.Modules.Project/Helios.Modules.Project.` und `TP/` =
`helios-erp-v2/tests/Helios.Modules.Project.Tests/`):

| Kürzel | Pfad |
|---|---|
| `WSQL/`, `ESQL/` | `output/db/XS_WMS_DATA_Welti/sql/`, `output/db/XS_ERP_V250_Welti/sql/` |
| `WRAW/` | `output/db/XS_WMS_DATA_Welti/raw/` |
| `WCTX/<Maske>` | `output/sys/XS_WMS_SYS_Welti/contexts/<Maske>.resolved.xml` |
| `INV`, `JOBS`, `TM` | `output/inventory/XS_WMS_DATA_Welti.json`, `output/inventory/sql_agent_jobs.json`, `output/analysis/type_master.json` (Typliste des ERP) |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `BLW/` | `decompiled_x/XSWMS/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/` |
| `H/` | `helios-erp-v2/` |
| `GP`, `WG`, `LE`, `KE`, `ME`, `V`, `Reg.` | `H/docs/geschaeft/warehouse-gesamtplan.md`, `wms-gliederung.md`, `lager-entwurf.md`, `kundenlager-entwurf.md`, `mietkonto-entwurf.md`, `geschaeftskern-vertrag.md`, `H/docs/abweichungen-vom-original.md` |

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen; [Unbekannt] =
aus dem Material nicht entscheidbar; «nach A27 3.4» = aus der Analyse übernommen, hier nicht erneut gelesen. Eine
Fundstelle ohne Zusatz ist für diesen Entwurf gelesen. **Zugangsdaten:** `tblCompanyDepartment.strToken`,
`tblUser.strMobilePsw` und die Verbindungsdateien der Programme enthalten Zugangsdaten (Zugangsdaten vorhanden); sie
werden weder gelesen noch exportiert noch übernommen.

**Befundlage vorweg.**

| Befund | Beleg | Art |
|---|---|---|
| Das WMS bucht über 23 Scanner-Prozeduren direkt in die WMS-Datenbank; nur die zwei Umlagerungsprozeduren haben eine Transaktion; unbekannte oder falsch gestellte Seriennummern werden still verworfen, die Rückgabe ist immer `success` | `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveIn.sql:123-126`, `:418`; `…SaveRelocateIn.sql:92-94`; nach A27 Kurzfassung | [Beobachtet] |
| Mengenartikel haben eine «Seriennummer»-Zeile als Artikelcode; die Menge kommt als `Code$Menge`; der Ort eines Mengenartikels hängt an dieser einen Zeile | `…SaveMoveIn.sql:91-111`, `:317-328`; `…SaveMoveOut.sql:104-109`, `:285-289` | [Beobachtet] |
| Seriennummern zeigen im WMS auf die **Bestandszeile** (`tblWarehouseMapping` Typ 7) unter dem Fach, im ERP auf das **Fach** (Typ 4) | `…SaveMoveIn.sql:218-224`; `ESQL/procedures/SDsp_WARE_SaveMoveIn.sql:442`, `:500-503` | [Beobachtet] |
| Zustände im WMS: 0 erfasst, 1 an Lager, 2 an Lager über Auftrag, 3 ausgelagert auf Auftrag, 4 entsorgt, 7 unterwegs (Umlagerung); im ERP zusätzlich 6 «verkauft» und 5 nur im Journal («wieder eingelagert»); die Typliste 1083 nennt 5 «spez. Einlagerung», 6 «Reserve» | nach A27 3.3; `ESQL/procedures/SDsp_WARE_SaveMoveIn.sql:875`, `:930`, `:975`; `ESQL/procedures/usp_CUST_RENT_SaleItemBalanceRentAccountDetail.sql:197`; `TM:1875-1920` | [Beobachtet] |
| Kundenartikel-Positionen (Artikelgruppe der Art 1) erreichen das ERP nie; alle übrigen Positionen spiegelt ein Trigger mit Verweis `intReferenceOrderDID` | `WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82`, `:213-216` | [Beobachtet] |
| Der Lagerkunde eines WMS-Auftrags steht nur im WMS (`tblOrder.intCompDepID`); der Trigger spiegelt ihn nicht | `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:53-54`; `WSQL/triggers/utr_ORDE_UpdOrder.sql:54-96` | [Beobachtet] |
| Die Scanner-Sperre steht in `tblOrderTask.intStatusTransfer` (Personal-Nr.); dieselbe Spalte ist im ERP der Übergabestatus ans Tablet (XOR), in Helios `OrderTask.TransferStatus` | `WSQL/procedures/usp_WMS_SD_ORDE_SaveOrderStatus.sql:56-58`; `O/Domain/Orders/OrderTask.cs:85` | [Beobachtet] |
| Beide Datenbanken vergeben Schlüssel aus demselben Zahlenraum (WMS = Kopie des ERP-Schemas vom 2022-02-01); Helios-Tabellen erlauben je Mandant einen `LegacyId` | `WG` Kurzfassung (c); `IT/Infrastructure/Persistence/Items/ItemConfiguration.cs:87-89` | [Beobachtet] |
| Gruppen und Kategorien des Moduls Artikel sind über den Namen eindeutig (Gruppen je Typ); WMS-Gruppen und -Kategorien gibt es je Lagerkunde | `IT/Infrastructure/Persistence/Groups/ItemGroupConfiguration.cs:38-43`; `…/Categories/ItemCategoryConfiguration.cs:36-38`; `WSQL/procedures/usp_WMS_SD_WARE_GetClientGroupItem.sql:33-62` | [Beobachtet] |
| Im Helios-Code gibt es für den Bereich `Wms` nichts; das Modul Lager ist Gerüst; `IFileStorage` ist nur als Schnittstelle vorhanden | `W/Infrastructure/Persistence/WarehouseDbContext.cs`; `H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IFileStorage.cs:7` (keine Umsetzung im Code gefunden) | [Beobachtet] |

**Entscheide dieses Entwurfs** (Begründung in 3.2): **E-1** Kundenartikel als eigener Stamm im Bereich `Wms`, nicht im
Modul Artikel. **E-2** Kundenartikel-Positionen als eigene Zeilen `wms_order_lines` an der Helios-Etappe, nicht als
Auftragspositionen. **E-3** Bearbeitungsstand und Sperre in `wms_tasks`/`wms_order_lines`, getrennt vom Auftragsstatus.
**E-4** Altschlüssel: eigene Tabellen mit `LegacyId` (Seriennummern zusätzlich `Origin`), Zeilen in Tabellen anderer
Pakete über die Zuordnungstabelle `wms_legacy_keys`; kein eindeutiger Index anderer Pakete wird geändert. **E-5** Eine
Tabelle `serial_numbers` mit Journal für ERP-Mietmaterial und WMS-Kundenartikel, Herkunft `Origin`.

**Abgleich mit den Teilen 2 bis 5 und dem Gesamtplan (26.11.2026, verbindlich).** Gegengeprüft gegen
`wms-masken-entwurf.md`, `wms-scanner-entwurf.md`, `wms-portal-entwurf.md`, `wms-tracking-entwurf.md` und `GP`; Wellen
und Gesamtreihenfolge der Übernahme in `WG` 7. Geändert: (1) `wms_tracking_entries` legt Teil 5 an (Paket TRK, gleiche
Welle); Teil 1 schreibt die Grundstufen 20/30 nur über `IWmsTrackingJournal`, führt keinen Tracking-Stand an Seriennummer
und Journal und übernimmt das Tracking-Journal nicht (1, 3.1, 3.6, 7.1). (2) Die Portal-Felder des Lagerkunden
(Bestätigungs-E-Mail, Bestätigungstext, «alle Preise im Webshop») führt nur Teil 4 (`wms_portal_client_settings`, 3.3).
(3) Der Standort der Scanner-Benutzer liegt nur hier (`wms_user_settings.OrderGroup`); Teil 3 legt kein eigenes Profil an
(3.12). (4) Rechte nur über Masken (4.9). (5) Die Teile 2 bis 5 rufen Teil 1 über die Verträge 6.6; die
Geräteschnittstelle (HTTP) baut allein Teil 3, Teil 1 baut keine Buchungs- und Geräterouten (6.5). (6) WK ohne die
Unterordner der Teile 3 bis 5, WU mit einzeln genannten Übernahme-Dateien (8.1). (7) Welle W4 gleichzeitig mit KO, LN, PL,
PO statt W5 (8.0, 8.1; überholt, siehe Nachführung Punkt 4). (8) Neu: Kennzeichen «WMS-Lagerhaus» an
`storage_locations` (3.7), Vorschau (`DryRun`) für Fachgenerator, Fachlöschung und Abschluss, `MarkSerialsPrinted`,
Prüfungen in `wms-check` (7.6), Fragen Q-WK-5 und Q-WK-6. Die damals vorgesehene Sperre der Handbuchung auf
WMS-Lagerhäusern ist mit der Nachführung gestrichen.

**Nachführung 08.12.2026 (Entscheide des Auftraggebers, Register C-095; verbindlich).**
(1) **Q-WK-5 = `WG` F-14, anders als die Annahme:** Kundenartikel der WMS-Lagerhäuser werden auch am Desktop in der Maske
«Lager» von Hand ein-, um- und ausgebucht. Die Sperre der Handbuchung, ihr Regelname und die zugehörige Abweichung sind
gestrichen. Neu: Befund am Original (2.11, F-WK-31), Regeln der Handbuchung mit Seriennummern (4.12, WR-90 bis WR-99),
Ablauf (5), Paket **WH** mit Signaturen (8.1, 8.9), Erweiterungen des Buchungsdienstes (8.6), Abweichungen A-WK-16 bis
A-WK-19, Frage Q-WK-8 (entschieden 15.12.2026, C-097; Nachführung 17.12.2026).
(2) **Q-WK-2, anders als die Annahme:** «Paletten» werden wie bisher gezählt. Die einheitliche Zählung aus dem Bestand und
das Feld `Definition` sind gestrichen. Das Original zählt an zwei Stellen verschieden; Helios führt deshalb zwei Zahlen
mit eigenem Namen, **«Paletten (Seriennummern)»** und **«Paletten (Lagerjournal)»** (2.9, 4.8 WR-80 bis WR-83 mit
Beispiel, 4.11, A-WK-06 neu gefasst, Frage Q-WK-7).
(3) **Übrige Antworten der Gruppe A:** Q-WK-4 Bereich 301, Sparte 3, je Lagerkunde änderbar (WR-30, 7.3); Q-WK-6 = F-13
Konten für WMS-Benutzer ohne ERP-Konto legt der Administrator nach dem Bericht von Hand an (7.3, 7.6); F-8 keine
automatische Rechnung, die Auswertungen «Schrittkosten je Gebäude/Institut» werden nicht gebaut (W-WK-11); F-1 bis F-5
und F-11 betreffen die Teile 3 und 4 und ändern Teil 1 nicht (F-11: Mietmaterial des ERP-Lagers wird nicht gescannt,
`Origin = 1` der Seriennummern bleibt reine Übernahme und Mietkonto-Anzeige).
(4) **Wellen:** Die Lager-Welle W4 (KO, LN, PL, PO, NZ) läuft ohne WMS-Pakete; es gilt der Rückfall nach `WG` 7.1
Begründung 7: Teil 1 mit TRK, OX und S2 ist **W5**, die übrigen WMS-Pakete W6 und W7 (8.0; `WG` 7.6).

**Nachbesserung 08.12.2026 (nach der Nachprüfung der Nachführung; am Code und am Original geprüft).**
(a) **Recht:** statt des Zusatzrechts `.wmsbook` an der Maske «Lager» (es folgte aus «Ändern» und trennte nichts) eine
eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen», Präfix `warehouse.wms.deskbookings`, ohne
Menüeintrag (4.9, WR-99, VW-6, A-WK-19); dazu die Abfrage `ListWmsDeskClients` (8.9, zehn Routen).
(b) **Handbuchung «aus Auftrag»:** eine abgelehnte Buchung verwirft Sperre und Zustand 21 (5, 8.6, 8.9 mit Pflichttest).
(c) ~~`AlignSerialStock` bucht mit Herkunft 1 in Teilen von 200 Zeilen und zwei Durchgängen~~ – **entfällt (C-097,
A-148; Nachführung 17.12.2026 (1))**: die Angleichung bucht keinen Bestand mehr. Weiter gilt: Vorgangsart 9; die
Übernahme bucht nicht über den Buchungsdienst (WR-97, WR-98, 3.8, 8.3, 8.5).
(d) **Inventur:** WR-23 gilt für sie erst mit VW-5; VW-5 hat Regelname, Ort der Prüfung und erwartetes Testergebnis (8.0, 8.9).
(e) **Paletten:** Seriennummern ohne Fach zählen nur in der Menge; Umlagerungen im Lagerjournal zählen nach der Antwort
auf Q-WK-7 (c) ab Stichtag nur am neuen Fach (C-097; WR-80, WR-81, WR-83, 4.11, A-WK-06).
(f) **Grenzen** der Abfragen von WH (8.9, `WmsDeskLimits`) und vier Stellen im Text (5, 6.6, 7.6, 8.9); neue Abweichungen
A-WK-20 (Inventur) und A-WK-21 (Grenzen); in Teil 2 der Platz der Zeile «Lagerkunde» und W-WM-13.

**Nachführung 17.12.2026 (WMS-Welle W6, Nachzug 1 und Nachzug W6b; Register A-148 bis A-163; nach dem Code).**
(1) **Q-WK-8 = C-097 «im Zweifel gilt der Bestand» (WN, A-148):** `AlignSerialStock` richtet die Seriennummern nach dem
Bestand, nie mehr umgekehrt. Fehlende Seriennummern entstehen aus dem Nummernkreis des Lagerkunden (WR-25, Zustand 0→1,
Bemerkung «Angleichung an Bestand»), überzählige werden nach Vorschau und Auswahl ausgebucht (Zustand 4). Kein Bestand,
keine Bewegung, kein `IStockBookingService`; zwei Schritte `PreviewSerialStockAlignment` und `AlignSerialStock` unter
`IWmsSerialAlignGuard` (Transaktion mit Sperre je Mandant), Werkzeug `wms-align` (3.8, 4.11, 4.12, 7.4, 8.3, 8.5, 8.9,
A-WK-22). Die Regel `wms.align.refused` entfällt.
(2) **Druck (OD, A-149):** das Artikelnummer-Etikett und mit ihm `ListItemNumberLabelData` (Route `item-labels/data`)
entfallen (C-097; Nachzug WAZ, A-157). Seriennummer-Etikett, Infoblatt, Lagerplatz-Etikette und Lieferschein: Teil 2.
(3) **Lageraufträge über den Auftrags-Port (WAK, A-161):** `WmsOrderDraft` und `WarehouseOrderInput` führen Kontakt,
Kostenstelle, Notiz (null = unverändert) und `KeepCustomerContact`; die Referenz wird wie die Kostenstelle auf die Länge
des Auftrags gekürzt. Kopfänderungen der Maske «Auftrag» gehen über `IOrderWmsHeadSync` in die Portaldaten (6.4).
`WarehouseDossier.ClosingDate` liefert den Stand 99 «erledigt» im Portal (Abschlussdatum vor heute).
(4) **Portaldaten (WAP, WUP; A-156, A-163):** eigene Tabelle `wms_order_portal_data`, eine Zeile je Auftrag an Etappe 1
(3.9); `IWmsPortalOrderIntake` und `IWmsPortalOrderDirectory` sind im Kern gebaut (6.6); die Übernahme `wms-orders`
füllt sie aus `tblOrder`/`tblOrderAddress` (7.1, 7.5, A-WK-24).
(5) **«Verfügbar» (WAZ, KLN; A-157, A-162):** `IWmsAvailableStock` – Mengenartikel nur unter Lagerhäusern ohne
«Reparatur», Seriennummern an allen Orten; die Auftragszeile zeigt Bestand minus Reservierung der anderen Zeilen
(WR-62, 6.6, A-WK-23).
(6) **Handscanner (FW, A-159):** `IWmsScanLookup.GetItemLocationsAsync` liefert nur Fächer eines Lagerhauses mit Bestand
(höchstens 200); `WmsItemQuery.OnlySerialItems` filtert vor der Grenze (6.6). Barcode-Regeln mit Versionsmarke (BRV,
A-160) gehören zu Teil 3.
(7) **Excel-Export (KLN, A-162):** eigene Frist `ExportCommandTimeoutSeconds` (600 s, 30 bis 3600) unter
`Helios:Warehouse:Wms:Desk:Reports` (8.2).
(8) **Migration** `20261217121858_WarehouseWmsDevicesPortal` (17.12.2026): Tabellen der Teile 3 und 4, dazu
`wms_order_portal_data` und der Index (tenant_id, order_line_id) auf `serial_number_journal` (3.13, 8.2).
(9) **Offen, folgt mit W7 (A-161, A-162; `WG` 7.7):** Etappe 1 (Adressen, Ausführungsdatum und -zeit) aus der Maske
«Auftrag» in die Portaldaten (Etappen-Port nach dem Muster von `IOrderWmsHeadSync`); Leseseite von `IWmsDocumentArchive`
für die Dokumente der Etappe im Portal (bis dahin nur Portalanhänge); «Verfügbar» nach `IWmsAvailableStock` auch im
Portal-Katalog und in der Artikelauswahl (heute Bestand aller Orte).

Inhalt: 1 Zweck und Abgrenzung · 2 Aufbau des Originals · 3 Datenmodell · 4 Regeln · 5 Abläufe · 6 Schnittstellen ·
7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## 1. Zweck und Abgrenzung

XS:Lager ist das Kontraktlager für externe Lagerkunden: 11 Lagerkunden mit 12 Sparten, 3'453 Artikel mit 2'267 Bildern,
37'677 Seriennummern, 6 Lagerhäuser mit 3'393 Fächern, 6'321 Lageraufträge (`INV`; `WG` 1). Der WMS-Kern bildet in
Helios ab, was heute in der WMS-Datenbank und ihren Prozeduren steckt:

1. **Lagerkunde** mit Sparten, Verweis auf den Helios-Kunden und Vorgaben für Dossiers und Belege.
2. **Kundenartikel** je Lagerkunde mit Zusatzangaben (Masse, FIFO, Charge, Anlage-Nr., Farbe, Material, Eigentümer,
   Menge je Box, Mindest- und Höchstbestand), Bildern, Gruppen, Kategorien und Herstellern.
3. **Seriennummern** beider Datenbanken (WMS 37'677 / Journal 80'382; ERP 104'522 / Journal 3'327'989) mit einem
   Zustandsmodell, Journal, Platzbezug und den Tracking-Grundstufen 20/30; Umsetzung von `IRentSerialNumbers`.
4. **WMS-Lagerorte** im Lagerortbaum von `LE`: Kürzel je Ebene, Masse am Fach, Paletten je Regal, Platzcode
   «Lager-Geschoss-Regal-Fach», Fachgenerator.
5. **Buchungsdienst**: Seriennummern erfassen, Einlagern, Entsorgen, Umlagern (Ausgang, Eingang), Auslagern und
   Einlagern auf Auftrag; jede Buchung ein Vorgang mit Vorgangsschlüssel, eine Speicherung, Fehler je Zeile. Derselbe
   Dienst trägt die **Handbuchung der Kundenartikel** aus der Maske «Lager» (Einlagern, Auslagern, Umlagern in einem
   Schritt, mit oder ohne Lagerauftrag; 4.12).
6. **WMS-Teil des Helios-Auftrags**: Lagerkunde des Auftrags, Kundenartikel-Positionen, Bearbeitungsstand mit Sperre,
   Auftragsliste für Geräte, Anlegen/Ändern/Löschen eines Lagerauftrags (Schnellerfassung, Portal) über Ports zu
   Auftrag, Dossier (Monatsdossier mit Jahr) und Dokumenten (Lieferschein-Ablage), Lagerauftrag abschliessen.
7. **Preismodell** als Daten und Regel samt Schrittkosten; **Nachtlauf Bestandshistorie** mit der Kennzahl «Paletten
   (Seriennummern)», gezählt wie im Original (4.8); **Abfragen** für Druck und Listen; **Übernahme** beider Datenbanken,
   wiederholbar, mit Herkunftskennzeichen.

| Gegenstand | gehört | Teil 1 tut |
|---|---|---|
| Lagerort, Baum, Bestand, Bewegung, Inventur, `IStockBookingService`, Maske «Lager» | `LE` (LK, LS, LB, LN) | liefert Spalten und eine Methode an `StorageLocation` (3.7), bucht nur über den Dienst, legt Fächer über `StorageLocation.Create` an (Fachgenerator); liefert den Server der Handbuchung der Kundenartikel (WH, 4.12) mit einem Schutz vor dem Befehl `BookStock` von LB (WR-98), ohne eine Datei von LB zu ändern |
| Kundengüter, Güterjournal, Belegung | `KE` | nichts (kein gemeinsamer Datensatz) |
| Mietkonto beider Arten | `ME` | setzt `IRentSerialNumbers` um (Liste je Mietzeile, «verkauft») |
| Masken, Drucklayouts, Excel-Ersatzlisten | Teil 2 | liefert Befehle und Abfragen (6.5) |
| Geräteschnittstelle, Anmeldung, Zwischenstände | Teil 3 | liefert Buchungsbefehle, Auftragsliste, Sperre, Haken für Zwischenstände (6.3) |
| Portalkonten, -rechte, Portal-API | Teil 4 | liefert Auftragsbefehle, Preis- und Verfügbarkeitsabfragen |
| Tracking-Stufen 20 bis 39, Tabelle `wms_tracking_entries`, Übernahme des Tracking-Journals | Teil 5 (TRK, TRU) | schreibt beim Buchen auf Auftrag die Grundstufen 20/30 über `IWmsTrackingJournal` (Abgleich 26.11.2026) |

---

## 2. Aufbau des Originals

### 2.1 Wege, die Teil 1 betreffen

| Weg | Was Teil 1 daraus übernimmt | Beleg |
|---|---|---|
| Desktop-Client XSWMS: Masken «Mandant», «Artikel», «Artikelgruppe», «Artikelkategorie», «Artikel-Preismodell», «Auftrag Schnellerfassung», «Auftrag», «Lager» | Daten und Regeln der Masken, darunter die Handbuchung im Reiter «Artikel-Lagerung» der Maske «Lager» (2.11); die Masken selbst baut Teil 2 | `WG` 2.1 |
| Android-App `XSLagerApp`: Hinzufügen, Einlagern, Entsorgen, Umlagern, Aufträge (Aus-/Einlagern), Lagerinformation | Buchungsregeln, Auftragsliste, Sperre; das Gerät baut Teil 3 | nach A27 2, 3 |
| Portal-API `wmsapi`: Auftrag speichern/löschen, Preise | Auftragsbefehle und Preisregel; die API baut Teil 4 | nach A24 2.5, 5 |
| SQL-Agent-Job «WMS save inventory history», täglich 23:00 | Nachtlauf Bestandshistorie | `JOBS:115-129` |
| Trigger `utr_ORDE_*` (7 schreiben ins ERP) | entfallen; ein Auftrag in einer Datenbank | `WG` 3.2 Nr. 3 |

### 2.2 Maske «Mandant» (`WCTX/CompanyDepartment`, Fenster 1040 × 840, Banner «Mandantenverwaltung», `:116`, `:180`)

| Feld (Beschriftung) | Spalte | Beleg | Bemerkung |
|---|---|---|---|
| Name | `strName` | `WCTX/CompanyDepartment:230` | – |
| Nr./Abk. | `intDepNumber`, `strAbbr` | `:232-234` | Nr. = Kundennummer (`intSesamID`) und Rollenname im Portal (`ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:195`) |
| Kunde | `intCustomerID` | `:235-236`, Liste über die Verbindung `ERP` (`:100`) | ERP-Kunde |
| E-mail | `strEMail` | `:263-264` | Mail an den Lagerkunden (Portal-Bestätigung, nach A24 5) |
| Mandantenname | `intText4_tx_key` | `:246-247` | mehrsprachiger Text |
| Auftragsgruppe | `intText5_tx_key` | `:248-249` | Filter der Geräte-Auftragsliste gegen `tblUser.strOccupation` (`WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:83`) |
| Dokumentenkopf Adresse, Dokument AGB, Dokument Fusszeile | `intText1/2/3_tx_key` | `:250-255` | Kopf, AGB, Fusszeile des Lieferscheins WMS (`WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423-425`) |
| «E-Mail für Bestätigung» | `strOtherPagesTray` | `:258-259` | zweckentfremdete Spalte (F-WK-24) |
| «Text für E-Mail Bestätigung» | `intText6_tx_key` (RTF) | `:260-261` | Mailtext des Portals |
| «alle Preise im Webshop anzeigen» | `intPriceID` als Kästchen | `:262` | zweckentfremdete Spalte (F-WK-24) |
| Knopf «Token erzeugen», Speichern als Methode `SaveCompanyDepartment` | `strToken` (Zugangsdaten vorhanden) | `:98`; nach A25 3.4 | Teil 4 |
| Reiter «Sparte»: Name, Nummer, Bemerkungen | `tblCompanyDepartmentBranch` | `:276-287` | die Gliederung nennt sie «Standorte» (12 Zeilen) |

### 2.3 Maske «Artikel», WMS-Zusatz (`WCTX/Item`)

| Teil | Inhalt | Beleg |
|---|---|---|
| Filter | «Mandant Filter» über der Liste | `WCTX/Item:481` |
| Allgemein | Mandant (Pflicht), Bezeichnung, Artikelnr. und 1. bis 4. Artikelnr., Hersteller, Gruppe, Kategorie, «mit Serien-Nr. Ja/Nein», «mit Asset-Nr.», Aktiv, Beschreibung | `:517-550` |
| «weitere Angaben» | Farbe, Material, Besitzer, Preis, «FIFO Artikel», «Artikel mit Chargen-Nr.» | `:581-588` |
| Mengen | Mengeneinheit, Volumen (m³), Mindestmenge (`decQtyMin`), Menge auf Palette, «Menge in Box», Länge, Breite, Höhe (ohne Einheit), Lagerbox, «drucken auf Materialschein (leer)»; Gesamt-, Kunden-, Lager-, reservierte Menge als Anzeige | `:616-640` |
| Bilder | Liste mit Beschreibung, Dateiname, Datentyp | `:652-697` |
| Register «Artikel Seriennummern» | Seriennummer, Status, Bemerkung; «Serien-Nr. Abfragen»; die Gruppe «Seriennummer» mit Anzahl 1 bis 1000 und «Hinzufügen» ist **ausgeblendet** und ruft `usp_ITEM_NewItemSerialNo`, das in der Datenbank fehlt | `:710-760`, `:740`, `:751`, `:250`; Prozedurliste `WSQL/procedures/` |
| Suche nach Seriennummer | Dialog mit Artikelnr., Bezeichnung, Seriennummer, Status, Bemerkung, Datum | `:350-379` |
| Drucken (`PrintItemLists`) | 1 Seriennummer-Etikett, 2 Artikelnummer-Etikett, 3 Infoblatt, 4 «Bild umwandeln» (PNG → JPG, fest für Lagerkunde 10) | `BLW/clsWMS.cs:28-55`, `:336`, `:348` |

[Beobachtet] `decQtyMax` hat kein Maskenfeld; es schreiben nur Portal und Importe (Suche nach `decQtyMax` in
`WSQL/procedures/`: `usp_WEBAPI_ITEM_SaveItem.sql`, `usp_WEBAPI_ITEM_Import*.sql`). `IsFIFOItem` und `IsLotItem` werden
nur gespeichert und gelesen; keine Prozedur wertet sie aus (Suche in `WSQL/`). `tblItem.intType` schreibt das Portal
fest mit 0 (`WSQL/procedures/usp_WEBAPI_ITEM_SaveItem.sql:258`).

### 2.4 Gruppen, Kategorien, Hersteller

`tblItemGroup` (156), `tblItemCategory` (61) und `tblItemManufacturer` (74) tragen `intCompDepID` (Lagerkunde); die
Masken filtern über `GetCompanyDepartmentList` (`WG` 2.2). Die Scanner-Auswahl zeigt Lagerkunden mit Kürzel, dann
Gruppen des Lagerkunden, dann Artikel der Gruppe; eine gescannte Artikelnummer wird über Lagerkunde **und** Nummer
gesucht (`WSQL/procedures/usp_WMS_SD_WARE_GetClientGroupItem.sql:27-65`). Kundenartikel sind Artikel, deren
`intCompDepID` und deren Gruppe auf einen Lagerkunden zeigen (`WSQL/procedures/usp_ITEM_GetItemList.sql:163-164`).
Die Gruppe «Zubehör» (`IsAccessories`) nimmt die Bestandshistorie aus (2.9).

### 2.5 Lagerstruktur des WMS

| Teil | Inhalt | Beleg |
|---|---|---|
| Ebenen | `tblWarehouse` 6, `tblWarehouseFloor` 15, `tblWarehouseRack` 29, `tblWarehouseBin` 3'393, Zuordnung `tblWarehouseMapping` 6'388 (Typ 1 bis 4; Typ 7 = Bestandszeile im Fach); keine Container (`tblContainerLiftvan` 0) | `INV`; nach A27 3.3 |
| WMS-Spalten | `strAbbr` an allen vier Ebenen; Fach `decLength`, `decWidth`, `decHeight`; Regal `intQtyPalette` | `WSQL/tables/tblWarehouseBin.sql`, `tblWarehouseRack.sql` |
| Masse am Fach | der Generator setzt 80 / 120 / 180, also Zentimeter einer Europalette [Abgeleitet]; Container zeigt die Maske in Metern | `WSQL/procedures/usp_WMS_WARE_GenerateWarehouseBin.sql:35-37`; `WCTX/Warehouse:1221-1223` |
| Paletten je Regal | Anzahl Fächer je Gruppe beim (ausgeblendeten) Umstrukturieren am Gerät | `WSQL/procedures/usp_WMS_SD_WARE_GetWarehouseFloorRackBin.sql:57-91` |
| Platzcode | gescannter Text `Lager-Geschoss-Regal-Fach`, zerlegt mit `Split('-', 4)`, das Fach darf `-` enthalten; Suche über die vier Kürzel ohne Eindeutigkeitsprüfung | nach A27 3.2; `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveIn.sql:135-147` |
| Fachgenerator | je Regal Fächer `01` bis `59` × Ebenen `00`, `10`, Name = Kürzel = `NN-EE`, vorhandene Namen übersprungen; feste Werte; kein Aufrufer in Masken oder Code | `…GenerateWarehouseBin.sql:30-37`, `:95-112`, Kopf `:9-11` |
| Fächer löschen | alle Fächer eines Regals **hart**, ohne Prüfung auf Bestand | `WSQL/procedures/usp_WMS_WARE_DeleteWarehouseBinInRack.sql:42-46` |
| «Lagerauftrag abschliessen» (Maske «Lager», Aktion `Request`) | Positionen der Gruppenarten 1 und 3 einer gewählten Etappe mit Status < 30 auf 30 | `WSQL/procedures/usp_WARE_CloseOrderTask.sql:30-40`; `WCTX/Warehouse:519-525` |
| Freigaben | `tblWarehouseShare` 3 Zeilen, Auswahl «Mandant» | `INV`; `WCTX/Warehouse:1061` |

### 2.6 Buchungen am Gerät (Prozeduren `usp_WMS_SD_*`)

| Funktion | Prozedur | angenommene Zustände | Wirkung | Beleg |
|---|---|---|---|---|
| Hinzufügen (Seriennummern erfassen) | `…SaveItemSerialNumber` | neue Nummer; vorhandene (nicht gelöscht) übersprungen | Zustand 0, keine Prüfung des Artikels | nach A27 3.4 |
| Einlagern (frei) | `…SaveMoveIn` | alles ausser 1, 2, 5 (also auch 3, 4, 7) | Bestand + je Artikel und Fach, Zustand 1, Ort = Bestandszeile, Journal «Einlagerung von Scanner», Druckauftrag | `…SaveMoveIn.sql:125-126`, `:158`, `:168-255` |
| Entsorgen | `…SaveMoveOut` | alles ausser 3 bis 7 (also 0, 1, 2) | Zustand 4, Ort leer, Bestand −; fällt der Bestand auf 0, setzt die Prozedur ihn auf die Zahl der noch dort liegenden Seriennummern, sonst wird die Bestandszeile gelöscht und protokolliert | `…SaveMoveOut.sql:124-125`, `:145-155`, `:200-235`, `:399-415` |
| Umlagern Ausgang | `…SaveRelocateOut` | wie Entsorgen | Zustand 7, Ort leer, Bestand −; Journal Art 3 nur mit Herkunft | `…SaveRelocateOut.sql:129-130`, `:150-157` |
| Umlagern Eingang | `…SaveRelocateIn` | nur 7 | Zustand 1 am neuen Fach, Bestand +; kein Bezug zum Ausgang | `…SaveRelocateIn.sql:130-131`; nach A27 3.4 |
| Aufträge: Liste | `usp_WMS_SD_ORDE_GetOrderList` | – | Etappen mit Positionen der Richtung, höchster Positionsstatus < 25, nicht gesperrt, `IsShowInScheduling`, Auftragsgruppe des Lagerkunden = `strOccupation` des Benutzers, Datum heute bis nächster Arbeitstag (Fr +3, Sa +2), für «IET» ohne Grenze; dazu die eigenen gesperrten | `…GetOrderList.sql:28-47`, `:76-86`, `:116` |
| Aufträge: Annehmen / Abbrechen | `usp_WMS_SD_ORDE_SaveOrderStatus` | – | Annehmen: Sperre frei oder eigene und Status < 25 → Positionen der Richtung und Etappe 21, Sperre = Personal-Nr.; Abbrechen: nur der Sperrende → Positionen 15, Zwischenstand gelöscht, Etappe 15 und Sperre frei, wenn alle Positionen 15 | `…SaveOrderStatus.sql:38-82`, `:85-121` |
| Auftrag Auslagern: Abschluss | `…SaveMoveOutOrder` | alles ausser 3 bis 7 | liest den Zwischenstand, Fremdartikel → neue Position, Seriennummer Zustand 3 mit Position und Tracking 30, Bestand −, gelieferte Menge auf die Positionen verteilt, Positionen 25, Sperre frei | `…SaveMoveOutOrder.sql:105-135`, `:175-293`, `:373-470`, `:565-577` |
| Auftrag Einlagern: Abschluss | `…SaveMoveInOrder` | alles ausser 1, 2, 5, 6, 7 (also 0, 3, 4) | Platz je Zeile aus dem Zwischenstand, Zustand 2 mit Tracking 20, Bestand +, Positionen 25 | `…SaveMoveInOrder.sql:109-151`, `:165-176`, `:368-373`, `:463-465` |
| Lagerinformation | `…GetItemInfo`, `…GetBinInfo` | 1, 2 | Seriennummer → Artikel, Bild, Ort; Fach → Artikel und Seriennummern | nach A27 3.4 |
| Prüfung je Scan (Auslagern auf Auftrag) | `…CheckSerialNoInfo` | – | `success`, «Serien-Nr von falschem Kunden», «Serien-Nr falsch», «Serien-Nr ausgelagert» | `WSQL/procedures/usp_WMS_SD_WARE_CheckSerialNoInfo.sql:31-56` |

Jede Buchung schreibt einen Druckauftrag «Smart Device Journal» (`…SaveMoveIn.sql:158`; nach A27 Konsequenz 11). Die
Asset-Nr. (`IsAsset`, `strAssetNo`) ist in der Datenbank vorbereitet; die App übergibt sie nicht (nach A27 3.5).

### 2.7 Lageraufträge

| Weg | Ablauf heute | Beleg |
|---|---|---|
| Schnellerfassung (`WCTX/OrderAdd`) | Block «XS:Dispo»: Bereich/Sparte, Kunde, Dossier, Checkliste (alle Pflicht); Block «XS:Lager»: Mandant/Sparte (Pflicht), Dossier, Checkliste (Pflicht). `SaveAddNewOrder` ruft `usp_WMS_ORDE_CreateOrder` im ERP (Auftrag im gewählten ERP-Dossier, feste Benutzer je Bereich 8 → 252, 6 → 461, sonst 220; dazu 220/221), danach die WMS-Fassung (Monatsdossier je Mandant und Sparte, **nur der Monat verglichen**, Name «XS:Lager Monatsdossier ‹Monat›», Etappe 15, `IsShowInScheduling = 0`, Verweise auf das ERP); Ausnahmen verschluckt | `WCTX/OrderAdd:238-254`; `BLW/clsWMS.cs:382-529`; `ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:40-65`; `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:63-128` |
| Maske «Auftrag» (WMS-Stand) | ERP-Auftragsmaske mit 9 Befehlen auf `ERP`; Positionen aus dem WMS-Artikelstamm und aus ERP-Artikeln (`GetItemListExtERP`); Lieferschein WMS mit Ablage am ERP-Auftragsschritt | `WCTX/Order:1013-1034`; nach A25 5.3 |
| Portal | `usp_WMS_ORDE_SaveOrder` im ERP: Kunde über `intSesamID = Rollenname`, Benutzer fest 669, Dossier = erstes offenes Dossier des Kunden ab Monatsbeginn **ohne** `IsWMS`-Filter, sonst neues «XS:Lager Monatsdossier» mit `IsWMS = 1` im Bereich des jüngsten Dossiers des Kunden dieses Jahres, sonst Bereich 301 / Sparte 3; keine Änderung mehr, sobald Etappe 1 in der Disposition steht; Positionen mit WMS-Artikelschlüssel gegen den **ERP**-Artikelstamm verknüpft | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:194-266`, `:303-327`, `:642-686` |
| Lieferschein WMS | Positionen der Gruppenarten 1 und 3 ohne Lagermiete mit Menge, Raum, Buchstabe der Auftragsart (Liste 1087, Art 6 = «LN»); Kopf, AGB und Fusszeile aus den Texten des Lagerkunden in der Sprache des Kunden | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423-425`, `:736-756` |
| Lagerauftrag abschliessen | 2.5 | `WSQL/procedures/usp_WARE_CloseOrderTask.sql:30-40` |

### 2.8 Preismodell und Schrittkosten (`WCTX/ItemPriceModel`, nur WMS)

Tabellen: Modell (4), Stufen je Auftragsart (29), Stufengruppen (20), Distanzen km von/bis mit «im Web zeigen» (5),
Preise je Kategorie × Distanz × Stufe (32) (`WSQL/tables/tblItemPriceModel*.sql`; `INV`). Preis eines Artikels für
Auftragsart und Lagerkunde = Summe der Preise aller Stufen der Stufengruppe (Lagerkunde, Auftragsart) für die Kategorie
des Artikels und die **erste** Distanz des Lagerkunden (`WSQL/functions/udf_WEBAPI_ITEM_GetItemPrice.sql:42`, `:68-84`,
`:100`). Schrittkosten je Etappe eines Zeitraums: je Position Preis × grössere aus Menge und gelieferter Menge, Distanz
fest 1, Etappen ohne Filter auf den Lagerkunden, Pivot über eine globale Tabelle `##T55`
(`WSQL/procedures/usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:77-101`, `:132-185`, `:252`). Reserviert = Summe der
bestellten Menge offener Auslagerungs-Positionen ohne Lieferung, ohne Filter auf den Lagerkunden
(`WSQL/functions/udf_ITEM_GetItemReserved.sql:17-26`).

### 2.9 Nachtlauf Bestandshistorie

Täglich 23:00 (`JOBS:115-129`) je Zeile von `tblCompanyDepartment` (ohne Löschfilter, also auch gelöschte): ein Lauf
(`…Queue`), eine Summe (`…Total`) und Detailzeilen (`…Detail`). «Paletten» zählt das Original auf **zwei Arten**
(nachgelesen 08.12.2026):

| Stelle | Quelle | Zählweise | Beleg | Art |
|---|---|---|---|---|
| Nachtlauf, Summe je Lagerkunde und Tag (`decTotalPalette`, `decTotalQty`) | `tblItemSerialNo` | Zeilen nicht gelöscht, Gruppe des Artikels nicht «Zubehör», Artikel des Lagerkunden, **Zustand = 1**; gruppiert nach Artikel und `intMappingID` (Bestandszeile Typ 7 unter dem Fach). **Paletten = Zahl der Gruppen mit gesetztem `intMappingID`** (`COUNT(T.intMappingID)`: eine Gruppe mit leerem Fachbezug zählt nicht als Palette, wohl aber in der Menge; Fachbezug 0 – so schreiben ihn die Scanner-Prozeduren, z. B. `WSQL/procedures/usp_WMS_SD_WARE_SaveMoveOut.sql:147` – und ein Fachbezug auf eine nicht mehr vorhandene Bestandszeile zählen als Palette; nachgelesen in der Nachbesserung 08.12.2026), **Menge = Zahl der Zeilen**. Kein Filter auf «mit Seriennummern»: die Artikelcode-Zeile eines Mengenartikels zählt als eine Gruppe mit Menge 1, der Bestand des Mengenartikels zählt nicht | `WSQL/procedures/usp_WMS_WARE_SaveInventoryHistory.sql:28-31` (Lagerkunden), `:54-68` (Gruppen; `:63` Löschfilter, `:64` Zubehör, `:66` Zustand 1, `:67` Gruppierung, `:58` Menge), `:70-84` (Summe; `:75` Paletten, `:76` Menge) | [Beobachtet] |
| Nachtlauf, Detailzeilen | wie oben | je Gruppe Artikelnummer, Bezeichnung, Pfad des Fachs, Menge = Zahl der Seriennummern | `…SaveInventoryHistory.sql:88-105` (`:94` Pfad, `:95` Menge, `:102` Zustand 1), `:107-140` | [Beobachtet] |
| Liste «Paletten heute», Summe (Teil 2 L03) | `tblItemSerialNo` | wie die Summe des Nachtlaufs: Zustand 1, ohne Zubehör, ohne Filter auf «mit Seriennummern»; «Anzahl Paletten» = Zahl der Gruppen mit gesetztem `intMappingID` (`:92`, wie oben) | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:71-95` (`:87` Zustand 1, `:88` Gruppierung, `:91-94` Zahl) | [Beobachtet] |
| Liste «Paletten heute», Detail (L02) | `tblItemSerialNo` | **Zustand 1 und 2**, nur Artikel «mit Seriennummern»; je Artikel und Bestandszeile eine Zeile mit Menge. Die Zeilenzahl ist deshalb nicht die Summe von L03 | `…GetPalettePerCustomer.sql:47-65` (`:60` Zubehör, `:62` `IsSerialNo = 1`, `:63` Zustand 1, 2, `:64` Gruppierung) | [Beobachtet] |
| Liste «Paletten und Lagerorte am Tag» (L04) | Historie des Tages | «Anzahl Paletten pro Artikel» = `decTotalPalette`, «Anzahl Artikel» = `decTotalQty` des Laufs; «Anzahl Lagerorte» = Zahl der verschiedenen Platzpfade in den Detailzeilen des Laufs | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomerLocationDateTotal.sql:29-34`, `:38-43` | [Beobachtet] |
| Liste «Anzahl Paletten am Tag» (L05) | `tblWarehouseJournal` | Saldo je Artikel und Fach aus allen nicht gelöschten Bewegungen der Arten 1, 2, 3 des Lagerkunden bis zum Datum, ohne Zubehör: Art 1 + Menge am Zielfach, Art 2 − Menge am Herkunftsfach, Art 3 **+ Menge am Zielfach, wenn ein Zielfach gesetzt ist, sonst − Menge am Herkunftsfach**. **Paletten = Zahl der Salden > 0 je Artikel und Fach**, deren Fach als Fach (Typ 4) im Baum steht. Zustände der Seriennummern spielen keine Rolle; Mengenartikel zählen je Fach | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomerDateTotal.sql:27-53` (`:29-39` Vorzeichen, `:48` Datum, `:49` Zubehör), `:55-63` (`:60` Typ 4, `:63` Saldo > 0) | [Beobachtet] |
| Liste «Bestand am Tag» (L06) | `tblItemSerialNoJournal` | Menge je Artikel bis zum Datum (Zugänge Zustand 1, 2 minus Abgänge Zustand 3, 4), nur Artikel «mit Seriennummern»; **keine** Palettenzahl | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomerDate.sql:46-66`, `:76-96`, `:106-133` | [Beobachtet] |

Folgen [Abgeleitet]: (a) Die Zahl aus den Seriennummern (Nachtlauf, L03, L04) lässt Stücke im Zustand 2 («an Lager über
Auftrag») aus und zählt einen Mengenartikel höchstens einmal, und nur solange seine Artikelcode-Zeile nach der letzten
Scanner-Buchung im Zustand 1 steht (F-WK-26). (b) Die Zahl aus dem Lagerjournal (L05) kennt diese Lücken nicht, rechnet
aber eine Umlagerung der Desktop-Maske – eine Zeile der Art 3 mit Herkunft **und** Ziel
(`WSQL/procedures/usp_WARE_SaveMoveItem.sql:131-162`) – nur als Zugang am Ziel; der Saldo der Herkunft bleibt stehen (Teil 2 FW-25).
(c) Beide Zahlen weichen deshalb für denselben Lagerkunden und Tag voneinander ab. Die drei Fassungen `…_OldWJ` haben
keinen Aufrufer (W-WK-11).

### 2.10 Datenfluss heute und in Helios

| Heute | In Helios |
|---|---|
| WMS-Auftrag und ERP-Auftrag doppelt, Trigger spiegeln (ohne Art 1) | ein Helios-Auftrag; Kundenartikel-Positionen, Lagerkunde und Bearbeitungsstand im Bereich `Wms` (E-2, E-3) |
| Lagerkunde → ERP-Kunde über `intCustomerID`; Portal über `intSesamID` | `wms_clients.CustomerId` → Modul Kunde; Nummer des Lagerkunden = Kundennummer (WR-02) |
| Seriennummern zweimal (ERP-Mietmaterial, WMS-Kundenartikel) | eine Tabelle `serial_numbers` mit Herkunft (E-5) |
| Lagerorte und Bestände zweimal | ein Lagerortbaum `storage_locations` mit WMS-Spalten, ein `stock_balances` (`LE` 3) |
| Lieferschein-PDF am ERP-Auftragsschritt | Port zur Dokumentablage; bis zu ihrem Bau eigene Ablage (6.1) |
| Monatsdossier im WMS (Monat ohne Jahr) und im ERP (`IsWMS`) | ein Helios-Dossier je Kunde, Monat und Jahr mit `IsWarehouseDossier` (WR-55) |
| Handbuchung am Desktop ändert nur Bestand und Lagerjournal (2.11) | Handbuchung der Kundenartikel führt Seriennummern, Journal und Bestand in einem Vorgang (4.12) |

### 2.11 Handbuchung am Desktop (Maske «Lager» von XS:Lager, Reiter «Artikel-Lagerung»; nachgelesen 08.12.2026)

| Teil | Inhalt | Beleg |
|---|---|---|
| Unterreiter | «Artikel einlagern / Korrekturen», «Artikel auslagern», «Artikel umlagern» | `WCTX/Warehouse:1304-1308` |
| Leiste | Buchungsart (Anzeige), «Einzelner Artikel hinzufügen», «aus Auftrag übernehmen», «Zurücksetzen», «Mietartikel Rücknahme» | `:1309-1317` |
| Erfassung | Bestellung (nur Anzeige), Artikelgruppe, Artikelkategorie (unsichtbar), Artikel\*, Menge\*, Quelle\*, Ziel\*, Beschreibung\* | `:1318-1333` |
| Liste | Artikel, Bestellung, Quelle, Ziel, Menge, Menge (Rücknahme), Beschreibung; «Einträge entfernen»; der Knopf «Aktion» bucht die Liste | `:1334-1360` |
| «Mandant Filter» | Auswahl des Lagerkunden, im Raster unter Unterreitern und Leiste und direkt über «Bestellung» (Nachbesserung 08.12.2026; Teil 2 2.8); ein Wechsel lädt die Artikelliste dieses Lagerkunden | `:1362-1363` (`grid.row="3"`; «Bestellung» `:1318` in `grid.row="4"`); Aufgabe `:527-536` (`GetItem` mit `@intCompDepID`) |
| Orte | Quelle = Orte mit Bestand des Artikels; Ziel = Fach, Container, Liftvan (Typ 4 bis 6) | `:335-357`, `:263-279` |
| Speichern | `SaveWarehouseItemStore` (mit `@IsReturn`), `SaveWarehouseItemRemove`, `SaveWarehouseItemMove` der Geschäftslogik rufen `usp_WARE_SaveSimpleStorage`, `usp_WARE_SaveSimpleRemoval`, `usp_WARE_SaveMoveItem` | `:358-378`, `:588-590`; `BLW/clsWarehouse.cs:30-134`, `:149-255`, `:360-409` |
| Einlagern | ohne Ziel abgebrochen; Bestand + am Ziel, Lagerjournal Art 1 | `WSQL/procedures/usp_WARE_SaveSimpleStorage.sql:85-90`, Kopf `:18-19` |
| Auslagern | Menge 0 bucht nichts; der Bestand darf seit dem 17.11.2016 negativ werden (die Kürzung auf den Bestand ist auskommentiert); mit Auftragsposition: gelieferte Menge + Menge, Position auf Status 30 | `WSQL/procedures/usp_WARE_SaveSimpleRemoval.sql:77-80`, `:107-111`, `:136-144` |
| Umlagern | Menge auf den Bestand gekürzt; ruft Auslagern und Einlagern, löscht deren Journalzeilen und schreibt **eine** Zeile der Art 3 mit Herkunft und Ziel; Fehler nur als Meldung (Schweregrad 10) | `WSQL/procedures/usp_WARE_SaveMoveItem.sql:86-100`, `:104-109`, `:128`, `:131-162`, `:178` |
| «aus Auftrag übernehmen» | Etappen mit Positionen der Gruppenarten 1 und 3 ohne Lagermiete im Status 15 bis 25; Vorschlag je Position im Status 15 bis 29: Artikel, bestellte Menge, Quelle = erste Bestandszeile des Artikels | `WCTX/Warehouse:488-506`; `WSQL/procedures/usp_WARE_GetOrderTaskList.sql:51-65`; `WSQL/procedures/usp_WARE_GetWarehouseStorageInfo.sql:82-93`, `:104-108` |
| «Artikel einlagern» nach Auftrags- und Etappennummer | Vorschlag der Rücknahme: Positionen mit Status > 15 und gelieferter Menge > 0, Gruppenart 1 oder Gruppenart 3 ohne Seriennummern | `WCTX/Warehouse:507-517`; `WSQL/procedures/usp_WARE_GetWarehouseMoveInStorageInfo.sql:109-117` |
| Abschluss | Die Aufgabe «Lagerauftrag abschliessen» hängt am Knopf «Auftrag schliessen» **und** am Speichern einer Auslagerung (`ItemStorage.SaveItemRemove`): nach einer Auslagerung «aus Auftrag» setzt sie die Positionen der gewählten Etappe auf 30 [Bindung beobachtet, Wirkung abgeleitet] | `WCTX/Warehouse:518-526`; `WSQL/procedures/usp_WARE_CloseOrderTask.sql:30-40` |

**[Beobachtet] Die Handbuchung des Originals kennt keine Seriennummern.** Die Suche nach «serial» findet nichts in
`WCTX/Warehouse` (1'374 Zeilen), in `BLW/clsWarehouse.cs`, in
`decompiled_x/XSWMS/XS2.Controller/XS2/Controller/Forms/xsWarehouseManager.cs` und in den Prozeduren
`usp_WARE_SaveSimpleStorage` (697 Zeilen), `usp_WARE_SaveSimpleRemoval` (346), `usp_WARE_SaveMoveItem` (184) und
`usp_WARE_CloseOrderTask`; die Köpfe der drei Buchungsprozeduren nennen als geschriebene Tabellen Bestand, Zuordnung,
Lagerjournal, Auftragsposition, Mietkonto und Artikel, nicht `tblItemSerialNo`
(`usp_WARE_SaveSimpleStorage.sql:18-19`, `usp_WARE_SaveSimpleRemoval.sql:16-17`). Eine Handbuchung am Desktop ändert in
XS:Lager also den Bestand eines Kundenartikels, ohne Zustand und Ort einer Seriennummer zu ändern (F-WK-31). Danach
stimmen Bestand und Seriennummern nicht mehr überein: Die «Selbstheilung» der Scanner-Prozeduren (F-WK-07) überdeckt es
beim nächsten Abgang, und das einzige Werkzeug dafür, `usp_ITEM_SyncItemQtyWithSerialNo` («Syncronize item qty with
actual serial no on stock»), hat keinen Aufrufer (Kopf `:3-9`). Der Nachtlauf (2.9) zählt Seriennummern und sieht eine
Handbuchung deshalb nicht; die Liste L05 zählt das Lagerjournal und sieht sie.

---

## 3. Datenmodell für Helios

### 3.1 Zielmodul, Bereich, Eigentum

Schema `warehouse`, Kontext `WarehouseDbContext` (vorhanden). Namensräume `Helios.Modules.Warehouse.<Schicht>.Wms.<Teil>`.
Entitäten nach dem Muster von `LE` 3 (Kopf): Aggregate sind `AuditableEntity<TId>` (Mandant, Prüfspalten, weiches
Löschen, Versionsmarke `xmin`); reine Anhängetabellen (Journale, Zeilen) sind `Entity<TId>, IAuditable, IAuditStamp,
ITenantScoped, ITenantStamp`. Über Modulgrenzen nur `Guid`.

| Tabelle (Schema `warehouse`) | Aggregat / Entität | legt an | schreibt | liest |
|---|---|---|---|---|
| `wms_clients`, `wms_client_branches` | `WmsClient` mit `WmsClientBranch` | WK | WS; WU | alle Teile |
| `wms_items` | `WmsItem` | WK | WS; WU | alle Teile; LK, LB, LS über den Katalog (6.3) |
| `wms_item_groups`, `wms_item_categories`, `wms_manufacturers` | je eigenes Aggregat | WK | WS; WU | WS, Teil 2, Teil 4 |
| `wms_item_pictures`, `wms_files` | `WmsItemPicture`; `WmsFile` (Inhalt) | WK | WS; WU | WS, Teil 2, 3, 4 |
| `serial_numbers` | `SerialNumber` | WK | WB (alle Buchungen), WL (`IRentSerialNumbers.MarkSoldAsync`); WU | WB, WL, Teil 2 bis 5 |
| `serial_number_journal` | `SerialJournalEntry`, nur anhängen | WK | WB, WL; WU | WL, Teil 2, `ME` über `IRentSerialNumbers` |
| `wms_tracking_entries` | `WmsTrackingEntry` von Teil 5 | TRK (Teil 5, gleiche Welle; `WG` 3.3 nennt Teil 5 als Eigentümer; Abgleich 26.11.2026) | WB nur über `IWmsTrackingJournal` (Stufen 20/30); Teil 5 | Teil 5; WA über `IWmsTrackingReader` (6.6) |
| `wms_bookings` | `WmsBooking` (Vorgang) | WK | WB (auch für die Handbuchung von WH über `IWmsBookingEngine`) | WB (Wiederholung, Beleg) |
| `wms_relocations` | `WmsRelocation` (offene Umlagerung) | WK | WB | WB, WL (Fehlumlagerungen) |
| `wms_orders`, `wms_tasks`, `wms_order_lines` | `WmsOrder` (Wurzel) mit `WmsTask`, `WmsOrderLine` | WK | WA (Auftragsteil, Sperre, Abschluss), WB (gelieferte Menge, Bearbeitungsstand beim Abschluss); WU | WA, WB, Teil 2 bis 4 |
| `wms_line_types` | `WmsLineType` (Auftragsarten der Zeilen, Liste 1087 des WMS) | WK | WU (Übernahme), WS (Pflege) | WA, Teil 2 |
| `wms_task_documents` | `WmsTaskDocument` (Ersatz-Ablage für Lieferschein und Portal-Anhänge) | WK | WA, auch für Teil 2 und 4 über `IWmsTaskDocumentStore` (6.6) | WA, Teil 2, Teil 4 |
| `wms_price_models`, `wms_price_steps`, `wms_price_step_groups`, `wms_price_distances`, `wms_prices` | `WmsPriceModel` mit Teilen | WK | WS; WU | WS, WA (Schrittkosten), Teil 4 |
| `wms_stock_history_runs`, `wms_stock_history_lines` | `WmsStockHistoryRun` mit Zeilen | WK | WL (Nachtlauf); WU (nur Läufe) | Teil 2 |
| `wms_user_settings` | `WmsUserSetting` (Standort bzw. Auftragsgruppe des Benutzers; einzige Quelle, Teil 3 legt kein Profil an) | WK | WS (gepflegt im Reiter «Scanner-Benutzer» der Maske «Handscanner» von Teil 3); WU | WA (Geräteliste), Teil 3 |
| `wms_legacy_keys` | `WmsLegacyKey` (Altschlüssel → Helios-Id) | WK | WU | WU |
| `storage_locations` (LK) | neue Spalten 3.7 | LK; Spalten WK (benannt) | zusätzlich WL (Kürzel, Masse, Kennzeichen WMS-Lagerhaus, Fachgenerator), WU | WL, WB, WH (Orte der Handbuchung, WR-94), Teil 2 |
| `stock_balances`, `stock_movements` (LK) | unverändert | LK | zusätzlich WB über `IStockBookingService`, WU (Übernahme) | WL, Teil 2 |
| `warehouse_counters` (LK) | Schlüssel `wms-serial-label:<Nr>` | LK | WL; WU | WL |

### 3.2 Entscheide E-1 bis E-5

| Nr. | Frage | Entscheid | Begründung | verworfen |
|---|---|---|---|---|
| E-1 | Kundenartikel im Modul Artikel oder eigener Stamm? | **Eigener Stamm `wms_items`** mit Gruppen, Kategorien, Herstellern je Lagerkunde. Bestand und Bewegung tragen die Guid des Kundenartikels als `ItemId`; der modulweite Port `IWarehouseItemCatalog` (`GP` 3.1) wird im Modul um einen Dekorator ergänzt, der Kundenartikel selbst auflöst und nur fremde Ids an den Adapter des Moduls Artikel gibt (6.3) | (1) Gruppen und Kategorien sind im Modul Artikel über den Namen eindeutig (`ItemGroupConfiguration.cs:38-43`, `ItemCategoryConfiguration.cs:36-38`); 156 / 61 Einträge je Lagerkunde kollidierten. (2) 3'453 Kundenartikel erschienen sonst in allen Artikelauswahlen von Offerte, Auftrag und Rechnung. (3) Mit E-2 braucht kein gebautes Modul eine Kundenartikel-Id. (4) Bestand und Buchungsdienst brauchen nur eine Guid, die `IWarehouseItemCatalog` auflöst (`LE` 6.1 P-L4: sonst «Artikel nicht verfügbar»). (5) Original: getrennter Stamm in eigener Datenbank | Modul Artikel mit Zusatztabelle (Gliederung): verlangt Eindeutigkeitsänderung und Filter in drei gebauten Modulen |
| E-2 | Kundenartikel-Positionen als Auftragspositionen oder eigene Zeilen? | **Eigene Zeilen `wms_order_lines`** an Helios-Auftrag und -Etappe; Leistungspositionen bleiben Auftragspositionen | Eine Auftragsposition wäre sofort fakturierbar (`O/Application/Integration/OrderInvoicingOffers.cs:78-85`: jede nicht gelöschte Position bis Status 34), erschiene in «aus Auftrag übernehmen» der Maske «Lager» (`LE` R-L27: Gruppenart 1, Status 20), auf Rüst- und Lieferschein (`MS`) und in der Tablet-Übergabe. Im Original erreichen sie das ERP nie (`utr_ORDE_UpdOrderDetail.sql:80-82`) – getrennte Zeilen bilden das genau ab. Der Lieferschein WMS liest beide Arten (WR-60) | Auftragsposition mit Kennzeichen «nicht fakturieren» (Gliederung): Kennzeichen müsste in Rechnung, Lager, Papieren, Tablet und Rückmeldung beachtet werden |
| E-3 | Bearbeitungsstand des Scanners? | **Getrennt**: Sperre und Bearbeitungsstand in `wms_tasks` und `wms_order_lines` (15 offen, 21 in Bearbeitung, 25 abgeschlossen); der Auftragsstatus folgt den Regeln des Auftrags; nach abgeschlossener Auslagerung auf Auftrag hebt eine Nachmeldung die Helios-Etappe auf 21 (WR-61) | 21/25 heissen im ERP «Lagerausgang gebucht»/«disponiert» (`WG` 3.2 Folge 1); die Sperrspalte ist in Helios die Tablet-Übergabe | Bearbeitungsstand im Auftragsstatus |
| E-4 | Altschlüssel aus zwei Datenbanken? | Eigene Tabellen tragen `LegacyId` (eindeutig je Mandant), `serial_numbers` und Journal zusätzlich `Origin` (1 ERP, 2 WMS; eindeutig `(tenant, origin, legacy_id)`). Zeilen des Bereichs in Tabellen anderer Pakete (`storage_locations`, `stock_balances`, `stock_movements`) und Zuordnungen auf vorhandene Helios-Zeilen (Benutzer, Aufträge, Etappen, Positionen, ERP-Artikel) laufen über `wms_legacy_keys (entity, legacy_id) → target_id` | kein eindeutiger Index eines gebauten Pakets ändert sich; ERP-Altschlüssel bleiben dort, wo die ERP-Übernahmen sie suchen | Spalte «Herkunft» in allen Tabellen (ändert fünf gebaute Indizes); Versatz der WMS-Schlüssel um eine feste Zahl |
| E-5 | Seriennummern beider Datenbanken? | **Eine Tabelle** `serial_numbers` mit `Origin` und `Kind` (1 Seriennummer, 2 Artikelcode eines Mengenartikels), ein Journal `serial_number_journal` mit Menge, Mietzeile, Auftragsposition oder WMS-Zeile; ein Zustandsmodell (3.14) | Gleiche Struktur in beiden Datenbanken (`WSQL/tables/tblItemSerialNo.sql`, `ESQL/tables/tblItemSerialNo.sql`); `IRentSerialNumbers` liest ERP-Nummern, der Buchungsdienst beide | zwei Tabellen |

### 3.3 Lagerkunde: `WmsClient`, `WmsClientBranch` (Tabellen `wms_clients`, `wms_client_branches`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Number` | `int` | ja, eindeutig unter nicht gelöschten | `intDepNumber` (= Kundennummer) |
| `Abbreviation` | `string` (50) | ja | `strAbbr` |
| `Name` | `string` (255) | ja | `strName` |
| `CustomerId` | `Guid` | ja | `intCustomerID` über `Customer.LegacyId` |
| `DepartmentId`, `BranchId` | `Guid` | ja | neu: betreuender Bereich und Sparte des Monatsdossiers (WR-55); Übernahme 7.4 |
| `ResponsibleUserId`, `ConsultantUserId`, `SalesUserId` | `Guid?` | für Monatsdossiers Pflicht | neu, ersetzt die festen Benutzer 220/221/669 (F-WK-20) |
| `OrderChecklistId` | `Guid?` | – | neu: Auftrags-Checkliste der Schnellerfassung und des Portals |
| `Email` | `string` (255) | – | `strEMail`; die Bestätigungs-E-Mail (`strOtherPagesTray`) führt Teil 4 (`wms_portal_client_settings`, Abgleich 26.11.2026) |
| `Texts` | `WmsClientTexts` (`jsonb`: je Sprache de/fr/it/en `DisplayName`, `DocumentHeader`, `Terms`, `DocumentFooter`) | Deutsch | `intText4/1/2/3_tx_key` über `tblTextDetail`; Text 6 (Bestätigungstext) führt Teil 4 |
| `OrderGroup` | `string` (100) | – | `intText5_tx_key` (Deutsch) «Auftragsgruppe»; inhaltlich der **Ort** des Lagerkunden, den die Geräteliste mit dem Standort des Benutzers vergleicht (`WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:27-29`, `:83`); Beschriftung in Teil 2 «Standort (Ort)» |
| (kein Feld) | – | – | `intPriceID` («alle Preise im Webshop») führt Teil 4 als `show_item_prices` (Abgleich 26.11.2026) |
| `DefaultDistanceId` | `WmsPriceDistanceId?` | – | neu (WR-71) |
| `Notes` | `string` | – | `strNotes` |
| `LegacyId` | `int?` | – | `intCompDepID` (WMS) |

`WmsClientBranch`: `ClientId`, `Number` (`intDepBraNumber`), `Abbreviation`, `Name`, `Notes`, `LegacyId`
(`intCompDepBraID`); eindeutig `(client_id, number)` unter nicht gelöschten. Das Portal-Token wird nicht geführt (Teil 4).

### 3.4 Kundenartikel und Stamm je Lagerkunde

**`WmsItem`** (`wms_items`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `ClientId` | `WmsClientId` | ja | `intCompDepID` |
| `Number` | `string` (50) | ja | `strItemNo` |
| `Number1` … `Number4` | `string` (50) | – | `strItemNo1-4` |
| `Name`, `Description` | `string` (500 / Text) | Name ja | `intText1/2_tx_key` Deutsch |
| `Translations` | `jsonb` (fr/it/en: Name, Description) | – | dieselben Texte, Sprachen 3, 4, 1 (nur abweichende, wie `IMP/exports/items.tblItem.sql:4-9`) |
| `GroupId`, `CategoryId`, `ManufacturerId` | Ids des Stamms | – | `intItemGrpID`, `intItemCatID`, `intManufacturerID` |
| `UnitNumber` | `int` | ja | `intUnit` (Liste Mengeneinheit) |
| `Price` | `decimal(18,2)` | ja (0) | `decPurchasePrice` («Preis») |
| `Volume`, `Weight` | `decimal(10,2)`, `decimal(18,4)` | ja (0) | `decVolume`, `decWeight` |
| `Length`, `Width`, `Height` | `decimal(10,2)` | ja (0) | `decLength`, `decWidth`, `decHeight` (Einheit wie erfasst, [Unbekannt]; keine Umrechnung) |
| `MinQuantity`, `MaxQuantity` | `decimal(12,2)` | ja (0) | `decQtyMin`, `decQtyMax` |
| `QuantityInBox`, `QuantityOnPallet` | `decimal(12,2)` | ja (0) | `decQtyInBox`, `decQtyOnPalette` |
| `Color`, `Material`, `Owner` | `string` (200) | – | `strColor`, `strMaterial`, `strOwner` («Besitzer», Gliederung «Eigentümer») |
| `IsFifo`, `IsLot`, `HasAssetNumber`, `HasSerialNumbers`, `IsWarehouseBox`, `IsActive` | `bool` | ja | `IsFIFOItem`, `IsLotItem`, `IsAsset`, `IsSerialNo`, `IsWarehouseBox`, `IsActive` |
| `LegacyId` | `int?` | – | `intItemID` (WMS) |

**`WmsItemGroup`** (`wms_item_groups`): `ClientId`, `Number` (`strNo`), `Name` + `Translations`, `TypeNumber`
(`intType`, Liste 1078; Kundenartikel-Gruppen tragen 1), `IsAccessories`, `IsOrderable`, `SortOrder`, `LegacyId`.
**`WmsItemCategory`** (`wms_item_categories`): `ClientId`, `Number`, `Name` + `Translations`, `LegacyId`.
**`WmsManufacturer`** (`wms_manufacturers`): `ClientId`, `Company`, `Name`, `Street1`, `Street2`, `City`, `PostalCode`,
`CountryId`, `Phone`, `Fax`, `Email`, `Website`, `LegacyId` (Spalten `WSQL/tables/tblItemManufacturer.sql`; `strState`
nur gezählt).

### 3.5 Bilder und Dateien

**`WmsItemPicture`** (`wms_item_pictures`): `ItemId`, `FileId`, `FileName` (255), `ContentType` (100, aus
`strDataType`), `Description`, `PictureType` (`intPictureType`), `SortOrder`, `LegacyId` (`intItemPictureID`).
**`WmsFile`** (`wms_files`): `Id`, `Content` (`bytea`), `ContentType`, `SizeBytes`, `Sha256`. Inhalte liegen getrennt von
den Kopfzeilen, damit Listen nie Bilder laden. Ablage über den modulinternen Vertrag `IWmsFileStore` mit zwei
Umsetzungen: `DatabaseWmsFileStore` (Vorgabe, Tabelle `wms_files`) und `ObjectWmsFileStore` über `IFileStorage`, sobald
eine Umsetzung registriert ist (Einstellung `Helios:Warehouse:Wms:FileStore`, A-WK-07). Dieselbe Ablage trägt die
Ersatz-Ablage der Lieferscheine (`wms_task_documents`, 6.1).

### 3.6 Seriennummern, Journal, Tracking-Grundstufen

**`SerialNumber`** (`serial_numbers`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Origin` | `DataOrigin` (1 ERP, 2 WMS) | ja, fest | Datenbank der Übernahme; neue: 2 für Kundenartikel, 1 für Artikel des Moduls Artikel |
| `Kind` | `SerialKind` (1 Seriennummer, 2 Artikelcode) | ja | 2, wenn der Artikel keine Seriennummern führt (`IsSerialNo = 0`, `…SaveMoveOutOrder.sql:229-230`) |
| `Number` | `string` (200) | ja | `strSerialNo` (ohne Leerzeichen) |
| `ItemId` | `Guid` | ja | Kundenartikel (`wms_items`) bzw. Artikel des Moduls Artikel |
| `ClientId` | `WmsClientId?` | bei `Origin = 2` | Lagerkunde des Artikels (Anzeigekopie für Prüfung und Suche) |
| `State` | `SerialState` (3.14) | ja | `intStatus` |
| `LocationId` | `StorageLocationId?` | – | WMS: übergeordnetes Fach der Bestandszeile (Typ 7); ERP: Fach; 0 → leer |
| `OrderLineId` / `OrderPositionId` | `Guid?` | – | WMS `intOrderDID` (Kundenartikel-Zeile bzw. über `intReferenceOrderDID` die Helios-Position) |
| (kein Tracking-Stand) | – | – | `intStatusTracking` wird nicht übernommen; die letzte Stufe eines Stücks liefert `IWmsTrackingReader` von Teil 5 (WR-T74; Abgleich 26.11.2026) |
| `IsPrinted` | `bool` | ja | `IsPrinted` |
| `LegacyId` | `int?` | – | `intSerialID` |

**`SerialJournalEntry`** (`serial_number_journal`, nur anhängen): `SerialNumberId`, `Origin`, `ItemId`, `Move`
(`SerialMove`: 0 erfasst, 1 Eingang, 2 Ausgang, 3 Umlagerung), `State` (Zustand nach der Bewegung), `Quantity`
(`decimal(12,2)`, 1 bei Seriennummern; neu, F-WK-09), `LocationId?`, `RentAccountLineId?` (`intRentAccountDID` über
`RentAccountLine.LegacyId`), `OrderPositionId?`, `OrderLineId?`, `CustomerId?`, `BookingId?` (Vorgang), `AssetNumber`
(200, `strAssetNo`), `Remarks` (Text), `ReadCount` (`intReadCount`), `CreatedAt`, `CreatedByName`,
`LegacyId` (`intSerialJournalID`), Altvorgang `LegacyQueueId` (`intQueueID`).

**Tracking-Grundstufen** (Abgleich 26.11.2026): Tabelle `wms_tracking_entries` und Entität `WmsTrackingEntry` gehören
Teil 5 (`wms-tracking-entwurf.md` 3.3; Paket TRK in derselben Welle). Der Buchungsdienst (WB) ruft beim Abschluss auf
Auftrag `IWmsTrackingJournal.RecordBaseStagesAsync` (20 Einlagerung, 30 Auslagerung; je Stück mit `OrderId`, `TaskId`,
Zeile, Lagerkunde, Kundenartikel, Seriennummer, Menge) in derselben Speicherung (WR-53, WR-54).

### 3.7 Lagerorte des WMS: Zulieferung an LK (`storage_locations`)

Benannte Änderung an `W/Domain/Locations/StorageLocation.cs` und an der Konfiguration in
`W/Infrastructure/Persistence/Stock/` (Paket WK; LK ist mit W1 abgeschlossen):

| Spalte | Typ | Arten | Herkunft |
|---|---|---|---|
| `abbreviation` | `varchar(50)`, leer erlaubt | 1 bis 4 | `strAbbr` der vier Ebenen |
| `bin_length_cm`, `bin_width_cm`, `bin_height_cm` | `numeric(10,2)` ≥ 0, leer erlaubt | 4 | `decLength`, `decWidth`, `decHeight` des Fachs (cm, 2.5) |
| `pallet_capacity` | `integer` ≥ 0, leer erlaubt | 3 | `intQtyPalette` |
| `is_wms_warehouse` | `boolean`, Vorgabe `false` | 1 | neu (Abgleich 26.11.2026): Kennzeichen «WMS-Lagerhaus» für das Menü «WMS» der Maske «Lager» (Teil 2 WR-M70), WR-30 und die Orte der Handbuchung der Kundenartikel (WR-94; Nachführung 08.12.2026); gesetzt von `wms-locations` |

Methode `StorageLocation.SetWmsAttributes(string abbreviation, decimal? binLengthCm, decimal? binWidthCm, decimal?
binHeightCm, int? palletCapacity, bool isWmsWarehouse = false)` (WR-31; Kennzeichen nur an Art 1); `StorageLocationData` und die Befehle von LS bleiben unverändert. Index
`(tenant_id, parent_id, abbreviation)` gefiltert `abbreviation <> '' AND NOT is_deleted`, **nicht** eindeutig
(WR-32). Die vorhandenen `LengthM`, `BreadthM`, `HeightM` bleiben den Containern (Meter, `LE:159`).

### 3.8 Buchungsvorgang und Umlagerung

**`WmsBooking`** (`wms_bookings`): `BookingId` (Vorgangsschlüssel des Aufrufers, eindeutig je Mandant), `Kind`
(`WmsBookingKind`: 1 Erfassen, 2 Einlagern, 3 Entsorgen, 4 Umlagern Ausgang, 5 Umlagern Eingang, 6 Auslagern auf
Auftrag, 7 Einlagern auf Auftrag, 8 Umlagern in einem Schritt (nur Handbuchung, WR-93; Nachführung 08.12.2026),
9 Angleichung der Seriennummern an den Bestand (nur `AlignSerialStock`, WR-97; legt Seriennummern an oder bucht sie
aus, ohne Bewegung und ohne `StockBookingId`, Herkunft 1; C-097, A-148, Nachführung 17.12.2026)),
`ClientId?`, `TaskId?`, `UserId?`, `Origin` (`StockMovementOrigin` aus `LE`: 1 Maske = Handbuchung, 2 Gerät),
`BookedAt`, `LineCount`, `Result` (`jsonb`: Zeilen, Meldungen, Ids der Bewegungen), `StockBookingId?` (die an
`IStockBookingService` gegebene `BookingId`).

**`WmsRelocation`** (`wms_relocations`): `OutBookingId`, `ItemId`, `SerialNumberId?`, `Quantity`, `OpenQuantity`,
`FromLocationId`, `StartedAt`, `StartedByUserId?`, `InBookingId?`, `ClosedAt?`, `State` (1 offen, 2 abgeschlossen).
Eine Zeile je Seriennummer bzw. je Mengenartikel und Herkunftsfach.

### 3.9 WMS-Teil des Auftrags

**`WmsOrder`** (`wms_orders`, Wurzel): `OrderId` (Helios-Auftrag, eindeutig), `ClientId`, `ClientBranchId?`, `Source`
(1 Schnellerfassung, 2 Portal, 3 Maske, 9 Übernahme), `RequestId?` (Vorgangsschlüssel der Anlage), `PortalAccountId?` (Portalkonto der Anlage, Teil 4 B-4),
`LegacyOrderUserId?` (`tblOrder.intOrderUserID`; damit ordnet Teil 4 den Portal-Bearbeiter übernommener Aufträge zu,
B-6), `LegacyId` (`tblOrder.intOrderID` WMS). **`WmsTask`** (`wms_tasks`): `TaskId` (Helios-Etappe, eindeutig), `OrderId`,
`LockedByUserId?`, `LockedAt?`, `LockedDirection?` (1 Auslagern, 2 Einlagern), `TaskStatusSync` (`SyncState` aus `LE`:
0 keine, 1 offen, 2 erledigt, 3 abgelehnt), `SyncNote`, `ClosedAt?`, `LegacyId` (`intOrderTaskID` WMS).
**`WmsOrderLine`** (`wms_order_lines`): `TaskId`, `OrderId`, `Sequence`, `ItemId` (Kundenartikel), `Quantity`,
`DeliveredQuantity`, `UnitPrice` (`decPrice`, nur Information), `Duration` (`decHRPeriod`), `LineTypeNumber` (Liste
1087 des WMS: 1 Auslagern/Lieferung, 2 Einlagern/Rücknahme, übrige ohne Lagerbewegung), `Room` (`strRoom`),
`ProcessingState` (`WmsProcessingState` 15/21/25), `IsAdditional` (Fremdartikel am Gerät erfasst, WR-46), `LegacyId`
(`intOrderDID` WMS). Die Zeilen hängen am Aggregat `WmsOrder`; geladen wird je Etappe.

**`WmsLineType`** (`wms_line_types`): `Number`, `Letter` (Buchstabe des Lieferscheins, Art 6 «LN»), `Name` +
`Translations`, `CausesIssue` (1), `CausesReceipt` (2). Übernommen aus `tblTypeMaster` Gruppe 1087 des WMS (die
Werte können von der ERP-Liste abweichen: Art 6 ist im ERP «Transport», `TM:1983`; der Lieferschein WMS druckt für Art 6
«LN»; [Unbekannt]).

**`WmsTaskDocument`** (`wms_task_documents`, Ersatz-Ablage): `OrderId`, `TaskId`, `Kind` (1 Lieferschein WMS, 2 Anhang aus dem Portal),
`FileId`, `FileName`, `CreatedAt`, `ArchivedDocumentId?` (gesetzt, sobald die Dokumentablage die Datei übernommen hat).

**`WmsOrderPortalData`** (`wms_order_portal_data`, Nachzug W6, A-156, A-161, A-163; heute in
`W/Application/Wms/Orders/Portal/WmsOrderPortalData.cs`): eine Zeile je Auftrag an Etappe 1, Ersatz der Kopie
`tblOrder`/`tblOrderAddress`, die das alte Portal las. `OrderId`, `TaskId` (Etappe 1), `ClientId`, `OrderNumber`,
`TaskNumber`, `Title` (255), `OrderDate?`, `CustomerReference`, `CostCenter`, `ContactPerson` (je 200), `ContactPhone`,
`ContactMobile` (je 50), `ContactEmail` (255), `ExecutionDate?`, `ExecutionTime?`, `Description`, `Remarks`,
`RequestedStatus` (14 Reservation oder 15 erfasst; 99 = «nicht ändern» wird nie gespeichert, `WmsPortalOrderStatuses`),
`Names1`, `Names2`, `Addresses` (`jsonb`), Versionsmarke `xmin`. Kopfänderungen der Maske «Auftrag» führt
`SyncWmsPortalOrderHead` nach (6.4): ein in der Maske geändertes Feld übernimmt den Wert des Auftrags; ein unverändertes
Feld, das der Auftrag leer oder gekürzt führt (der Portalwert beginnt mit dem Auftragswert), lässt den längeren
Portalwert stehen (Teil 4 WR-P64).

### 3.10 Preismodell

`WmsPriceModel` (`wms_price_models`, Wurzel je Lagerkunde): `ClientId`, `Description`, `LegacyId`.
Teile: `WmsPriceStep` (`wms_price_steps`: `ModelId`, `LineTypeNumber`, `Description`, `SortOrder`, `LegacyId`),
`WmsPriceStepGroup` (`wms_price_step_groups`: `ModelId`, `LineTypeNumber`, `StepId`, `ParentStepId?` (nur aufbewahrt,
seit 20.03.2024 unbenutzt, `udf_WEBAPI_ITEM_GetItemPrice.sql:51-65`), `Description`, `LegacyId`), `WmsPriceDistance`
(`wms_price_distances`: `ClientId`, `Description`, `KmFrom`, `KmTo`, `ShowInPortal`, `LegacyId`), `WmsPrice`
(`wms_prices`: `ModelId`, `CategoryId`, `DistanceId`, `StepId`, `Price decimal(18,2)`, `LegacyId`); eindeutig
`(model_id, category_id, distance_id, step_id)` unter nicht gelöschten.

### 3.11 Bestandshistorie

`WmsStockHistoryRun` (`wms_stock_history_runs`): `ClientId`, `RunDate` (`DateOnly`), `Pallets` (`decimal(18,2)`;
«Paletten (Seriennummern)» nach WR-80, aus `decTotalPalette`), `TotalQuantity` (Zahl der gezählten Seriennummern-Zeilen,
aus `decTotalQty`), `LocationCount` (`int?`; «Anzahl Lagerorte» = Zahl der verschiedenen Fächer der Detailzeilen des
Laufs, WR-82; bei übernommenen Läufen aus den Detailzeilen des Exports gezählt, leer, wenn der Lauf keine Detailzeilen
hatte), `CreatedAt`, `LegacyId` (`intWMSStockHistoryQueueID`); eindeutig `(tenant_id, client_id, run_date)`. Ein Feld
`Definition` gibt es nicht mehr (Nachführung 08.12.2026: eine Zählweise vor und nach dem Stichtag).
`WmsStockHistoryLine` (`wms_stock_history_lines`): `RunId`, `ItemId`, `LocationId?`, `LocationCode` (Momentaufnahme,
200), `ItemNumber`, `ItemName` (Momentaufnahme), `Quantity` (Zahl der Seriennummern der Gruppe, nicht der Bestand).

### 3.12 Benutzer-Einstellungen, Altschlüssel, Zähler

`WmsUserSetting` (`wms_user_settings`): `UserId` (eindeutig), `OrderGroup` (100; aus `tblUser.strOccupation`, das in
Helios «Kaderstufe» heisst, `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Domain/Identity/User.cs:150-151`). Einzige Quelle für den Standort der
Scanner-Benutzer (Abgleich 26.11.2026: Teil 3 legt kein `ScannerProfile` an und pflegt den Wert im Reiter
«Scanner-Benutzer» über `SetWmsUserOrderGroup`); «IET» bleibt ein Standort ohne Datumsgrenze (`UnboundedOrderGroups`,
WR-52), bis F-S7 anders entschieden ist.
`WmsLegacyKey` (`wms_legacy_keys`): `Entity` (`varchar(40)`: `location`, `stock`, `movement`, `user`, `order`, `task`,
`position`, `erp-item`), `LegacyId` (`int`), `TargetId` (`uuid`); Schlüssel `(tenant_id, entity, legacy_id)`. Zähler in
`warehouse_counters` (LK, `GP` 3.3): `wms-serial-label:<Nummer des Lagerkunden>`.

### 3.13 Eindeutige Regeln und Indizes

| Tabelle | Index |
|---|---|
| `wms_clients` | eindeutig `(tenant_id, number)` unter nicht gelöschten; `(tenant_id, customer_id)`; eindeutig `(tenant_id, legacy_id)` |
| `wms_items` | `(tenant_id, client_id, number)` (nicht eindeutig, Prüfung WR-11); `(tenant_id, client_id, group_id)`; eindeutig `(tenant_id, legacy_id)` |
| `serial_numbers` | eindeutig `(tenant_id, origin, number)` unter nicht gelöschten mit `kind = 1`; `(tenant_id, item_id)`; `(location_id)` gefiltert gesetzt; `(tenant_id, client_id, state)`; eindeutig `(tenant_id, origin, legacy_id)` |
| `serial_number_journal` | `(serial_number_id, created_at)`; `(rent_account_line_id)` gefiltert gesetzt; `(booking_id)`; eindeutig `(tenant_id, origin, legacy_id)`; `(tenant_id, order_line_id)` gefiltert gesetzt (Liste L12, Migration `WarehouseWmsDevicesPortal`, 17.12.2026) |
| `wms_bookings` | eindeutig `(tenant_id, booking_id)` |
| `wms_relocations` | `(tenant_id, state, item_id)`; `(serial_number_id)` gefiltert `state = 1` |
| `wms_orders` | eindeutig `(tenant_id, order_id)`; `(tenant_id, client_id)`; eindeutig `(tenant_id, request_id)` gefiltert gesetzt |
| `wms_tasks` | eindeutig `(tenant_id, task_id)`; `(locked_by_user_id)` gefiltert gesetzt; `(task_status_sync)` gefiltert `= 1` |
| `wms_order_lines` | `(task_id, sequence)`; `(tenant_id, item_id, processing_state)` (Reservierung) |
| `wms_order_portal_data` | eindeutig `(tenant_id, order_id)`; `(tenant_id, client_id, …)` je mit `title`, `execution_date`, `order_number`, `cost_center` (Nachzug W6, A-156) |
| `wms_stock_history_runs` | eindeutig `(tenant_id, client_id, run_date)` |
| `storage_locations` | 3.7 |

### 3.14 Zustände

| Gegenstand | Zustand | Bedeutung | an Lager |
|---|---|---|---|
| Seriennummer | 0 `Captured` | erfasst, nicht an Lager | nein |
| | 1 `InStock` | an Lager (freie Einlagerung, Umlagerungs-Eingang) | ja |
| | 2 `InStockReturned` | an Lager über Auftrag (WMS) bzw. nach Rücknahme vom Kunden (ERP) | ja |
| | 3 `Issued` | ausgelagert auf Auftrag / beim Kunden | nein |
| | 4 `Disposed` | entsorgt | nein |
| | 5 `Reactivated` | nur im Journal: wieder eingelagert nach Entsorgung oder Verkauf (ERP) | – |
| | 6 `Sold` | verkauft (ERP, `IRentSerialNumbers.MarkSoldAsync`) | nein |
| | 7 `InTransit` | unterwegs zwischen Umlagerungs-Ausgang und -Eingang | nein |
| Artikelcode (`Kind = 2`) | ohne Zustandslogik | der Bestand des Mengenartikels steht in `stock_balances` | – |
| Kundenartikel-Zeile | 15 / 21 / 25 | offen / in Bearbeitung / abgeschlossen (E-3) | – |
| Etappe (WMS-Teil) | frei / gesperrt (Benutzer, Richtung) | Sperre am Gerät | – |
| Umlagerung | 1 offen / 2 abgeschlossen | – | – |

### 3.15 Was aus Lager, Kundenlager und Mietkonto wiederverwendet wird

| Aus | Was | Wie |
|---|---|---|
| `LE` (LK) | `StorageLocation`, `IStorageLocationRepository`, `IWarehouseTreeReader`, `LocationTree`, `LocationRules`, `StockBalance`, `IStockRepository`, `StockMovement`, `IStockJournalReader`, `WarehouseCounterStore` | lesen; Fächer anlegen über `StorageLocation.Create` (WL); Spalten 3.7 |
| `LE` (LB) | `IStockBookingService.BookAsync` mit `StockBookingRequest` | einziger Weg für Bestand und Bewegung (WR-40) |
| `LE` (LB), für die Handbuchung (4.12) | **unverändert wiederverwendet:** `IStockBookingService` mit `StockBookingService` (`W/Application/Bookings/StockBookingService.cs`), `StockBookingRequest`, `StockBookingLineInput`, `StockBookingResult` (`W/Application/Common/Bookings/StockBookingContracts.cs`), `BookingMode`, `BookingIssue`, `BookingLineRules` (`W/Domain/Rules/BookingRules.cs`), `BookingLimits` (`W/Application/Bookings/BookingSupport.cs`), `StockBookingSession` (`W/Infrastructure/Bookings/`), `StockMovementOrigin.Mask`. **Erweitert im Verhalten, ohne Dateiänderung:** der Befehl `BookStock` (`W/Application/Bookings/BookingCommands.cs`) erhält den vorgeschalteten Schritt `BookStockWmsItemGuard` von WH (WR-98, 8.9); ebenso der Befehl `BookInventoryCorrections` von LN (`W/Application/Inventory/InventoryCommands.cs`) den Schritt `BookInventoryWmsItemGuard` (VW-5, 8.0; Nachbesserung 08.12.2026) | Kundenartikel laufen nie über `BookStock`, sondern über `BookWmsDesk` (8.9) |
| `GP` 3.1 (LK) | `IWarehouseNames` (Kunden, Benutzer mit Abacus-Nr., Bereiche), `IWarehouseItemCatalog`, `IWarehousePrintLayoutSource` | Kunde des Lagerkunden, Personal-Nr., Druckkopf; Katalog mit Dekorator (6.3) |
| `ME` (MK) | `IRentSerialNumbers` (Port), `RentAccountLine.LegacyId` | Umsetzung im Modul (6.3); Zuordnung der ERP-Journalzeilen |
| Teil 5 (TRK, gleiche Welle) | `IWmsTrackingJournal`, `IWmsTrackingReader` | Grundstufen 20/30 beim Buchen; Soll der Einlagerung am Gerät (6.6) |
| `KE` | nichts | – |

---

## 4. Regeln

Jeder Befehl prüft zuerst Recht und Lagerkunde, liest, ändert dann nur Daten des Moduls und speichert genau einmal
(`GP` 1.1); Aufrufe anderer Module nach `V` S-1/S-2.

### 4.1 Lagerkunde

| Nr. | Regel | Original |
|---|---|---|
| WR-01 | Pflicht: Nummer > 0, Kürzel, Name, Kunde, Bereich und Sparte (Sparte gehört zum Bereich). Nummer eindeutig unter nicht gelöschten Lagerkunden. Das Kürzel ist Pflicht, weil die Geräteauswahl nur Lagerkunden mit Kürzel zeigt. | Pflicht Nr./Abk. (`WCTX/CompanyDepartment:232`, Maske `*?`); Auswahl am Gerät nur mit Kürzel (`usp_WMS_SD_WARE_GetClientGroupItem.sql:28-33`); Eindeutigkeit nirgends geprüft |
| WR-02 | Die Nummer ist die Kundennummer des gewählten Kunden; weicht sie ab, Hinweis (kein Fehler, Altdaten). Der Kunde muss aktiv und nicht gelöscht sein (`IWarehouseNames.GetCustomersAsync`). | `intDepNumber = intSesamID` (`ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:195`) |
| WR-03 | Sparten: Nummer > 0, eindeutig je Lagerkunde; Name Pflicht. Löschen weich, nur ohne nicht gelöschte WMS-Aufträge dieser Sparte. | `WCTX/CompanyDepartment:276-287` |
| WR-04 | Löschen eines Lagerkunden: weich, nur ohne Bestand seiner Kundenartikel und ohne offene Kundenartikel-Zeilen. | ohne Prüfung |
| WR-05 | Texte (Mandantenname, Dokumentenkopf, AGB, Fusszeile, Bestätigungstext) je Sprache; gedruckt wird die Sprache des Kunden, sonst Deutsch. | `…InitOrderTaskDeliveryNoteWMS.sql:423-425` |

### 4.2 Kundenartikel, Gruppen, Kategorien, Hersteller, Bilder

| Nr. | Regel | Original |
|---|---|---|
| WR-10 | Ein Kundenartikel gehört genau einem Lagerkunden; Gruppe, Kategorie und Hersteller müssen demselben Lagerkunden gehören. | Filter `intCompDepID` (`usp_ITEM_GetItemList.sql:163-164`) |
| WR-11 | Artikelnummer Pflicht, eindeutig je Lagerkunde unter nicht gelöschten (Prüfung im Befehl, kein Index: übernommene Doppel bleiben, Bericht). | Scan sucht Lagerkunde + Nummer (`usp_WMS_SD_WARE_GetClientGroupItem.sql:56-62`) |
| WR-12 | Mengen und Masse ≥ 0; Höchstbestand 0 = ohne Grenze, sonst ≥ Mindestbestand. FIFO, Charge: nur Kennzeichen, keine Regel (wie Original). | keine Prüfung (Validator `Number.Min0`, `WCTX/Item:623`, `:633`) |
| WR-13 | «mit Seriennummern» lässt sich nur ändern, solange keine Seriennummer und kein Bestand des Artikels besteht. | ohne Prüfung |
| WR-14 | Löschen weich, nur ohne Bestand und ohne Seriennummern im Zustand 1, 2, 7. | ohne Prüfung |
| WR-15 | Gruppen: Name Pflicht, eindeutig je Lagerkunde und Typ; Kategorien: Name eindeutig je Lagerkunde; Löschen nur ohne Artikel. | `IsAccessories` wirkt auf die Historie (WR-80) |
| WR-16 | Bilder: höchstens `MaxPictureBytes` (Vorgabe 10 MB) je Bild, Typen `image/jpeg`, `image/png`, `image/gif`, `image/bmp`; gespeichert wird das Original (keine Umwandlung, W-WK-06). | `picItem varbinary(max)` |

### 4.3 Seriennummern

| Nr. | Regel | Original |
|---|---|---|
| WR-20 | Seriennummer: ohne Leerzeichen, 1 bis 200 Zeichen; eindeutig je Herkunft unter nicht gelöschten Seriennummern (`Kind = 1`). | vorhandene übersprungen (`…SaveItemSerialNumber`, nach A27 3.4); Abfragen mit `TOP 1` |
| WR-21 | Zustandsübergänge (Buchungsdienst): Erfassen → 0; Einlagern frei aus 0, 3, 4, 7 → 1 (aus 4 mit Warnung «war entsorgt», aus 7 schliesst die Umlagerung); Entsorgen aus 0, 1, 2 → 4; Umlagern Ausgang aus 1, 2 → 7; Umlagern Eingang aus 7 → 1; Umlagern in einem Schritt (nur Handbuchung, WR-93) aus 1, 2 → 1 am Zielfach; Auslagern auf Auftrag aus 1, 2 → 3; Einlagern auf Auftrag aus 0, 3, 4 → 2 (aus 4 mit Warnung); Verkauf (nur ERP-Mietmaterial) aus 3 → 6. Jeder andere Übergang wird je Zeile abgelehnt mit Regelname und Zustand. Die Handbuchung der Maske «Lager» benutzt dieselben Übergänge (WR-93). | Statusfilter der Prozeduren (2.6); stilles Verwerfen F-WK-02; die Handbuchung des Originals ändert keinen Zustand (F-WK-31) |
| WR-22 | Platzbezug: an Lager (1, 2) zeigt `LocationId` auf das Fach (Art 4); sonst leer. | Bestandszeile (WMS) bzw. Fach (ERP) |
| WR-23 | Für Artikel mit Seriennummern gilt: Bestand eines Fachs = Zahl der Seriennummern an Lager (Zustand 1, 2) in diesem Fach. Der Buchungsdienst bucht deshalb Bestand immer als Zahl der Seriennummern je Artikel und Fach; das gilt auch für die Handbuchung der Maske «Lager» (WR-91, WR-96), und der Befehl `BookStock` von LB nimmt keine Kundenartikel an (WR-98). Damit ändert kein Buchungsweg von Teil 1 und kein Befehl von LB den Bestand eines Kundenartikels mit Seriennummern ohne Seriennummer. **Ausnahme bis VW-5 (8.0; Nachbesserung 08.12.2026):** die Inventur von LN (`BookInventoryCorrections`) bucht ihre Korrekturen mit Herkunft 3 direkt über `IStockBookingService` und kennt keine Seriennummern; diesen Weg schliesst erst der vorgeschaltete Schritt `BookInventoryWmsItemGuard` (WH, 8.9). Bis er eingebaut ist, gilt die Regel für die Inventur nicht (vor W5 gibt es in Helios keine Kundenartikel; der Schritt kommt mit W5, bevor die Übernahme läuft). Abweichungen (übernommene Altdaten, F-WK-31) zeigt `ListSerialStockDeviations`; angeglichen wird nur bewusst mit `AlignSerialStock` (`system.administrator`, 4.9; WR-97). | stille Angleichung (F-WK-07); Handbuchung ohne Seriennummern (F-WK-31) |
| WR-24 | Artikelcode (`Kind = 2`): genau einer je Mengenartikel; er bestimmt nur den Artikel, nie den Ort. | Ort am Code (F-WK-05) |
| WR-25 | Etikettennummern: `ReserveSerialLabelNumbers(ClientId, Count)` vergibt `Count` (1 bis 1000) Nummern `<Nummer des Lagerkunden, 8 Stellen>-<Zähler, 8 Stellen>` aus `wms-serial-label:<Nr>`; reserviert, noch nicht erfasst. | `usp_ITEM_MakeItemSerialNo.sql:33-42` (ohne `-`); Etiketten mit `-` (`usp_ITEM_LL_GetItemSerialNoLabel.sql:29`); F-WK-23 |
| WR-26 | Journal: jede Zustandsänderung eine Zeile mit Bewegung, Zustand danach, Menge, Ort, Vorgang, Auftrag; nur anhängen. | `tblItemSerialNoJournal` |
| WR-27 | Asset-Nr.: optional je Zeile beim Auslagern auf Auftrag; ein Artikel «mit Asset-Nr.» ohne Angabe gibt eine Warnung (keine Ablehnung). | vorbereitet, nicht übergeben (nach A27 3.5) |

### 4.4 Lagerorte des WMS

| Nr. | Regel | Original |
|---|---|---|
| WR-30 | WMS-Lagerorte sind gewöhnliche Lagerorte von `LE` (Arten 1 bis 4) unter Lagerhäusern mit dem Kennzeichen «WMS-Lagerhaus» (3.7). Die sechs übernommenen Lagerhäuser gehören zum Bereich 301; Bereich 301 und Sparte 3 sind auch die Vorgabe für Lagerkunden ohne Lagerdossier, je Lagerkunde änderbar (entschieden 08.12.2026, Q-WK-4; 7.3). `LE` R-L01 bis R-L06 gelten. | eigene Tabellen (2.5) |
| WR-31 | `SetWmsAttributes`: Kürzel nur an Arten 1 bis 4, an Arten 1 bis 3 ohne `-`; Masse nur an Fächern, ≥ 0; Paletten je Regal nur an Regalen, ≥ 0. | Daten ohne Maske (`WG` 2.1 «Lager») |
| WR-32 | Kürzel eindeutig unter den nicht gelöschten Geschwistern (Prüfung im Befehl; der Index ist nicht eindeutig, übernommene Doppel bleiben und werden berichtet). | ohne Prüfung |
| WR-33 | Platzcode = Kürzel von Lager, Geschoss, Regal, Fach mit `-` verbunden. Auflösen: höchstens vier Teile, der vierte darf `-` enthalten; genau ein nicht gelöschtes Fach muss passen, sonst Regel `wms.location.unknown` bzw. `wms.location.ambiguous`. Ohne Rücksicht auf Gross- und Kleinschreibung, wie das Original. | `Split('-', 4)`, Suche ohne Prüfung (nach A27 3.2) |
| WR-34 | Fachgenerator `GenerateRackBins(RackId, BinFrom = 1, BinTo = 59, LevelFrom = 0, LevelTo = 10, LevelStep = 10, LengthCm = 120, WidthCm = 80, HeightCm = 180)`: Fächer `NN-EE` (zweistellig) mit Name = Kürzel; vorhandene Namen im Regal werden übersprungen; höchstens 2'000 Fächer je Aufruf; eine Speicherung. | feste Werte (`…GenerateWarehouseBin.sql:30-37`, `:95-128`) |
| WR-35 | Fächer eines Regals löschen: weich, nur Fächer ohne Bestand, ohne Seriennummern, ohne Kinder und ohne Belegung (`LE` R-L04); die übrigen werden mit Grund gemeldet. | hart, ohne Prüfung (F-WK-25) |

### 4.5 Buchungsdienst

| Nr. | Regel | Original |
|---|---|---|
| WR-40 | Jede Buchung ist ein Vorgang mit `BookingId` des Aufrufers. Ein zweiter Aufruf mit derselben `BookingId` ändert nichts und liefert das gespeicherte Ergebnis (`wms_bookings`). Bestand und Bewegung laufen nur über `IStockBookingService.BookAsync` mit derselben `BookingId`, `SkipScopeCheck = true` (`LE` 8.4 L3) und `Origin` 1 (Maske) oder 2 (Gerät); Seriennummern, Journal, Tracking, Zeilen und Vorgang werden im selben Befehl geändert und **einmal** gespeichert. | ohne Transaktion, ohne Wiederholschutz (nach A27 Konsequenz 3) |
| WR-41 | Gebucht wird nur, wenn alle Zeilen gültig sind; sonst nichts, Antwort mit Fehlern je Zeile (Regelname, Seriennummer bzw. Artikel, Meldung). Warnungen verhindern die Buchung nicht. | stilles Verwerfen, immer `success` (F-WK-02) |
| WR-42 | Zeilen: Seriennummer **oder** Artikelcode/Kundenartikel mit Menge > 0. Seriennummer unbekannt → `wms.serial.unknown`; Artikel eines anderen Lagerkunden als der Vorgang bzw. der Auftrag → `wms.serial.wrong_client`; Zustand unzulässig → `wms.serial.state` (WR-21). | «Serien-Nr falsch», «von falschem Kunden», «ausgelagert» (`…CheckSerialNoInfo.sql:31-56`) |
| WR-43 | Quelle (Entsorgen, Umlagern Ausgang, Umlagern in einem Schritt, Auslagern): bei Seriennummern ihr Fach; nennt die Zeile dazu eine Quelle (Handbuchung), muss die Seriennummer dort liegen, sonst `wms.serial.not_at_source`. Bei Mengenartikeln das angegebene Fach, ohne Angabe das einzige Fach mit Bestand, sonst `wms.source.required`. Menge ≤ Bestand am Fach, sonst `wms.stock.insufficient` mit vorhandener Menge. | Ort am Code, ohne Bestandsprüfung (F-WK-05, F-WK-06) |
| WR-44 | Ziel (Einlagern, Umlagern Eingang, Einlagern auf Auftrag): Fach über Platzcode (WR-33) oder Id; Fach eingelagert, nicht gelöscht, Art 4. | Platz unbekannt → Bestandszeile ohne Fach (F-WK-03) |
| WR-45 | An `IStockBookingService` geht je Artikel und Fach eine Zeile (Seriennummern gezählt, Mengen summiert), `Description` = Text der Buchung («Einlagerung», «Entsorgung», «Umlagerung Ausgang», «Umlagerung Eingang», «Auslagerung auf Auftrag ‹Nr›-M‹Etappe›», «Einlagerung auf Auftrag ‹Nr›-M‹Etappe›»), `ValueDate` = heute, **ohne** `OrderId`/`TaskId`/`PositionId` (keine Nachmeldung von LB, A-WK-04). Modus: Einlagern und Eingang `Store`, Entsorgen, Ausgang und Auslagern `Remove`, Umlagern in einem Schritt `Move` (eine Bewegung der Art 3 mit Quelle und Ziel, `LE` R-L24). Trägt eine Zeile eine eigene Beschreibung (`WmsBookingLineInput.Description`, Handbuchung), ersetzt sie den Text der Buchung in der Bewegung und steht in `Remarks` des Seriennummer-Journals; Zeilen desselben Artikels und Fachs mit verschiedener Beschreibung werden nicht verdichtet (die Handbuchung lässt sie nicht zu, WR-92). | Texte «… von Scanner …» (2.6); Beschreibung je Zeile der Maske (2.11) |
| WR-46 | Umlagern: Ausgang bucht `Remove` am Quellfach und legt je Seriennummer bzw. Mengenartikel × Fach eine offene Umlagerung an; Eingang nimmt Seriennummern im Zustand 7 und Mengen bis zur offenen Menge des Artikels (älteste Umlagerung zuerst; mehr → `wms.relocation.exceeds_open`) und bucht `Store` am Zielfach; die Umlagerung wird abgeschlossen bzw. vermindert. Offene Umlagerungen älter als `OpenRelocationWarnDays` (Vorgabe 2) zeigt `ListOpenRelocations` («Fehlumlagerungen»). | zwei Buchungen ohne Bezug; Fehlumlagerung = ungerade Zahl der Umlagerungszeilen (`WSQL/procedures/usp_WMS_WARE_GetWrongRelocation.sql`) |
| WR-47 | Erfassen: Lagerkunde, Kundenartikel des Lagerkunden mit Seriennummern, Liste der Nummern; neue erhalten Zustand 0; schon vorhandene werden je Zeile gemeldet (`wms.serial.exists`), die übrigen erfasst (Ausnahme zu WR-41: Erfassen ist zeilenweise, wie Original). Beim Einlagern mit `RegisterMissingSerials` (nur Handbuchung, WR-93) erfasst der Buchungsdienst unbekannte Nummern im selben Vorgang und lagert sie ein; dort gilt WR-41 (alles oder nichts), jede neu erfasste Nummer erhält die Journalzeilen «erfasst» und «Eingang». | vorhandene still übersprungen |
| WR-48 | Druckauftrag je Buchung entfällt; den Beleg liefert `GetWmsBooking(BookingId)` (Teil 2 druckt). | «Smart Device Journal» je Buchung |

### 4.6 Lageraufträge

| Nr. | Regel | Original |
|---|---|---|
| WR-50 | Ein Lagerauftrag ist ein Helios-Auftrag mit einer Zeile in `wms_orders` (Lagerkunde, Sparte). Kundenartikel-Zeilen nur mit Kundenartikeln dieses Lagerkunden; Menge > 0; Auftragsart aus `wms_line_types`. Ändern und Löschen von Zeilen nur im Bearbeitungsstand 15 und ohne gelieferte Menge. | `tblOrder.intCompDepID`; `tblOrderDetail.intOrderTyp` |
| WR-51 | Sperre (Annehmen): nur wenn die Etappe frei oder vom selben Benutzer gesperrt ist und Zeilen der Richtung im Stand < 25 bestehen; setzt Sperre (Benutzer, Zeit, Richtung) und die Zeilen der Richtung auf 21. Sonst «in Bearbeitung von ‹Name›» (`wms.task.locked`) bzw. «abgeschlossen» (`wms.task.completed`). Abbrechen: nur der Sperrende (Administrator immer); Zeilen der Richtung auf 15, Sperre frei, Zwischenstände über den Haken `IWmsTaskReleaseHook` (Teil 3) gelöscht. Der Helios-Auftragsstatus bleibt unberührt. | `…SaveOrderStatus.sql:38-121` |
| WR-52 | Geräteliste `ListDeviceTasks(Direction)` für den angemeldeten Benutzer: Etappen mit Zeilen der Richtung im Stand < 25, Lagerkunde mit Auftragsgruppe = Auftragsgruppe des Benutzers (`wms_user_settings`), Etappe nicht gelöscht und «in Disposition zeigen» (`ShowInScheduling`), frei; Datum der Etappe von heute bis zum nächsten Arbeitstag (Fr → Mo, Sa → Mo, sonst +1 Tag; Feiertage nicht beachtet, wie Original); Auftragsgruppen in `UnboundedOrderGroups` (Vorgabe `["IET"]`) ohne Datumsgrenze; dazu alle vom Benutzer gesperrten. Felder: Auftrags- und Etappennummer «‹Nr›-M‹Etappe›», Lagerkunde, Datum, Stand, Sperre, Bemerkung (Titel, Name der Etappe, Volumen, Anweisungen). | `…GetOrderList.sql:28-116` |
| WR-53 | Auslagern auf Auftrag abschliessen (`CompleteTaskIssue`): Sperre beim Benutzer (`wms.task.not_locked`); Zeilen nach WR-41 bis WR-45; je Kundenartikel wird die Menge auf die Zeilen der Richtung in Reihenfolge verteilt, jede bis zu ihrer offenen Menge, der Rest auf die letzte Zeile nur mit `AllowOverbooking` (sonst `wms.line.overbooked`); ein Kundenartikel ohne Zeile ergibt mit `AllowAdditionalItems` eine neue Zeile (Menge = gescannte Menge, `IsAdditional`), sonst `wms.line.not_on_task`. Seriennummer → 3 mit Zeile, Tracking 30 (mit `OrderId`, F-WK-10); alle Zeilen der Richtung → 25; Sperre frei. | `…SaveMoveOutOrder.sql:175-224`, `:373-470` (Verteilung nur bei «gelieferte Menge = 0», Rest auf die letzte Zeile) |
| WR-54 | Einlagern auf Auftrag abschliessen (`CompleteTaskReceipt`): wie WR-53 mit Richtung 2, Ziel je Zeile (WR-44; unbekannter Platz wird abgelehnt, F-WK-04), Seriennummer → 2 mit Tracking 20. | `…SaveMoveInOrder.sql:145-176`, `:368-373` |
| WR-55 | Monatsdossier: ohne gewähltes Dossier wird der Auftrag ins Monatsdossier gelegt = aktives, nicht abgeschlossenes Dossier mit `IsWarehouseDossier` des Kunden des Lagerkunden, dessen Bestelldatum im Monat **und** Jahr des Ausführungsdatums liegt; fehlt es, legt das Dossier-Modul es an (Bereich, Sparte, Zuständige des Lagerkunden; Name1 «Lager Monatsdossier ‹Monat› ‹Jahr›»). Wiederholbar über den natürlichen Schlüssel. | Monat ohne Jahr (`WSQL/…CreateOrder.sql:66-72`); Portal ohne `IsWMS`-Filter (`ESQL/…SaveOrder.sql:209-219`) |
| WR-56 | Lagerauftrag anlegen (`CreateWmsOrder`, Schnellerfassung und Portal): Lagerkunde, Sparte, Dossier (leer = WR-55), Checkliste (leer = Checkliste des Lagerkunden, sonst die erste Auftrags-Checkliste der Sparte), Kopf, Etappe 1, Adressen, Leistungspositionen, Kundenartikel-Zeilen. Wiederholbar über `RequestId`: zuerst Dossier (WR-55), dann Auftrag `CreateWarehouseOrder` (wiederholbar), dann `EnsureDossierOrderLink` (wiederholbar), zuletzt eigene Zeilen (`V` S-1, S-6). | zwei Datenbanken ohne Transaktion (F-WK-21) |
| WR-57 | Lagerauftrag ändern (`UpdateWmsOrder`): Kopf, Etappe 1, Adressen, Leistungspositionen über das Auftrags-Angebot; Kundenartikel-Zeilen nach WR-50. Aus dem Portal (`Source = 2`) nur, solange Etappe 1 nicht «in Disposition zeigen» ist. | `ESQL/…SaveOrder.sql:264-266` |
| WR-58 | Lagerauftrag löschen: nur ohne gelieferte Menge auf Kundenartikel-Zeilen und ohne Sperre; zuerst Auftrag über den Port (wiederholbar), dann eigene Zeilen weich. | ERP, dann WMS (nach A24 5) |
| WR-59 | Lagerauftrag abschliessen (`CloseWmsTask`, Maske «Lager»): Kundenartikel-Zeilen der Etappe → 25; über den Port werden Auftragspositionen der Gruppenarten 1 und 3 mit Status < 30 auf 30 gesetzt (wie Original); Sperre frei. | `usp_WARE_CloseOrderTask.sql:30-40` |
| WR-60 | Lieferschein WMS (Daten): Kopf über den Port, Texte des Lagerkunden (WR-05), Zeilen = Kundenartikel-Zeilen und Auftragspositionen der Gruppenarten 1 und 3 ohne Lagermiete; je Zeile Buchstabe der Auftragsart, Raum, Menge, gelieferte Menge, Seriennummern der Zeile. Ablage über `IWmsDocumentArchive` (6.1). | `…InitOrderTaskDeliveryNoteWMS.sql:736-756` |
| WR-61 | Nachmeldung nach WR-53: die Helios-Etappe wird über den Port auf 21 angehoben (nie gesenkt); scheitert der Aufruf, gilt die Buchung, `TaskStatusSync = 1`, der Abgleich (`SyncWmsTaskStatuses`, alle 15 Minuten) holt nach (`V` S-2). | Etappe 21 schon beim Annehmen über den Trigger (`utr_ORDE_UpdOrderTask.sql:109-110`) |
| WR-62 | Reserviert je Kundenartikel = Σ (Menge − gelieferte Menge, ≥ 0) der Zeilen der Richtung 1 im Stand < 25; verfügbar = Bestand − reserviert. «Verfügbar» der Auftragszeile (`GET tasks/{id}`, Nachzug W6): Bestand nach `IWmsAvailableStock` (Mengenartikel nur unter Lagerhäusern ohne «Reparatur», in jeder Tiefe; Seriennummern an allen Orten) minus Reservierung der anderen Zeilen; die Maske «Artikel» zählt weiter alle Orte (A-157, A-162, A-WK-23). | volle Menge bei «nicht geliefert», ohne Lagerkunde (`udf_ITEM_GetItemReserved.sql:17-26`) |

### 4.7 Preismodell und Schrittkosten

| Nr. | Regel | Original |
|---|---|---|
| WR-70 | Ein Preismodell je Lagerkunde; Stufen, Stufengruppen, Distanzen und Preise gehören zu ihm; Preise ≥ 0; Distanz `KmFrom ≤ KmTo`. | 4 Modelle, Abfragen nur über den Lagerkunden (`udf_WEBAPI_ITEM_GetItemPrice.sql:68-84`) |
| WR-71 | Preis(Kundenartikel, Auftragsart) = Σ über die Stufen der Stufengruppen (Lagerkunde, Auftragsart) des Preises (Kategorie des Artikels, Distanz, Stufe); Distanz = `DefaultDistanceId` des Lagerkunden, sonst die Distanz mit dem kleinsten `KmFrom`; fehlt ein Preis, zählt 0. | erste Distanz ohne Ordnung (`:42`) |
| WR-72 | Schrittkosten eines Zeitraums und Lagerkunden: Etappen des Lagerkunden mit «in Disposition zeigen» und Datum im Zeitraum; je Kundenartikel-Zeile und Stufe Preis × max(Menge, gelieferte Menge); Ausgabe je Etappe und Stufe (die Pivotierung macht die Liste, Teil 2). | Distanz fest 1, alle Etappen, globale Tabelle (F-WK-28) |

### 4.8 Bestandshistorie und Paletten

| Nr. | Regel | Original |
|---|---|---|
| WR-80 | **«Paletten (Seriennummern)»** (`SerialPallets`; Nachtlauf, Historie, Listen L03 und L04). Nachtlauf `RunWmsStockHistory(Date)` täglich `HistoryTime` (Vorgabe 23:00), je nicht gelöschtem Lagerkunden ein Lauf. Gezählt wird wie im Original aus den **Seriennummern**, nicht aus dem Bestand. Grundmenge: nicht gelöschte Zeilen von `serial_numbers` der Kundenartikel des Lagerkunden (`Origin = 2`, `Kind = 1`) im **Zustand 1** (`InStock`), Gruppe des Kundenartikels nicht «Zubehör»; gruppiert nach Kundenartikel und Fach (`LocationId`). Seriennummern im Zustand 1 **ohne Fach** (nur übernommene Altdaten, 7.3; neue Buchungen verlangen ein Fach, WR-44) bilden je Kundenartikel eine Detailzeile mit leerem Platzcode: sie zählen in `TotalQuantity`, aber **nicht** als Palette und nicht als Lagerort (Nachbesserung 08.12.2026: so zählt das Original eine Gruppe mit leerem Fachbezug, `COUNT(T.intMappingID)` neben `SUM(T.Menge)`; Rest in A-WK-06 e). Dazu je Kundenartikel **ohne** Seriennummern (Mengenartikel) mit Bestand > 0 in mindestens einem Fach, Gruppe nicht «Zubehör», **eine** Gruppe mit Menge 1 (Fach der jüngsten Einlagerung mit Bestand). `Pallets` = Zahl der Gruppen **mit Fach**; `TotalQuantity` = Zahl der Seriennummern der Grundmenge (mit und ohne Fach) + 1 je gezähltem Mengenartikel; Detailzeilen = alle Gruppen mit Artikelnummer, Bezeichnung, Platzcode und Menge. Stücke im Zustand 2 («an Lager über Auftrag») und der Bestand der Mengenartikel zählen nicht (wie bisher, F-WK-26). Wiederholbar je Tag und Lagerkunde (ein zweiter Lauf ersetzt den ersten). | 2.9 Zeilen «Nachtlauf» und L03 (`…SaveInventoryHistory.sql:57-58`, `:67`, `:75-76`; `…GetPalettePerCustomer.sql:88`, `:92`); Mengenartikel im Original über die Artikelcode-Zeile, nur solange sie im Zustand 1 steht (A-WK-06); Lauf auch für gelöschte Lagerkunden (F-WK-27) |
| WR-81 | **«Paletten (Lagerjournal)»** (`JournalPallets`; nur Liste L05, auf Abruf je Lagerkunde und Datum, nicht gespeichert). Saldo je Kundenartikel und Fach aus den nicht gelöschten Bewegungen (`stock_movements`) der Kundenartikel des Lagerkunden mit Valuta ≤ Datum, Gruppe nicht «Zubehör»: Zugang + Menge am Ziel, Abgang − Menge an der Quelle, Umlagerung **wie im Original**: + Menge am Ziel, wenn ein Ziel gesetzt ist (die Quelle bleibt stehen), sonst − Menge an der Quelle. Zahl = Salden > 0 je Kundenartikel und Fach (Art 4). Zustände der Seriennummern spielen keine Rolle; Mengenartikel zählen je Fach. **Fehler des Originals (Nachbesserung 08.12.2026):** ein umgelagertes Stück zählt damit am alten und am neuen Fach, bis es am alten Fach abgeht. **Berichtigt ab dem Stichtag (C-097, Antwort auf Q-WK-7 (c), 15.12.2026):** − Menge an der Quelle **und** + Menge am Ziel, das Stück zählt nur am neuen Fach. Einstellung `Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins`: Code-Vorgabe `false` (Rechnung des Originals, für Vergleiche), `appsettings.json` `true` ab Stichtag; ein Wert für alle Lagerkunden, kein Wechsel innerhalb eines Verrechnungsmonats. | 2.9 Zeile L05 (`…GetPalettePerCustomerDateTotal.sql:29-39`); Fehler des Originals bei Umlagerungen mit Herkunft und Ziel (2.9 Folge b; Teil 2 FW-25; A-WK-06 b) |
| WR-82 | **«Anzahl Lagerorte»** (`LocationCount`; Liste L04) = Zahl der verschiedenen Fächer in den Detailzeilen des Laufs. Der Nachtlauf speichert sie am Lauf (3.11), damit L04 auch für übernommene Tage ohne Detailzeilen rechnet (Q-WK-1). L04 zeigt je Lagerkunde und Tag «Anzahl Lagerorte», «Paletten (Seriennummern)» und «Menge». Die Liste L02 (Detail zu «Paletten heute») zeigt wie bisher Seriennummern im Zustand 1 **und** 2 je Kundenartikel mit Seriennummern und Fach; ihre Zeilenzahl ist nicht die Zahl von L03 (Teil 2 WR-M83, FW-16). | 2.9 Zeilen L02 und L04 |
| WR-83 | Benennung: Wo Helios eine der beiden Zahlen zeigt, druckt oder exportiert, steht der volle Name «Paletten (Seriennummern)» bzw. «Paletten (Lagerjournal)»; das blosse Wort «Paletten» ohne Zusatz steht in keiner Liste. Übernommene Läufe (`wms-history`) behalten die Zahl des Originals; am Stichtag bricht die Zeitreihe nicht. Der Prüflauf `wms-check` rechnet am letzten übernommenen Lauftag je Lagerkunde «Paletten (Seriennummern)» aus den übernommenen Daten nach und meldet die Abweichung zur übernommenen Summe. Erwartet ist 0 bis auf zwei benannte Reste, die der Prüflauf je Lagerkunde einzeln ausweist: Mengenartikel (2.9 Folge a) und Seriennummern im Zustand 1 ohne Fach, getrennt nach Ursache im Original – Fachbezug leer (zählt im Original nicht als Palette, in Helios auch nicht), Fachbezug 0 und Fachbezug auf eine nicht vorhandene oder fachlose Bestandszeile (zählen im Original je Artikel und Fachbezug als Palette, in Helios nicht; A-WK-06 e). Welche der beiden Zahlen der Auftraggeber verrechnet, ist offen (Q-WK-7). | zwei Zählweisen ohne eigenen Namen (2.9) |

**Beispiel zu WR-80 bis WR-82.** Lagerkunde K, Stand am Abend des 30.11.; alle Stücke kamen über Buchungen an ihr Fach.

| Fach | Kundenartikel | Seriennummern an Lager | Bestand |
|---|---|---|---|
| `H1-00-R01-01-00` | X (mit Seriennummern) | 3 im Zustand 1, 2 im Zustand 2 | 5 |
| `H1-00-R01-01-00` | Y (mit Seriennummern) | 1 im Zustand 1 | 1 |
| `H1-00-R01-02-00` | X (mit Seriennummern) | 4 im Zustand 1 | 4 |
| `H1-00-R01-02-00` | Z (Mengenartikel) | – | 250 |
| `H1-00-R01-03-00` | W (mit Seriennummern) | 2 im Zustand 2 | 2 |
| `H1-00-R01-03-00` | V (mit Seriennummern, Gruppe «Zubehör») | 6 im Zustand 1 | 6 |

| Zahl | Wert | Gezählt | Nicht gezählt |
|---|---|---|---|
| «Paletten (Seriennummern)» (Nachtlauf, L03, L04) | **4**, Menge 9 | (X, …-01-00) 3 · (Y, …-01-00) 1 · (X, …-02-00) 4 · (Z) 1 | die 2 Stück X im Zustand 2; W (nur Zustand 2); V (Zubehör); der Bestand 250 von Z |
| «Anzahl Lagerorte» (L04) | **2** | …-01-00, …-02-00 | …-03-00 (keine Detailzeile) |
| Zeilen der Liste L02 | 4 | (X, …-01-00) 5 · (Y, …-01-00) 1 · (X, …-02-00) 4 · (W, …-03-00) 2 | Z (Mengenartikel), V (Zubehör) |
| «Paletten (Lagerjournal)» (L05) | **5** | (X, …-01-00) · (Y, …-01-00) · (X, …-02-00) · (Z, …-02-00) · (W, …-03-00) | V (Zubehör) |

### 4.9 Rechte

Abgleich 26.11.2026: Helios vergibt Rechte nur je Maske (Präfix mit `.view`, `.edit`, `.delete` und Zusatzrechte,
`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/MenuCatalog.cs:131-173`); ein
Recht ohne Maske lässt sich nicht vergeben. Die Befehle von Teil 1 prüfen deshalb die Rechte der Masken von Teil 2
(`wms-masken-entwurf.md` 3.5), Teil 3 (`wms-scanner-entwurf.md` 8.8) und Teil 4. Die Kurzformen in 5, 6.5 und 8.4 bis 8.7
sind nach dieser Tabelle zu lesen.

| Kurzform (Entwurf) | verbindliches Recht (Maske) | wofür |
|---|---|---|
| `wms.clients.view/.edit/.delete` | `warehouse.wms.clients.*` («Lagerkunde», `WmsClient`) | Lagerkunden, Sparten |
| `wms.clients.edit` bei `SetWmsUserOrderGroup` | `warehouse.wms.scannersetup.view/.edit` («Handscanner», Teil 3) | Standort der Scanner-Benutzer |
| `wms.items.*` | `warehouse.wms.items.*` («Kundenartikel»); Gruppen `warehouse.wms.itemgroups.*`, Kategorien `warehouse.wms.itemcategories.*`, Hersteller `warehouse.wms.manufacturers.*` | Kundenartikel, Bilder, Seriennummern lesen, Etikettennummern, Druckkennzeichen |
| `wms.pricing.*` | `warehouse.wms.pricemodels.*` («Artikel-Preismodell»); `ListStepCosts` auch mit `warehouse.wms.reports.view` | Preismodell, Schrittkosten |
| `wms.orders.edit` (Anlegen aus der Maske) | `warehouse.wms.quickorders.edit` («Auftrag Schnellerfassung») | `CreateWmsOrder` mit `Source = 1` |
| `wms.orders.view/.edit/.delete` (WMS-Teil am Auftrag) | `order.orders.view/.edit/.delete` (Maske «Auftrag», als Zeichenkette) | Kundenartikel-Zeilen, Lieferschein-Daten, Löschen |
| `wms.orders.edit` bei `CloseWmsTask` | `warehouse.stock.wmsclosetask` (Zusatzrecht der Maske «Lager») | Lagerauftrag abschliessen |
| `wms.locations.edit` | `warehouse.stock.wmsbins`; Fächer löschen `warehouse.stock.wmsbinsdelete` | Kürzel, Masse, Kennzeichen, Fachgenerator, Fächer löschen |
| `wms.bookings.edit` | `warehouse.wms.scanner.edit`, Entsorgen `warehouse.wms.scanner.delete` (Teil 3 WR-S06) | Buchungen und Aufträge am Gerät; geprüft im Befehl von Teil 3 |
| `wms.desk.edit` (Handbuchung der Kundenartikel, 4.12; Nachführung und Nachbesserung 08.12.2026) | `warehouse.stock.edit` (Maske «Lager») **und** `warehouse.wms.deskbookings.edit` (eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen», ohne Menüeintrag); Auswahllisten und Vorprüfung: `warehouse.stock.view` **und** `warehouse.wms.deskbookings.view` | `BookWmsDesk` und die Abfragen 8.9; geprüft in Befehl und Abfragen von WH |
| `wms.admin` (Sperre fremder Benutzer) | `warehouse.wms.scannersetup.delete` (Teil 3, F-S9) | Sperre aufheben |
| `wms.admin` (`AlignSerialStock`, Nachtlauf und Abgleich von Hand) | `system.administrator` (`GP` G-W10) | Verwaltung |
| – | `warehouse.wms.portalaccess.*` (Teil 4), `warehouse.wms.tracking.*` (Teil 5), `warehouse.wms.reports.view` (Teil 2) | Portalrechte, Tracking, Listen |

WK legt die Zeichenketten in `WmsPermissions` ab; Masken-Katalog und Menü trägt der Koordinator nach den Zeilen von OW
(Teil 2), Teil 3, 4 und 5 ein.

**Warum die Handbuchung der Kundenartikel eine eigene Maske der Rechte hat (Nachbesserung 08.12.2026).** Ein Zusatzrecht
folgt im Katalog aus einem Schalter derselben Maske (`MenuCatalog.cs:93-101`, `:164-170`): ein Zusatzrecht an «Lager»,
das aus «Ändern» folgt, hätte jeder, der in «Lager» buchen darf – es trennte nichts und liesse sich nicht prüfen. Der
Schlüssel `WmsDeskBooking` steht deshalb mit eigenem Präfix `warehouse.wms.deskbookings` in `PermissionPrefixes` und
unter `screens` in `menu.json`, aber **ohne Menüknoten** (Muster `WmsScanner`, Teil 3 8.8). Vergeben wird er wie jede
Maske in «Zugriffsberechtigung»: Masken ohne Menüplatz stehen dort am Schluss der Liste
(`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Access/AccessSupport.cs:88-106`).
«Anzeigen» gibt die Zeile «Lagerkunde» mit Auswahllisten und Vorprüfung, «Ändern» das Buchen; «Löschen» hat keine
Wirkung. Das bildet die heutige Trennung ab: im Original haben die Maske «Lager» von XS:Lager und die von XS:Dispo je
eigene Rollen (zwei Programme); der Bericht `xslager-desk-rights` (Teil 2 7.4) nennt, wer das Recht heute hat.

### 4.10 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Berichtigung |
|---|---|---|---|
| F-WK-01 | Buchungsprozeduren ohne Transaktion (ausser Umlagern); ein Abbruch hinterlässt halbe Buchungen | nach A27 Kurzfassung; `…SaveMoveIn.sql` ohne `BEGIN TRAN` | eine Speicherung je Vorgang (WR-40) |
| F-WK-02 | Unbekannte bzw. falsch gestellte Seriennummern werden verworfen, Rückgabe immer `success` | `…SaveMoveIn.sql:123-126`, `:418`; `…SaveMoveOut.sql:122-125` | Fehler je Zeile (WR-41) |
| F-WK-03 | Unbekannter Platz: Bestandszeile ohne gültiges Fach | `…SaveMoveIn.sql:135-147`, `:194-207` | abgelehnt (WR-44) |
| F-WK-04 | Einlagern auf Auftrag: die Platzvariable wird je Zeile nicht zurückgesetzt; eine Zeile mit unbekanntem Platz erhält das Fach der vorigen Zeile | `…SaveMoveInOrder.sql:162-176` | abgelehnt (WR-54) |
| F-WK-05 | Mengenartikel: der Ort hängt an der einen Code-Zeile; liegt der Artikel in mehreren Fächern, lässt er sich nur aus dem zuletzt eingelagerten auslagern | `…SaveMoveIn.sql:317-328`; `…SaveMoveOut.sql:104-109`, `:285-289` | Quelle angeben (WR-24, WR-43) |
| F-WK-06 | Mengenartikel ohne Bestandsprüfung ausgelagert; negativer Bestand wird gelöscht | `…SaveMoveOut.sql:293-320` | abgelehnt (WR-43) |
| F-WK-07 | «Selbstheilung»: fällt der Bestand auf 0, wird er auf die Zahl der Seriennummern am Platz gesetzt; Abweichungen verschwinden ohne Spur | `…SaveMoveOut.sql:200-214`; `…SaveMoveOutOrder.sql:311-325` | Regel WR-23, Prüfliste |
| F-WK-08 | Lagerjournal der freien Einlagerung: `intDetailID` der letzten Schleife in allen Zeilen; `UNION` verschluckt gleiche Artikel-Mengen-Paare von Serien- und Mengenartikeln | `…SaveMoveIn.sql:362-369`, `:383` | eine Bewegung je Artikel und Fach (WR-45) |
| F-WK-09 | Das Seriennummer-Journal hat keine Menge; Bewegungen von Mengenartikeln sind dort ohne Menge | `WSQL/tables/tblItemSerialNoJournal.sql` (Spalten) | Spalte `Quantity` (3.6) |
| F-WK-10 | Tracking-Journal der Auslagerung auf Auftrag ohne Auftrag (`@intOrderID` nie gesetzt) | `…SaveMoveOutOrder.sql:45`, `:279` | `OrderId` gesetzt (WR-53) |
| F-WK-11 | Status 21/25 des Scanners laufen über den Trigger als «Lagerausgang gebucht»/«disponiert» ins ERP | `…SaveOrderStatus.sql:51-57`; `utr_ORDE_UpdOrderTask.sql:110` | E-3 |
| F-WK-12 | Annehmen schaltet den Trigger für den letzten Bearbeiter der Positionen ab, nicht für den Scanner-Benutzer | `…SaveOrderStatus.sql:32-33`, `:123` | entfällt (keine Trigger) |
| F-WK-13 | Annehmen/Abbrechen setzt den Status auch gelöschter Positionen | `…SaveOrderStatus.sql:50-54`, `:90-94` | nur nicht gelöschte Zeilen |
| F-WK-14 | Die Sperre steht in der Spalte der Tablet-Übergabe | `…SaveOrderStatus.sql:56-58`; Befundlage | eigene Sperre (3.9) |
| F-WK-15 | Abschluss setzt nur gescannte Positionen auf 25; die Etappe bleibt 21 | `…SaveMoveOutOrder.sql:425-470` | alle Zeilen der Richtung (WR-53) |
| F-WK-16 | Fremdartikel erzeugen ohne Rückfrage am Server neue Positionen mit Preis 0 | `…SaveMoveOutOrder.sql:175-224` | nur mit `AllowAdditionalItems`, gekennzeichnet (WR-53) |
| F-WK-17 | Monatsdossier nur nach Monat verglichen: ab dem zweiten Jahr landen Aufträge im Dossier desselben Monats des Vorjahres | `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:66-72` | Monat und Jahr (WR-55) |
| F-WK-18 | Portal: Dossier = erstes offenes Dossier des Kunden ab Monatsbeginn, auch ein fremdes Geschäft | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:209-219` | nur Lagerdossiers (WR-55) |
| F-WK-19 | Portal: Positionen mit WMS-Artikelschlüssel werden mit dem ERP-Artikelstamm verknüpft; bei gleichem Schlüssel entsteht eine Position eines fremden ERP-Artikels | `ESQL/…SaveOrder.sql:648`, `:684` | getrennte Zeilen (E-2); die Übernahme meldet verdächtige ERP-Positionen (7.7) |
| F-WK-20 | Fest codierte Benutzer 220, 221, 669, 252, 461 und Ersatzbereich 301 / Sparte 3 | `ESQL/…CreateOrder.sql:44-49`; `ESQL/…SaveOrder.sql:194`, `:247-248`; `WSQL/…CreateOrder.sql:92-93` | Felder des Lagerkunden (3.3) |
| F-WK-21 | Schnellerfassung in zwei Datenbanken ohne gemeinsame Transaktion; Ausnahmen verschluckt | `BLW/clsWMS.cs:489-529` | wiederholbarer Ablauf (WR-56) |
| F-WK-22 | `CheckSerialNoInfo` liest die Seriennummer ohne Löschfilter in eine Variable; bei doppelter Nummer Laufzeitfehler | `usp_WMS_SD_WARE_CheckSerialNoInfo.sql:31-36` | eindeutige Nummer (WR-20) |
| F-WK-23 | Seriennummer-Erzeugung: Prozedur ohne Aufrufer, Format ohne Bindestrich, Etiketten mit Bindestrich, Maskenteil ausgeblendet, aufgerufene Prozedur fehlt | `usp_ITEM_MakeItemSerialNo.sql:33-42`; `usp_ITEM_LL_GetItemSerialNoLabel.sql:29`; `WCTX/Item:250`, `:740` | ein Format (WR-25) |
| F-WK-24 | Zweckentfremdete Spalten: `intPriceID` als Kästchen «alle Preise im Webshop», `strOtherPagesTray` als Bestätigungs-Mail, Text 5 als Auftragsgruppe gegen `tblUser.strOccupation` («Kaderstufe») | `WCTX/CompanyDepartment:258-262`; `…GetOrderList.sql:28-29`, `:83` | eigene Felder (3.3, 3.12) |
| F-WK-25 | Fächer eines Regals hart gelöscht, auch mit Bestand; die Freigaben-Löschung läuft nach der Mapping-Löschung und findet nichts | `usp_WMS_WARE_DeleteWarehouseBinInRack.sql:44-46` | WR-35 |
| F-WK-26 | Historie zählt nur Zustand 1 (nicht 2) und Mengenartikel als 1 | `usp_WMS_WARE_SaveInventoryHistory.sql:58`, `:66`, `:102` | **keine** (entschieden 08.12.2026, Q-WK-2: wie bisher zählen); Helios zählt gleich und nennt die Zahl «Paletten (Seriennummern)» (WR-80); der Unterschied zur Zahl aus dem Lagerjournal steht in Q-WK-7 |
| F-WK-27 | Historie läuft auch für gelöschte Lagerkunden | `usp_WMS_WARE_SaveInventoryHistory.sql:28-31` | nur nicht gelöschte |
| F-WK-28 | Schrittkosten mit fester Distanz 1, ohne Filter der Etappen auf den Lagerkunden, über eine globale Tabelle (gleichzeitige Aufrufe stören sich) | `usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:77-90`, `:252` | WR-71, WR-72 |
| F-WK-29 | Geräteliste: Wochentag über `DATENAME` (abhängig von der Spracheinstellung des Servers) | `…GetOrderList.sql:38-43` | kalendarisch (WR-52) |
| F-WK-30 | Freie Einlagerung nimmt Seriennummern «unterwegs» (7) an, ohne die Umlagerung abzuschliessen; Einlagern auf Auftrag nimmt entsorgte (4) still an | `…SaveMoveIn.sql:125-126`; `…SaveMoveInOrder.sql:145-151` | WR-21 (Abschluss bzw. Warnung) |
| F-WK-31 | Die Handbuchung der Desktop-Maske «Lager» ändert den Bestand von Kundenartikeln mit Seriennummern, ohne eine Seriennummer zu ändern: Bestand und Seriennummern laufen auseinander, der Nachtlauf (zählt Seriennummern) sieht die Buchung nicht; beim Auslagern darf der Bestand negativ werden; eine Umlagerung schreibt eine Journalzeile, die L05 nur am Ziel rechnet | 2.11; `usp_WARE_SaveSimpleStorage.sql:18-19`; `usp_WARE_SaveSimpleRemoval.sql:16-17`, `:107-111`; `usp_WARE_SaveMoveItem.sql:131-162` | Handbuchung mit Seriennummern (4.12): Seriennummer Pflicht je Stück, Bestand = Zahl der Seriennummern, nie negativ; Altdaten: Abweichungsliste und WR-97 |

### 4.11 Reine, getestete Funktionen (Paket WK, `W/Domain/Wms/Rules/`)

| Funktion | Inhalt | Pflichttests |
|---|---|---|
| `SerialStateRules.Next(SerialState current, WmsBookingKind kind) : (SerialState? Next, string? Rule, bool Warn)` | WR-21 | alle Paare Zustand × Buchungsart; 4 → Warnung; 7 → Abschluss; Art 9 (`AlignStock`, WR-97) nur 0 → 1 (neu angelegt) und 1, 2 → 4 (ausgebucht), jeder andere Zustand abgelehnt (C-097, A-148; Nachführung 17.12.2026) |
| `SerialStateRules.Text(SerialState state, string language)` | Zustandstexte für Teil 2 und 3 (6.6; Abgleich 26.11.2026) | alle acht Zustände, Rückfall Deutsch |
| `WmsLocationCode.Format(string w, string f, string r, string b)` / `TryParse(string code, out WmsLocationCodeParts)` | WR-33 | Fach mit `-`, fünf Teile, leere Teile, Leerzeichen |
| `RackBinGenerator.Plan(RackBinPlan plan, IReadOnlySet<string> existing)` | WR-34 | Vorgabe 118 Fächer, vorhandene übersprungen, Grenze 2'000 |
| `LineAllocation.Distribute(decimal quantity, IReadOnlyList<LineOpen> lines, bool allowOverbooking)` | WR-53 | Reihenfolge, Teillieferung, Rest auf letzte Zeile, Ablehnung ohne Überbuchen |
| `DeviceListWindow.For(DateOnly today, string orderGroup, IReadOnlySet<string> unbounded)` | WR-52 | Do, Fr, Sa, So; «IET» |
| `MonthDossierKey.Of(DateOnly executionDate)` / `MonthDossierName.Format(int year, int month, string language)` | WR-55 | Jahreswechsel, Monat ohne Jahr nicht gleich |
| `WmsPriceRules.Price(PriceFacts facts)` / `StepCost(...)` | WR-71, WR-72 | Summe der Stufen, fehlender Preis 0, Distanz-Wahl |
| `PalletCount.OfSerials(IReadOnlyList<SerialPalletFact> facts) : PalletTotals` mit `SerialPalletFact(Guid ItemId, Guid? LocationId, bool IsAccessories, bool HasSerialNumbers, SerialState? State, decimal StockQuantity)` und `PalletTotals(int Pallets, decimal Quantity, int LocationCount)` | WR-80, WR-82 | Beispiel 4.8 (4 Paletten, Menge 9, 2 Lagerorte); Zustand 2 zählt nicht; Zubehör zählt nicht; Mengenartikel mit Bestand = eine Gruppe mit Menge 1, ohne Bestand keine; zwei Kundenartikel im selben Fach = 2; Seriennummern im Zustand 1 ohne Fach = keine Palette und kein Lagerort, zählen aber in der Menge (Beispiel 4.8 und dazu 3 Stück X ohne Fach → 4 Paletten, Menge 12, 2 Lagerorte; nur Stücke ohne Fach → 0 Paletten, Menge 3) |
| `PalletCount.OfJournal(IReadOnlyList<JournalPalletFact> movements, DateOnly date, bool relocationAtBothBins = false) : int` mit `JournalPalletFact(Guid ItemId, bool IsAccessories, StockMovementKind Kind, Guid? SourceBinId, Guid? TargetBinId, decimal Quantity, DateOnly ValueDate)` | WR-81 | Beispiel 4.8 (5, mit beiden Werten des Schalters); Zugang 1 in Fach A, dann Umlagerung 1 von A nach B: Vorgabe `false` (wie Original) → 2, `true` (Berichtigung) → 1; Umlagerung ohne Ziel → − Menge an der Quelle in beiden Fällen; Saldo 0 und negativ zählt nicht; Valuta nach dem Datum zählt nicht; Zubehör zählt nicht; Ort kein Fach zählt nicht |
| `WmsDeskLineRules.Validate(WmsDeskLineFacts line) : IReadOnlyList<WmsBookingIssue>` (Datensatz 8.9) | WR-91, WR-92, WR-94 | je Regelname ein Fall; Serienartikel ohne Nummern, mit abweichender Menge, mit doppelter Nummer; Mengenartikel mit Nummern, Menge 0; Quelle/Ziel fehlt je Unterreiter; Quelle = Ziel; Ort kein Fach eines WMS-Lagerhauses; Beschreibung leer |
| `WmsDeskBookingPlan.KindFor(BookingMode mode, bool hasTask) : WmsBookingKind?` | WR-93 | `Store` → `Store` / `ReceiveForOrder`; `Remove` → `Dispose` / `IssueForOrder`; `Move` → `Relocate`; `Move` mit Etappe → `null` |
| `SerialNumberText.Normalize(string? raw) : (string? Number, string? Rule)` | WR-20, WR-91 | Leerzeichen am Rand entfernt, innen abgelehnt; leer; 200 und 201 Zeichen |
| `ReservedQuantity.Of(IReadOnlyList<LineOpen> lines)` | WR-62 | Teillieferung, Überlieferung ≥ 0 |
| `SerialLabelNumber.Format(int clientNumber, long counter)` | WR-25 | acht Stellen, Überlauf |

### 4.12 Handbuchung der Kundenartikel in der Maske «Lager» (Nachführung 08.12.2026; Paket WH)

Entschieden (Q-WK-5 = `WG` F-14, Register C-095): Kundenartikel werden auch am Desktop von Hand ein-, um- und
ausgebucht. Die Handbuchung ist kein zweiter Buchungsweg, sondern ein weiterer Aufrufer des Buchungsdienstes (4.5) mit
`Origin = 1`; sie bleibt im Reiter «Artikel-Lagerung» mit den drei Unterreitern und der Leiste des Originals (2.11).
Neu gegenüber dem Original sind nur die Seriennummern je Zeile. Felder und Ablauf der Maske: Teil 2
(`wms-masken-entwurf.md` 2.12, 4.8, 5.8).

| Nr. | Regel | Original |
|---|---|---|
| WR-90 | **Geltung und Weg.** Eine Buchung des Reiters «Artikel-Lagerung» betrifft entweder Artikel des Moduls Artikel (unverändert `BookStock` von LB) oder Kundenartikel **eines** Lagerkunden (`BookWmsDesk`, 8.9); gemischt wird nicht. Massgebend ist das Feld «Lagerkunde» der Maske (im Original «Mandant Filter»): leer = Artikel des Moduls Artikel. `BookWmsDesk` ruft `IWmsBookingEngine` mit `Origin = 1`; es gelten WR-40 (Vorgangsschlüssel, eine Speicherung), WR-41 (alles oder nichts, Fehler je Zeile) und WR-45 (eine Bewegung je Artikel und Fach). Höchstens 200 Zeilen (`BookingLimits.MaxLines`) und 2'000 Seriennummern je Buchung (`wms.desk.too_many_serials`). | «Mandant Filter» lädt nur die Artikelliste; ein Speicherweg für alle Artikel (2.11) |
| WR-91 | **Seriennummer Pflicht oder nicht, je Artikel.** Kundenartikel «mit Seriennummern» (`HasSerialNumbers`): Die Zeile trägt ihre Seriennummern; die Menge ist die Anzahl der Nummern (abweichende Menge → `wms.desk.quantity_mismatch`; keine Nummern → `wms.desk.serials_required`). Jede Nummer steht höchstens einmal in der Buchung (`wms.desk.serial_duplicate`), hat die Form nach WR-20 und gehört zum Artikel der Zeile (`wms.serial.wrong_item`) und zum Lagerkunden (`wms.serial.wrong_client`). **Mengenartikel:** Menge > 0 mit höchstens zwei Nachkommastellen (`wms.desk.quantity_invalid`), **keine** Seriennummern (`wms.desk.serials_not_allowed`); das Seriennummer-Journal erhält eine Zeile am Artikelcode mit der Menge (F-WK-09). | Menge ohne Seriennummern für alle Artikel (F-WK-31) |
| WR-92 | **Zeile.** Pflicht: Kundenartikel des Lagerkunden, aktiv und nicht gelöscht (`wms.desk.item_unavailable`); Menge; Quelle beim Auslagern und Umlagern (`wms.source.required`); Ziel beim Einlagern und Umlagern (`wms.desk.target_required`); Beschreibung, höchstens 1'000 Zeichen (`wms.desk.description_required`; die Maske belegt sie vor wie `LE` R-L25). Je Kundenartikel und Fach – beim Umlagern je Fachpaar – höchstens eine Zeile (`wms.desk.line_duplicate`). Valuta ist immer heute; die Buchung hat kein Valutafeld (WR-45). | Pflichtfelder Artikel, Menge, Quelle, Ziel, Beschreibung (`WCTX/Warehouse:1318-1333`); kein Valutafeld |
| WR-93 | **Buchungsart, Zustand der Seriennummern, Lagerauftrag.** *Ohne Lagerauftrag:* Einlagern = `Store`: Seriennummern aus 0, 3, 4, 7 → 1 am Zielfach (aus 4 mit Warnung «war entsorgt», aus 7 schliesst es die offene Umlagerung; WR-21, WR-46); unbekannte Nummern nur mit dem Schalter «neue Seriennummern erfassen» (`RegisterNewSerials`), dann erfasst und eingelagert im selben Vorgang (WR-47), sonst `wms.serial.unknown`. Auslagern = `Dispose`: Seriennummern aus 1, 2 → 4, Ort leer (dieselbe Wirkung wie die freie Auslagerung «Entsorgen» am Gerät). Umlagern = `Relocate` (neu): Seriennummern aus 1, 2 → 1 am Zielfach in einem Schritt, eine Bewegung mit Quelle und Ziel, keine offene Umlagerung. *Mit Lagerauftrag* (`TaskId` aus «aus Auftrag übernehmen»; nie beim Umlagern, `wms.desk.task_not_allowed`): Auslagern = `IssueForOrder` (1, 2 → 3, Tracking 30), Einlagern = `ReceiveForOrder` (0, 3, 4 → 2, Tracking 20). Die Buchung ist dann der **Abschluss** der Richtung dieser Etappe nach WR-53 bzw. WR-54, ohne Überbuchen und ohne Fremdartikel: Der Befehl nimmt die Etappe an (WR-51; von einem anderen Benutzer gesperrt → `wms.task.locked`), verteilt die Mengen auf die Kundenartikel-Zeilen, setzt alle Zeilen der Richtung auf 25, gibt die Sperre frei, verwirft eine Scanliste derselben Etappe und Richtung (`IWmsTaskReleaseHook`) und meldet beim Auslagern die Etappe nach (WR-61). **Wird die Buchung abgelehnt (WR-41), bleibt die Etappe, wie sie war:** keine Sperre des Buchenden, Zustand der Zeilen unverändert, Scanliste nicht verworfen, keine Nachmeldung (Ablauf 5, Schritt 5; Nachbesserung 08.12.2026). Die Etappe gehört zum Lagerkunden (`wms.desk.task_wrong_client`), hat offene Zeilen der Richtung (`wms.task.completed`) und höchstens 200 Kundenartikel-Zeilen der Richtung (`wms.desk.task_too_large`; grössere Etappen schliesst das Gerät). Auftragspositionen der Gruppenarten 1 und 3 bleiben unberührt; sie schliesst «Lagerauftrag abschliessen» (WR-59). | kein Zustand (F-WK-31); Auslagern «aus Auftrag» erhöht die gelieferte Menge, setzt die Position auf 30 und schliesst die Etappe (2.11) |
| WR-94 | **Orte.** Quelle und Ziel sind Fächer (Art 4), eingelagert und nicht gelöscht, unter einem Lagerhaus mit dem Kennzeichen «WMS-Lagerhaus» (`IWmsLocationAdmin.IsWmsWarehouseAsync`; sonst `wms.desk.location_not_wms`) und im Sichtbereich des Benutzers (`LE` R-L21; die Handbuchung prüft ihn selbst, weil der Buchungsdienst mit `SkipScopeCheck = true` bucht; sonst `wms.desk.location_out_of_scope`). Container und Liftvans sind für Kundenartikel keine Orte. Umlagern: Quelle ≠ Ziel (`wms.desk.same_location`). Der Lagerkunde muss für den Benutzer sichtbar sein (`IWmsClientDirectory.GetVisibleClientIdsAsync`; sonst wie nicht vorhanden). | Ziel Typ 4 bis 6 (`WCTX/Warehouse:263-279`) |
| WR-95 | **Bestand je Fach und Rückwirkung auf WR-23.** An `IStockBookingService` geht je Kundenartikel und Fach eine Zeile mit der Zahl der Seriennummern bzw. der Menge (WR-45); Abgänge höchstens bis zum Bestand am Quellfach (`wms.stock.insufficient` mit vorhandener Menge; nie negativ, `LE` R-L22). Bestand und Seriennummern ändern sich in derselben Speicherung um dieselbe Zahl: Galt vor der Buchung «Bestand am Fach = Zahl der Seriennummern an Lager» (WR-23), gilt es auch danach. Wich der Bestand vorher ab (Altdaten), bleibt die Abweichung in gleicher Höhe bestehen und steht weiter in der Abweichungsliste; ist der Bestand kleiner als die Zahl der auszubuchenden Seriennummern, wird die Buchung abgelehnt (`wms.stock.insufficient`, Zusatz «Bestand und Seriennummern weichen ab»). | Bestand ohne Seriennummern geändert, darf negativ werden (2.11) |
| WR-96 | **Journal.** Je Buchung ein Vorgang in `wms_bookings` (Art, Lagerkunde, Etappe, Benutzer, `Origin = 1`, Ergebnis); je Kundenartikel und Fach eine Bewegung in `stock_movements` (Herkunft «Maske», Text = Beschreibung der Zeile, Valuta heute; Auftrag nur im Text und im Seriennummer-Journal, A-WK-04); je Seriennummer eine Zeile im Seriennummer-Journal (Bewegung 1 Eingang, 2 Ausgang oder 3 Umlagerung, Zustand danach, Menge 1, Fach, Vorgang, bei Auftrag die Kundenartikel-Zeile, `Remarks` = Beschreibung); bei Auftrag die Tracking-Grundstufe 20 bzw. 30. Den Beleg liefert `GetWmsBooking` (WR-48). | nur Lagerjournal (2.11) |
| WR-97 | **Abweichungen und `AlignSerialStock` (Entscheid 15.12.2026, C-097: im Zweifel gilt der Bestand).** Die Handbuchung ist der Weg für Korrekturen im Alltag: falsches Fach → Umlagern; Stück fehlt → Auslagern mit seiner Seriennummer; Stück gefunden → Einlagern mit seiner Seriennummer. `AlignSerialStock` bleibt dem Administrator vorbehalten und richtet die **Seriennummern nach dem Bestand**; den Bestand selbst bucht es nie (keine Lagerbewegung, kein Aufruf von `IStockBookingService`). Je Kundenartikel mit Seriennummern und Fach: **Bestand grösser** als die Zahl der Seriennummern an Lager → die fehlenden Seriennummern entstehen neu aus dem Nummernkreis des Lagerkunden wie beim Einlagern (WR-25, `IWmsCounter`; schon belegte Nummern übersprungen), Journal «erfasst» und Art 9 nach «an Lager» (Zustand 1) in diesem Fach, Bemerkung «Angleichung an Bestand»; nur in einem bestehenden Fach (sonst Hinweis `wms.align.no_bin`). **Bestand kleiner** → die überzähligen Seriennummern des Fachs werden mit Art 9 nach «entsorgt» (Zustand 4, wie «Auslagern ohne Auftrag» WR-93; mit Warnung wieder einlagerbar) ausgebucht, Journal «Ausgang» mit dem Fach und derselben Bemerkung. `SerialStateRules` erlaubt für Art 9 nur 0 → 1 und 1, 2 → 4. **Negativer Bestand** zählt als 0 und wird gemeldet (`wms.align.negative_stock`); ein Bestand, der keine ganze Zahl ist (`wms.align.fraction`), und Fächer mit mehr als 10'000 Seriennummern (`wms.align.too_large`) bleiben mit Hinweis stehen. Mengenartikel haben keine Abweichung (WR-24). **Zwei Schritte:** `PreviewSerialStockAlignment(Guid? ClientId)` bucht nichts und reserviert keine Nummer; sie liefert je Fach Handlung, Zahl und beim Ausbuchen alle Seriennummern des Fachs mit dem Vorschlag (älteste letzte Bewegung im Journal zuerst, ohne Journal ganz vorn, dann Nummer). `AlignSerialStock(Guid? ClientId, Guid BookingId, Cells)` bucht genau die bestätigte Auswahl (je Fach erwarteter Bestand und erwartete Zahl, beim Ausbuchen genau die gewählten Seriennummern); hat sich ein Fach seit der Vorschau geändert, wird **nichts** gebucht (`wms.align.changed`), ebenso wenn die Auswahl nicht passt (`wms.align.selection`). Die Ausführung prüft und bucht in einer Transaktion unter einer Sperre je Mandant (`pg_advisory_xact_lock`); eine zweite Ausführung für dasselbe Fach (andere `BookingId`) liest danach den neuen Stand und lehnt ab, statt Seriennummern doppelt anzulegen. Je Aufruf höchstens 2'000 Abweichungen und 10'000 Seriennummern, in der Reihenfolge Kundenartikel-Nummer und Platzcode; Vorschau und Ausführung zählen gleich (neu anzulegende plus alle Seriennummern der Fächer zum Ausbuchen; von Fächern zum Anlegen liest die Ausführung nur die Zahl); ein Fach zum Ausbuchen, dessen Seriennummern sich während der Vorschau ändern, stellt sie zurück; bleiben weitere, nennt die Warnung `wms.align.more_remaining` ihre Zahl. Der Vorgang steht einmal in `wms_bookings` (Art 9 `AlignStock`, `Origin = 1`, ohne Bewegungen und ohne `StockBookingId`, je Seriennummer eine Zeile); das Ergebnis nennt die neuen Seriennummern für den Druck der Etiketten; ein zweiter Aufruf mit derselben `BookingId` liefert das gespeicherte Ergebnis (WR-40). Reihenfolge am Stichtag (F-WK-31, Q-WK-8): zuerst `wms-check` und `ListSerialStockDeviations` mit dem Fachbereich klären (Korrekturen über die Handbuchung), dann den Rest angleichen – über die Route oder den Befehl `wms-align` (`--dry-run` nur Vorschau und Auswahl-Datei, sonst nur mit `--selection <datei>` oder `--accept-proposal`). | Werkzeug ohne Aufrufer (`WSQL/procedures/usp_ITEM_SyncItemQtyWithSerialNo.sql:3-9`, Bestand nach Seriennummern); Richtung nach C-097 umgekehrt |
| WR-98 | **Schutz vor `BookStock` (tritt an die Stelle der gestrichenen Sperre).** Der Befehl `BookStock` von LB bucht keine Kundenartikel: Der vorgeschaltete Schritt `BookStockWmsItemGuard` (WH, 8.9) lehnt die Buchung ab, sobald der Artikel einer Zeile ein Kundenartikel ist (`IWmsItemReader.GetManyAsync` kennt ihn), und liefert je betroffene Zeile die Regel `warehouse.booking.wms_item` im Ergebnis (`StockBookingResult.Issues`, nichts gebucht). Geprüft wird der **Artikel**, nicht der Ort: Artikel des Moduls Artikel dürfen weiter in jedes Fach gebucht werden, auch in einem WMS-Lagerhaus. Keine Datei von LB wird geändert; `IStockBookingService` bleibt unverändert, denn der Buchungsdienst (8.6) und die Angleichung (WR-97) buchen Kundenartikel darüber. Die Übernahme bucht **nicht** über den Dienst – er weist die Herkunft 9 ab (`StockBookingService.cs:70-73`) –, sie schreibt Bestand und Eröffnungsbewegung direkt (7.3). Die Inventur (LN) bucht über den Dienst an diesem Schritt vorbei; für sie gilt bis VW-5 die Ausnahme in WR-23, danach der Schritt `BookInventoryWmsItemGuard` (8.0, 8.9; Nachbesserung 08.12.2026). | – |
| WR-99 | **Recht (Nachbesserung 08.12.2026).** Buchen: `warehouse.stock.edit` **und** `warehouse.wms.deskbookings.edit`; Lagerkunden, Auswahllisten und Vorprüfung: `warehouse.stock.view` **und** `warehouse.wms.deskbookings.view` (4.9; eigene Maske der Rechte `WmsDeskBooking`, kein Zusatzrecht der Maske «Lager»). Ohne `warehouse.wms.deskbookings.view` zeigt die Maske die Zeile «Lagerkunde» nicht und verhält sich wie bisher; wer in «Lager» buchen darf, darf damit noch keine Kundenartikel buchen. Für das Auslagern ohne Auftrag gibt es kein weiteres Recht (die Maske des Originals trennt nicht; am Gerät verlangt Teil 3 für «Entsorgen» das Löschrecht, WR-S06). | Maskenrecht `Warehouse` des Programms XS:Lager, mit eigenen Rollen neben XS:Dispo |

**Fehlertexte der Handbuchung** (deutsch; je Zeile als `WmsBookingIssue` mit Zeilennummer; die Regelnamen des
Buchungsdienstes 4.5 und 4.6 gelten unverändert):

| Regelname | Meldung |
|---|---|
| `wms.desk.client_required` | «Wählen Sie den Lagerkunden.» |
| `wms.desk.item_unavailable` | «Artikel ‹Nr› gehört nicht zum Lagerkunden ‹Name› oder ist nicht aktiv.» |
| `wms.desk.serials_required` | «Artikel ‹Nr› führt Seriennummern: Geben Sie die Seriennummern an.» |
| `wms.desk.serials_not_allowed` | «Artikel ‹Nr› ist ein Mengenartikel: nur Menge, keine Seriennummern.» |
| `wms.desk.quantity_mismatch` | «Menge ‹m› entspricht nicht der Anzahl der Seriennummern (‹n›).» |
| `wms.desk.quantity_invalid` | «Die Menge muss grösser als 0 sein und höchstens zwei Nachkommastellen haben.» |
| `wms.desk.serial_duplicate` | «Seriennummer ‹Nr› steht mehrfach in der Buchung (Zeile ‹z›).» |
| `wms.desk.line_duplicate` | «Artikel ‹Nr› und Fach ‹Code› stehen schon in Zeile ‹z›.» |
| `wms.desk.too_many_serials` | «Eine Buchung hat höchstens 2'000 Seriennummern.» |
| `wms.source.required` / `wms.desk.target_required` | «Quelle fehlt.» / «Ziel fehlt.» |
| `wms.desk.description_required` | «Beschreibung fehlt.» |
| `wms.desk.location_not_wms` | «‹Ort› ist kein Fach eines WMS-Lagerhauses.» |
| `wms.desk.location_out_of_scope` | «‹Ort› liegt ausserhalb Ihres Bereichs.» |
| `wms.desk.same_location` | «Quelle und Ziel sind dasselbe Fach.» |
| `wms.desk.task_not_allowed` | «Umlagern ist nicht auf einen Lagerauftrag buchbar.» |
| `wms.desk.task_wrong_client` | «Die Etappe ‹Nr›-M‹n› gehört nicht zum Lagerkunden ‹Name›.» |
| `wms.desk.task_too_large` (Nachbesserung 08.12.2026) | «Die Etappe ‹Nr›-M‹n› hat mehr als 200 Zeilen: Schliessen Sie sie am Gerät ab.» |
| `wms.serial.unknown` | «Seriennummer ‹Nr› ist nicht erfasst.» Beim Einlagern mit dem Zusatz «Mit „neue Seriennummern erfassen" wird sie angelegt.» |
| `wms.serial.wrong_item` (neu) | «Seriennummer ‹Nr› gehört zu Artikel ‹Nr2›.» |
| `wms.serial.wrong_client` | «Seriennummer ‹Nr› gehört einem anderen Lagerkunden.» |
| `wms.serial.state` | «Seriennummer ‹Nr› ist ‹Zustandstext› und kann nicht ‹eingelagert / ausgelagert / umgelagert› werden.» |
| `wms.serial.not_at_source` (neu) | «Seriennummer ‹Nr› liegt nicht in ‹Quelle›, sondern in ‹Fach›.» |
| `wms.stock.insufficient` | «Bestand von ‹Artikel› in ‹Fach›: ‹vorhanden›, verlangt ‹Menge›.» |
| `wms.task.locked`, `wms.task.completed`, `wms.line.overbooked`, `wms.line.not_on_task` | wie WR-51 und WR-53 («in Bearbeitung von ‹Name›», «abgeschlossen», «mehr als bestellt: ‹Artikel›», «Artikel ‹Nr› steht nicht auf dem Auftrag») |
| `warehouse.booking.wms_item` (LB, WR-98) | «‹Artikel› ist ein Kundenartikel: Wählen Sie den Lagerkunden und buchen Sie mit Seriennummern.» |
| `warehouse.inventory.wms_serial_item` (LN, VW-5; Nachbesserung 08.12.2026) | «‹Artikel› ist ein Kundenartikel mit Seriennummern: Die Inventur bucht ihn nicht. Lassen Sie die Korrektur leer und berichtigen Sie mit der Handbuchung.» |
| ~~`wms.align.refused`~~ | entfällt (C-097, A-148): die Angleichung bucht keinen Bestand mehr. |
| `wms.align.changed` (`AlignSerialStock`, WR-97; Nachführung 17.12.2026) | «‹Artikel› in ‹Fach›: Bestand ‹n› statt ‹m›, Seriennummern ‹k› statt ‹l›; bitte die Vorschau neu laden.» bzw. «… sind nicht mehr an Lager in diesem Fach; bitte die Vorschau neu laden.» |
| `wms.align.selection` (ebenso) | Auswahl falsch: leer, doppelt, mehr als 2'000 Abweichungen oder 10'000 Seriennummern je Aufruf, falsche Zahl gewählter Seriennummern, Auswahl bei einer Zelle zum Anlegen. |
| Hinweise der Vorschau (`PreviewSerialStockAlignment`; die Zelle wird nicht angeglichen) | `wms.align.negative_stock` «Negativer Bestand ‹n› zählt als 0; den Bestand bitte mit der Handbuchung berichtigen.» · `wms.align.fraction` «Der Bestand ‹n› ist keine ganze Zahl; …» · `wms.align.no_bin` «Neue Seriennummern entstehen nur in einem bestehenden Fach; dieser Ort ist keines.» · `wms.align.too_large` «Mehr als 10000 Seriennummern in einer Zelle; …» |
| Warnungen (verhindern nichts) | `wms.serial.was_disposed` «Seriennummer ‹Nr› war entsorgt.» · `wms.serial.registered` «‹n› Seriennummern neu erfasst.» · `wms.desk.task_closed_direction` «Die ‹Auslagerung / Einlagerung› der Etappe ‹Nr›-M‹n› ist abgeschlossen; ‹k› Zeilen ohne Lieferung.» · `wms.align.more_remaining` «Es bleiben ‹n› Abweichungen; bitte die Angleichung danach noch einmal ausführen.» |

---

## 5. Abläufe und Aktionen

| Aktion | Vorbedingung | Wirkung (eine Speicherung) | Nebenwirkungen |
|---|---|---|---|
| Lagerkunde neu/ändern/löschen, Sparten | `wms.clients.edit/.delete`; WR-01 bis WR-04 | `wms_clients`, `wms_client_branches` | – |
| Kundenartikel, Gruppe, Kategorie, Hersteller | `wms.items.*`; WR-10 bis WR-15 | Stammzeilen | – |
| Bild hochladen/löschen | `wms.items.edit`; WR-16 | `wms_files` + `wms_item_pictures` bzw. weich löschen | – |
| Etikettennummern reservieren | `wms.items.edit`; WR-25 | Zähler | – |
| Kürzel/Masse setzen, Fächer generieren, Fächer löschen | `wms.locations.edit`; WR-31 bis WR-35 | `storage_locations` | – |
| Erfassen, Einlagern, Entsorgen, Umlagern Aus/Ein | `wms.bookings.edit`; WR-40 bis WR-48 | (a) prüfen; (b) `IStockBookingService.BookAsync` (ändert verfolgte Entitäten, speichert nicht, VW-1); (c) Seriennummern, Journal, Umlagerungen, Vorgang; Speicherung | – |
| Handbuchung der Kundenartikel (Maske «Lager»: einlagern, auslagern, umlagern; mit oder ohne Lagerauftrag) | `wms.desk.edit` (4.9); WR-90 bis WR-99 | wie die Zeile darüber über `IWmsBookingEngine` mit `Origin = 1`; mit Lagerauftrag zusätzlich Annehmen und Abschluss der Richtung (WR-93); bei einer Ablehnung bleibt die Etappe unverändert (Ablauf unten, 5d) | nur nach gelungener Buchung mit Lagerauftrag: Haken Teil 3, beim Auslagern Etappe 21 (WR-61) |
| Annehmen / Abbrechen | `wms.bookings.edit`; WR-51 | `wms_tasks`, `wms_order_lines` | Haken Teil 3 |
| Auslagern / Einlagern auf Auftrag abschliessen | `wms.bookings.edit`; WR-53, WR-54 | wie Buchung + Zeilen, Tracking, Sperre; als letzter Schritt (WR-61) Nachmeldung; eine Speicherung | Etappe 21 |
| Lagerauftrag anlegen / ändern / löschen | `wms.orders.edit/.delete`; WR-55 bis WR-58 | (b) Dossier, Auftrag, Verknüpfung über Ports (jeweils eigene Speicherung im anderen Modul); (c) eigene Zeilen | – |
| Lagerauftrag abschliessen | `wms.orders.edit`; WR-59 | (b) Port `CloseTaskPositionsAsync`; (c) Zeilen 25, Sperre frei | – |
| Lieferschein ablegen | `wms.orders.edit`; WR-60 | Port `IWmsDocumentArchive`; ohne Anbieter `wms_task_documents` | – |
| Nachtlauf, Abgleich | Hintergrund (`WmsJobsWorker`), Administrator von Hand | WR-80; WR-61 | – |

**Ablauf einer Buchung** (ersetzt die Prozeduren `usp_WMS_SD_WARE_Save*`): (1) `wms_bookings` mit `BookingId` vorhanden →
gespeichertes Ergebnis zurück. (2) Zeilen auflösen: Seriennummern (eine Abfrage), Kundenartikel, Platzcodes (eine
Abfrage über `storage_locations` mit Kürzeln), Bestände der Quellen. (3) Regeln je Zeile (reine Funktionen 4.11);
Fehler → Antwort ohne Änderung. (4) `IStockBookingService.BookAsync` mit den verdichteten Zeilen (WR-45); lehnt er ab,
wird nichts gespeichert und seine Meldungen gehen je Zeile zurück. (5) Seriennummern ändern, Journal und Tracking
anhängen, Umlagerungen anlegen/schliessen, Zeilen und Sperre ändern, `wms_bookings` schreiben. (6) Nur beim Auslagern
auf Auftrag: Nachmeldung an den Auftrag (WR-61) als letzter Schritt nach den eigenen Änderungen (6.6, `GP` 3.3 Schritt c;
Reihenfolge berichtigt in der Nachbesserung 08.12.2026). (7) Eine Speicherung (`UnitOfWorkBehavior`).

**Ablauf einer Handbuchung** (`BookWmsDesk`, 4.12; ersetzt für Kundenartikel `usp_WARE_SaveSimpleStorage`,
`usp_WARE_SaveSimpleRemoval`, `usp_WARE_SaveMoveItem`): (1) Rechte (WR-99), Lagerkunde sichtbar. (2) `wms_bookings` mit
`BookingId` vorhanden → gespeichertes Ergebnis zurück (`WasRepeated`). (3) Kundenartikel, Fächer mit Lagerhaus und
Sichtbereich lesen; Regeln je Zeile (`WmsDeskLineRules`, WR-91, WR-92, WR-94); Fehler → Antwort ohne Änderung. (4)
Buchungsart bestimmen (`WmsDeskBookingPlan.KindFor`, WR-93); Zeilen in `WmsBookingLineInput` umsetzen (je Seriennummer
eine Zeile mit Artikel, Quelle bzw. Ziel und Beschreibung; je Mengenartikel-Zeile eine Zeile mit Menge). (5) Ohne
Lagerauftrag: `IWmsBookingEngine.BookAsync(kind, input, null, userId)`. Mit Lagerauftrag (Nachbesserung 08.12.2026) in
dieser Reihenfolge:
(5a) **Vor jeder Änderung nur lesen:** Etappe gehört zum Lagerkunden, hat 1 bis 200 offene Zeilen der Richtung, Sperre
über `IWmsDeviceOrders.GetLockAsync` – von einem anderen Benutzer gesperrt → `wms.task.locked`, Antwort ohne Änderung.
Der Befehl merkt sich, ob die Etappe schon vom Buchenden gesperrt ist.
(5b) `IWmsDeviceOrders.AcceptAsync`, wenn sie es nicht ist (Sperre und Zustand 21 an verfolgten Entitäten, nicht
gespeichert).
(5c) `IWmsDeviceOrders.CompleteAsync(taskId, direction, input, allowOverbooking: false, allowAdditionalItems: false,
userId)`.
(5d) **Ablehnung:** Ist das Ergebnis gescheitert oder `Applied = false` (WR-41), ruft der Befehl
`IStockBookingSession.DiscardUnsavedChanges()` (`W/Application/Bookings/BookingSupport.cs:106-121`, unverändert benutzt)
und gibt die Meldungen je Zeile zurück. Damit fallen alle ungespeicherten Änderungen des Lager-Kontexts weg, auch Sperre
und Zustand 21 aus (5b); andere Kontexte berührt das Annehmen nicht (WR-51: der Helios-Auftragsstatus bleibt
unberührt). Nötig ist das, weil die Antwort mit Zeilenmeldungen ein **gelungenes** `Result` ist und
`UnitOfWorkBehavior` dann speichert (`H/src/Helios.Shared/Helios.Shared.Application/Behaviors/UnitOfWorkBehavior.cs:38-67`).
Die Etappe ist danach wie vor dem Aufruf: frei, Zeilen im Zustand von vorher (im Pflichttest 15), Scanliste
unberührt; nur eine Sperre, die der Buchende schon vorher hielt, bleibt. Haken und Nachmeldung entfallen; der Vorgang steht nicht in `wms_bookings`, eine
Wiederholung mit derselben `BookingId` wird neu geprüft und gebucht.
(5e) Nur bei `Applied = true`: `IWmsTaskReleaseHook.OnReleasedAsync(taskId, direction)`.
Ohne Lagerauftrag gilt (5d) gleich (dort hat der Befehl keine eigenen Änderungen; der Buchungsdienst hinterlässt bei
einer Ablehnung keine, 8.6). Die Zeilennummern der Maske bleiben in den Meldungen erhalten. (6) Nur bei `Applied = true`
und beim Auslagern auf Auftrag: `IWmsDeviceOrders.NotifyTaskStatusAsync` (WR-61) als **letzter Schritt** im Befehl, nach
allen eigenen Änderungen (6.6); scheitert er, gilt die Buchung (`TaskStatusSync = 1`). (7) Eine Speicherung
(`UnitOfWorkBehavior`).

**Ablauf «Lagerauftrag anlegen»** (WR-56): (1) `wms_orders` mit `RequestId` vorhanden → dessen Auftrag zurück.
(2) Lagerkunde, Sparte, Kunde, Zuständige prüfen. (3) Dossier gegeben oder `IWmsDossierGateway.EnsureMonthDossierAsync`.
(4) `IWmsOrderGateway.CreateOrderAsync` (wiederholbar über `RequestId`). (5) `IWmsDossierGateway.EnsureOrderLinkAsync`.
(6) `wms_orders`, `wms_tasks`, `wms_order_lines` anlegen, speichern. Scheitert (5) oder (6), bleibt der Auftrag im Dossier
(`V` S-6); ein zweiter Aufruf mit derselben `RequestId` vollendet ihn.

---

## 6. Schnittstellen

### 6.1 Ports des Bereichs zu anderen Modulen (`W/Application/Wms/Common/Ports/`, Paket WK; Adapter WA)

Muster `_auftrag-bau.md` «Muster für Ports»: `IsAvailable` zuerst, `CancellationToken` zuletzt, eine Datei je Port mit
Datensätzen und `Unavailable…`, Fehler `IntegrationErrors.Unavailable("<kurzname>")`, über 200 Ids aufgeteilt.

```csharp
// Namensraum Helios.Modules.Warehouse.Application.Wms.Common.Ports
// WmsOrderGateway.cs – Anbieter Auftrag; Kurzname wms_order_gateway
public interface IWmsOrderGateway
{
    bool IsAvailable { get; }
    Task<Result<WmsOrderCreated>> CreateOrderAsync(WmsOrderDraft draft, CancellationToken cancellationToken);          // wiederholbar über draft.RequestId
    Task<Result> UpdateOrderAsync(Guid orderId, WmsOrderDraft draft, CancellationToken cancellationToken);
    Task<Result> DeleteOrderAsync(Guid orderId, CancellationToken cancellationToken);                                 // wiederholbar; gelöscht = Erfolg
    Task<IReadOnlyList<WmsTaskInfo>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsOrderHead>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListTaskIdsAsync(IReadOnlyCollection<Guid> orderIds, DateOnly from, DateOnly to, bool shownInSchedulingOnly,
        CancellationToken cancellationToken);                                                                      // Abgleich: ersetzt P-WL1 von Teil 2
    Task<Result<IReadOnlyList<WmsDeliveryPosition>>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken);
    Task<Result> RaiseTaskStatusAsync(Guid taskId, int status, CancellationToken cancellationToken);                  // nie senken, wiederholbar
    Task<Result<int>> CloseTaskPositionsAsync(Guid taskId, CancellationToken cancellationToken);                      // Gruppenarten 1 und 3, < 30 → 30
}
public sealed record WmsOrderDraft(Guid RequestId, Guid DossierId, string Title, DateOnly OrderDate, string CustomerReference,
    Guid? CustomerAddressId, Guid? CustomerContactId, string? Notes, WmsTaskDraft Task, IReadOnlyList<WmsAddressDraft> Addresses,
    IReadOnlyList<WmsServicePositionDraft> ServicePositions,
    string? ContactPerson = null, string? ContactPhone = null, string? ContactMobile = null, string? ContactEmail = null,
    string? CostCenter = null, bool KeepCustomerContact = false);
    // Nachzug W6b (WAK, A-161): Notes, Kontakt und Kostenstelle null = unverändert; KeepCustomerContact behält die
    // Kontakt-Id des Auftrags (Portal ändert einen Maskenauftrag). Abgebildet auf Contact1/Phone1/Mobile/Email/InternalCostCenter.
public sealed record WmsTaskDraft(string Name, DateOnly DateFrom, DateOnly? DateTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    string DateTimeText, string Volume, string Instructions, string AuxiliaryMaterial, string Packing, bool ShowInScheduling);
public sealed record WmsAddressDraft(int Kind, string Company, string Name, string FirstName, string Street, string AddressLine2,
    string Zip, string City, Guid? CountryId, string Phone1, string Phone2, string Mobile, string Floor, string Distance, string Elevator,
    string Remarks);   // Felder wie OrderTaskAddressData (O/Domain/Orders/OrderTaskAddress.cs:24-54)
public sealed record WmsServicePositionDraft(Guid ItemId, decimal Quantity, decimal? Duration, int OrderTypeNumber, string Room);
public sealed record WmsOrderCreated(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, bool WasCreated);
public sealed record WmsTaskInfo(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, string TaskName, DateOnly DateFrom,
    bool ShowInScheduling, int Status, string OrderTitle, string Volume, string Instructions, Guid? CustomerId, Guid? DossierId,
    long? DossierNumber, string FirstDeliveryAddressName, bool IsDeleted);   // DossierNumber, FirstDeliveryAddressName: Abgleich mit Teil 2 (L01)
public sealed record WmsOrderHead(Guid OrderId, int Number, Guid? DossierId, long? DossierNumber, Guid DepartmentId, Guid? BranchId,
    Guid? CustomerId, Guid? CustomerAddressId, string Title, string CustomerReference, DateOnly OrderDate, Guid? ResponsibleUserId,
    Guid? AccountManagerUserId, bool IsDeleted);
public sealed record WmsDeliveryPosition(Guid PositionId, Guid TaskId, Guid ItemId, string ItemNumber, string ItemName, decimal Quantity,
    decimal DeliveredQuantity, int OrderTypeNumber, string Room, int GroupTypeNumber, bool IsWarehouseRent, bool IsDeleted);

// WmsDossierGateway.cs – Anbieter Dossier; Kurzname wms_dossier_gateway
public interface IWmsDossierGateway
{
    bool IsAvailable { get; }
    Task<Result<Guid>> EnsureMonthDossierAsync(WmsMonthDossierRequest request, CancellationToken cancellationToken);  // WR-55, wiederholbar
    Task<Result<Guid>> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken);
    Task<Guid?> GetDefaultOrderChecklistAsync(Guid branchId, CancellationToken cancellationToken);                    // erste Auftrags-Checkliste der Sparte
}
public sealed record WmsMonthDossierRequest(Guid CustomerId, Guid DepartmentId, Guid BranchId, int Year, int Month, string Name1,
    Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId);

// WmsDocumentArchive.cs – Anbieter Dokumentablage (nicht gebaut); Kurzname wms_document_archive
public interface IWmsDocumentArchive
{
    bool IsAvailable { get; }
    Task<Result<Guid>> StoreTaskDocumentAsync(Guid orderId, Guid taskId, string fileName, string contentType, byte[] content,
        CancellationToken cancellationToken);
}
```

| Port | Ersatz-Umsetzung | Adapter (WA, `I/Warehouse/Wms/Orders/`) ruft |
|---|---|---|
| `IWmsOrderGateway` | Listen leer; Schreibaufrufe `Fail(unavailable)`: ohne Auftrag keine Schnellerfassung, keine Nachmeldung (Abgleich holt nach) | Angebote 6.4 im Auftrag |
| `IWmsDossierGateway` | `Fail(unavailable)`; `GetDefaultOrderChecklistAsync` → `null` | `EnsureWarehouseMonthDossier` (neu, 6.4), `EnsureDossierOrderLink` (gebaut, `P/Application/DossierOrders/DossierOrderCommands.cs:428`), Checklisten-Abfrage des Dossiers |
| `IWmsDocumentArchive` | `IsAvailable = false`; WA legt den Lieferschein in `wms_task_documents` ab | – (kein Anbieter; wie `ITabletDocumentSink`, `H/docs/geschaeft/xor-schnittstelle-entwurf.md:755`) |

**Kunde** und **Artikel** brauchen keinen eigenen Port: Kunden und Benutzer liefert `IWarehouseNames` (`GP` 3.1), Artikel
des Moduls Artikel `IWarehouseItemCatalog`; Leistungsartikel der Auftragsanlage löst der Auftrag selbst auf.

### 6.2 Modulinterne Verträge, die Teil 1 benutzt

| Vertrag | Anbieter | Gebrauch |
|---|---|---|
| `IStockBookingService.BookAsync(StockBookingRequest, StockMovementOrigin, Guid? userId, CancellationToken)` | LB (`LE` 8.3) | WR-40, WR-45 |
| `IStorageLocationRepository`, `IWarehouseTreeReader`, `IStockRepository`, `IStockJournalReader` | LK | Fächer, Bestand, Prüfungen |
| `WarehouseCounterStore.ReserveAsync` (internal, `GP` 3.3) | LK | `IWmsCounter` (WK, gleiche Assembly) |
| `IWarehouseNames`, `IWarehouseItemCatalog`, `IWarehousePrintLayoutSource` | LK | 3.15; `WarehouseDossier` mit `DateOnly? ClosingDate` (Nachzug W6b, WAK, A-161): Abschlussdatum vor heute → Portal zeigt Status 99 «erledigt», auch bei Reservationen (`WmsPortalOrderDirectory`) |
| `IRentAccountLineRepository` | MK | Zuordnung der Mietzeile in `IRentSerialNumbers` |
| `IWmsTrackingJournal.RecordBaseStagesAsync`, `IWmsTrackingReader.HasInboundTrackingAsync` | TRK (Teil 5, gleiche Welle) | Grundstufen 20/30 (WR-53, WR-54); Soll der Einlagerung am Gerät (6.6) |
| `ISpreadsheetWriter` (nur falls WL oder WA Excel liefern) | OX (Teil 2, gleiche Welle) | – |

### 6.3 Modulinterne Verträge, die Teil 1 anbietet

```csharp
// W/Infrastructure/Wms/Serials/WmsRentSerialNumbers.cs (WL) – setzt den Port des Mietkontos um (ME 8.4; GP:259)
// Registrierung in AddWmsSerials(): services.Replace(ServiceDescriptor.Scoped<IRentSerialNumbers, WmsRentSerialNumbers>());
// muss nach AddRentalPersistence() stehen. Ändert verfolgte Entitäten und speichert NICHT (wie IRentLedger, GP 3.3).
internal sealed class WmsRentSerialNumbers : IRentSerialNumbers
{
    public bool IsAvailable => true;
    // Journalzeilen mit RentAccountLineId in der Menge; Nummer, Bewegung, Bemerkung, Zeit; nach Nummer, Zeit (ESQL/procedures/usp_CUST_RENT_LL_InitRentAccount.sql:401-413)
    public Task<IReadOnlyList<RentSerialNumberEntry>> ListAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken);
    // Seriennummern, deren Journal auf dieser Mietzeile «beim Kunden» (3) zeigt und keine spätere Rücknahme (< 3) hat → Sold (6),
    // Journal «Verkauf ausstehender Saldo» mit OrderPositionId = salePositionId (ESQL/…SaleItemBalanceRentAccountDetail.sql:196-232); wiederholbar
    public Task<Result> MarkSoldAsync(Guid rentAccountLineId, Guid salePositionId, CancellationToken cancellationToken);
}

// I/Warehouse/Wms/Core/WmsItemCatalogDecorator.cs (WK) – E-1
// Registrierung in AddWarehouseWmsIntegration() NACH den Adaptern von LK (Aufruf am Ende von AddHeliosWarehouseIntegration):
// services.Replace(ServiceDescriptor.Scoped<IWarehouseItemCatalog>(sp => new WmsItemCatalogDecorator(
//     ActivatorUtilities.CreateInstance<WarehouseItemCatalogAdapter>(sp), sp.GetRequiredService<IWmsItemReader>())));
internal sealed class WmsItemCatalogDecorator(IWarehouseItemCatalog inner, IWmsItemReader wmsItems) : IWarehouseItemCatalog
{
    public bool IsAvailable => true;   // Kundenartikel sind immer auflösbar
    // Kundenartikel aus wms_items: Number, Name (Sprache), GroupTypeNumber = Typ der WMS-Gruppe (sonst 1), IsWarehouseRent = false,
    // GroupId/CategoryId = WMS-Ids, HasSerialNumbers, IsHelperItem = false, IsWarehouseBox, IsActive; übrige Ids an inner.
    public Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken);
}

// W/Application/Wms/Common/WmsTaskReleaseHook.cs (WK) – für Teil 3 (Zwischenstände). Vorgabe: tut nichts.
public interface IWmsTaskReleaseHook { Task OnReleasedAsync(Guid taskId, int direction, CancellationToken cancellationToken); }   // speichert nicht
```

### 6.4 Zulieferungen in anderen Modulen (Paket WA)

```csharp
// O/Application/Integration/Wms/OrderWmsOffers.cs – Angebote des Auftrags; ohne Route, nur Anmeldung (V M-9), wiederholbar (V S-3)
public sealed record CreateWarehouseOrder(Guid RequestId, Guid DossierId, WarehouseOrderInput Order) : ICommand<WarehouseOrderCreatedDto>;
    // legt Auftrag mit DossierId (Bereich, Sparte, Kunde aus dem Dossier wie CreateOrder), Etappe 1, Adressen, Leistungspositionen an
    // (Preise wie AddOrderPositions); RequestId schon bekannt → bestehender Auftrag, WasCreated = false
public sealed record UpdateWarehouseOrder(Guid OrderId, WarehouseOrderInput Order) : ICommand;   // Kopf, Etappe 1, Adressen und Leistungspositionen ersetzen
public sealed record DeleteWarehouseOrder(Guid OrderId) : ICommand;                              // wie DeleteOrder, ohne Versionsmarke; gelöscht = Erfolg
public sealed record GetWarehouseTasks(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<WarehouseTaskInfoDto>>;     // ≤ 200
public sealed record GetWarehouseOrderHeads(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<WarehouseOrderHeadDto>>;
public sealed record ListWarehouseTaskIds(IReadOnlyList<Guid> OrderIds, DateOnly From, DateOnly To, bool ShownInSchedulingOnly) : IQuery<IReadOnlyList<Guid>>;   // Abgleich (Teil 2)
public sealed record ListWarehouseDeliveryPositions(Guid TaskId) : IQuery<IReadOnlyList<WarehouseDeliveryPositionDto>>; // Gruppenarten 1, 3 ohne Lagermiete
public sealed record RaiseWarehouseTaskStatus(Guid TaskId, int Status) : ICommand;               // OrderTask.RaiseStatus
public sealed record CloseWarehouseTaskPositions(Guid TaskId) : ICommand<int>;                  // WR-59
// Datensätze Feld für Feld wie die Port-Datensätze 6.1 (WarehouseOrderInput ≙ WmsOrderDraft ohne RequestId/DossierId;
// Nachzug W6b, WAK, A-161: + ContactPerson, ContactPhone, ContactMobile, ContactEmail, CostCenter, KeepCustomerContact,
// Notes null = unverändert; Referenz und Kostenstelle auf die Länge des Auftrags gekürzt, die Portaldaten behalten 200).

// O/Application/Integration/Wms/OrderWmsHeadSync.cs (Nachzug W6b, WAK, A-161) – Meldung des Auftrags an das WMS;
// Vorgabe tut nichts (TryAdd), der Host ersetzt sie durch I/Warehouse/Wms/Orders/OrderWmsHeadSyncAdapter.cs
public sealed record OrderWmsHeadChange(Guid OrderId, string Title, DateOnly OrderDate, string CustomerReference, string ContactPerson,
    string ContactPhone, string ContactMobile, string ContactEmail, string CostCenter);
public interface IOrderWmsHeadSync
{
    Task<Result> HeadChangedAsync(OrderWmsHeadChange before, OrderWmsHeadChange after, CancellationToken cancellationToken);
}
    // aufgerufen am Ende von UpdateOrderHandler; der Adapter sendet im Lager
    // SyncWmsPortalOrderHead(Guid OrderId, WmsPortalOrderHead Head, WmsPortalOrderHead? Previous) : ICommand
    // (W/Application/Wms/Orders/Portal/WmsPortalOrderHeadSync.cs, nur Anmeldung) und führt die Portaldaten (3.9) nach.
    // Keine gemeinsame Transaktion: das Lager wird vor dem Auftrag gespeichert; scheitert der Auftrag an einer
    // gleichzeitigen Änderung, kommt dessen 409.
// O/Domain/Wms/OrderWarehouseRequest.cs (neu): Tabelle orders.order_warehouse_requests (tenant_id, request_id) eindeutig, order_id, task_id, created_at.

// P/Application/DossierIntegration/WarehouseDossierCommands.cs (neu) – Angebot des Dossiers, ohne Route
public sealed record EnsureWarehouseMonthDossier(Guid CustomerId, Guid DepartmentId, Guid BranchId, int Year, int Month, string Name1,
    Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId) : ICommand<Guid>;
    // sucht nach WR-55; sonst Dossier.Open mit Bestelldatum = 1. des Monats und danach MarkAsWarehouseDossier()
public sealed record GetDefaultWarehouseOrderChecklist(Guid BranchId) : IQuery<Guid?>;
// benannt P/Domain/Dossiers/Dossier.cs: public void MarkAsWarehouseDossier();   // setzt IsWarehouseDossier = true (Dossier.cs:201-202)
```

### 6.5 Angebote für die Teile 2 bis 5 (Befehle und Abfragen von Teil 1)

| Paket | Name und Signatur (Auswahl; Datensätze in den Signaturen 8.3 bis 8.7) | Recht | Route (`api/v1/warehouse/wms/…`) |
|---|---|---|---|
| WS | `SearchWmsClients`, `GetWmsClient`, `SaveWmsClient(WmsClientInput)`, `DeleteWmsClient`; `SearchWmsItems(WmsItemSearch)`, `GetWmsItem`, `SaveWmsItem`, `DeleteWmsItem`; Gruppen, Kategorien, Hersteller je Lagerkunde; `UploadWmsItemPicture`, `GetWmsItemPictureContent`, `DeleteWmsItemPicture`; `GetWmsPriceModel(ClientId)`, `SaveWmsPriceModel`, `CalculateWmsPrices(ClientId, LineTypeNumber, ItemIds)`; `SetWmsUserOrderGroup` | `wms.clients.*`, `wms.items.*`, `wms.pricing.*` | `clients`, `items`, `items/{id}/pictures`, `pricing`, `users/{id}/order-group` |
| WL | `ResolveLocationCode(string Code)`, `SetLocationWmsAttributes`, `GenerateRackBins`, `DeleteRackBins`, `ListLocationLabels(LocationId)`; `SearchSerialNumbers`, `GetSerialNumber` (mit Journal), `ReserveSerialLabelNumbers`, `MarkSerialsPrinted`, `ListSerialLabelData`, `GetWmsItemInfoSheet` (`ListItemNumberLabelData` entfällt mit dem Artikelnummer-Etikett, C-097, A-157); `GetSerialLocationInfo(string Number)`, `GetBinContent(LocationId)`; `ListSerialStockDeviations`, `PreviewSerialStockAlignment`, `AlignSerialStock` (A-148); `RunWmsStockHistory(Date)`, `ListWmsStockHistory(ClientId, From, To)` | `wms.items.view`, `wms.locations.edit`, `wms.admin` | `locations`, `serials`, `history` |
| WB | `RegisterSerialNumbers`, `StoreWms`, `DisposeWms`, `RelocateOut`, `RelocateIn` (je `WmsBookingInput`) : `ICommand<WmsBookingResult>`; `GetWmsBooking(BookingId)`; `ListOpenRelocations(ClientId?, OlderThanDays?)`; `ListWmsStock(ClientId, …)`, `ListReservedItems(ClientId)` | `wms.bookings.edit`, `wms.items.view` | `bookings/{kind}`, `bookings/{id}`, `relocations`, `stock` |
| WA | `CreateWmsOrder`, `UpdateWmsOrder`, `DeleteWmsOrder`; `GetWmsTask`, `SaveWmsOrderLines`; `ListDeviceTasks(Direction)`, `AcceptWmsTask`, `ReleaseWmsTask`, `CompleteTaskIssue`, `CompleteTaskReceipt`, `CloseWmsTask`; `GetDeliveryNoteData(TaskId)`, `ArchiveDeliveryNote`; `ListStepCosts(ClientId, From, To)`; `SyncWmsTaskStatuses` | `wms.orders.*`, `wms.bookings.edit` | `orders`, `tasks/{id}/…`, `device-tasks`, `step-costs` |
| WH (Nachführung 08.12.2026) | `BookWmsDesk`; `ListWmsDeskItems`, `GetWmsDeskItem`, `ListWmsDeskSources`, `ListWmsDeskTargets`, `ListWmsDeskSerials`, `CheckWmsDeskSerials`, `ListWmsDeskTasks`, `ProposeWmsDeskLines`, `ListWmsDeskClients` (8.9; die letzte neu in der Nachbesserung 08.12.2026), `ListWmsDeskGroups` (Nachzug W6, A-157) | `wms.desk.edit` (4.9) | `desk-bookings`, `desk-bookings/…` |

Abgleich 26.11.2026: Die Routen `bookings/register`, `bookings/store`, `bookings/dispose`, `bookings/relocate-out`,
`bookings/relocate-in`, `device-tasks` und `tasks/{id}/accept`, `…/release`, `…/issue`, `…/receipt` baut Teil 1 **nicht**:
Die einzige Geräteschnittstelle ist `api/v1/warehouse/wms/scanner/…` von Teil 3, die die Verträge 6.6 aufruft (zwei
HTTP-Wege für dieselbe Buchung wären doppelt zu sichern). Die Befehle bleiben als Anwendungsfälle hinter den Verträgen
(Tests). Neu: in WS `ListWmsUserSettings`, in WL `MarkSerialsPrinted`, Vorschau (`DryRun`) bei `GenerateRackBins`,
`DeleteRackBins` und `CloseWmsTask` (Teil 2 WR-M72 bis WR-M74). Nachführung 08.12.2026: Die Handbuchung der Maske
«Lager» hat eine eigene Route `desk-bookings` (WH, 8.9). Sie ist keine Geräteschnittstelle: andere Rechte (Maske
«Lager» und die Maske der Rechte «Lager: Kundenartikel buchen», 4.9), eigene Eingabe (Zeilen mit Seriennummern statt Scans), derselbe Buchungsdienst.

### 6.6 Verträge für die Teile 2 bis 5 (Abgleich 26.11.2026, verbindlich)

Die Teile 2 bis 5 rufen Teil 1 **nur** über diese modulinternen Verträge: Sie lesen ohne Verfolgung oder ändern
verfolgte Entitäten und speichern **nicht**; der Befehl des aufrufenden Teils speichert einmal (`GP` 1.1, 3.3). Wo ein
Vertrag einen Port in ein anderes Modul ruft (Auftrag, Dossier), steht «Port»: Das andere Modul speichert dort selbst,
der Zwischenstand ist nach `V` S-6 lesbar. Die Vorschläge der Teilentwürfe sind abgebildet (rechte Spalte); weicht ein
Datensatz ab, gelten Name und Typen dieser Tabelle, die Felder des Vorschlags kommen dazu, soweit sie aus den Daten von
Teil 1 folgen. Typen von Teil 1 gehen vor: `WmsDirection` (statt `WmsOrderDirection`), `WmsBookingKind` (8.3; Teil 3
`StoreIn` = `Store`, `TransferOut` = `RelocateOut`, `TransferIn` = `RelocateIn`, `OrderIssue` = `IssueForOrder`,
`OrderReceipt` = `ReceiveForOrder`), `WmsBookingInput`, `WmsBookingLineInput`, `WmsBookingResult`, `WmsBookingIssue` (8.6).
Die Dateien liegen in den Ordnern der genannten Pakete (8.1).

| Vertrag (Ordner, Paket) | Methoden | Datensätze, Regeln | ersetzt den Vorschlag |
|---|---|---|---|
| `IWmsClientDirectory` (`W/Application/Wms/Clients/`, WS) | `GetAsync(clientId)`, `GetManyAsync(ids)`, `FindByLegacyIdAsync(int)`, `ListForDevicesAsync()` (nur mit Kürzel, WR-01), `GetVisibleClientIdsAsync()` (`null` = alle; über den betreuenden Bereich, `LE` R-L05), `GetPaperFactsAsync(clientId, language)` | `WmsClientInfo(Guid Id, int Number, string Abbreviation, string Name, string Email, Guid CustomerId, Guid DepartmentId, Guid BranchId, string OrderGroup, bool IsActive, bool IsDeleted, int? LegacyId)`; `WmsClientPaperFacts` wie Teil 2 8.3 (Kopf und Fuss in der Sprache, WR-05) | Teil 4 B-1; Teil 2 `IWmsClientReader`; Teil 5 `IWmsClientScope`; Teil 3 `IWmsDeviceCatalog.ListClientsAsync` |
| `IWmsUserSettings` (`W/Application/Wms/Clients/`, WS) | `GetAsync(userId)`, `ListAsync()` | `WmsUserSettingInfo(Guid UserId, string OrderGroup)`; geändert über `SetWmsUserOrderGroup` | Teil 3 `ScannerProfile` (entfällt) |
| `IWmsItemCatalog` (`W/Application/Wms/Items/`, WS) | alle Methoden von Teil 4 B-2 (Suche, Lesen, Speichern, Bilder, Gruppen, Kategorien, Hersteller je Lagerkunde); dazu für das Gerät `ListGroupsAsync(clientId, language)`, `ListItemsAsync(groupId, search, language)`, `FindByItemNumberAsync(clientId, number, language)` (WR-11), `GetItemCardAsync(itemId, language)`, `OpenFirstPictureAsync(itemId)`; Suche über `WmsItemQuery` mit `bool OnlySerialItems = false` (nur Artikel mit Seriennummern, gefiltert vor der Grenze; Nachzug W6b, FW, A-159) | Datensätze von Teil 4 B-2 und Teil 3 6.1 (`WmsItemOption`, `WmsItemCard`, `WmsPicture`), Felder auf `WmsItemData` abgebildet (`QuantityPerBox` = `QuantityInBox`); Bestand, reserviert, verfügbar nach WR-62; ohne gespeicherte Vorschau liefert `WmsPictureSize.Preview` das Original (Teil 4 B-8; verkleinert wird im Browser) | Teil 4 B-2; Teil 3 `IWmsDeviceCatalog` (ohne Fachinhalt) |
| `IWmsPriceCalculator` (`W/Application/Wms/Pricing/`, WS) | `CalculateAsync`, `ListItemPricesAsync` (Teil 4 B-3), `StepCostsAsync(clientId, from, to, distanceId?)` | WR-71, WR-72 | Teil 4 B-3; Teil 2 `IWmsPriceCalculator.StepCosts` |
| `IWmsScanLookup` (`W/Application/Wms/Serials/`, WL) | `FindCodeAsync(code)`, `FindManyAsync(serialIds)`, `ResolveLocationCodeAsync(code)` (WR-33), `CheckForPurposeAsync(WmsBookingKind, WmsCodeInfo, taskId?)` (WR-21, WR-42), `GetBinContentAsync(locationId, language)`, `GetItemLocationsAsync(itemId)` (Fachhinweise und Fachwahl am Gerät: nur Fächer – Art Fach, nicht gelöscht, in einem Lagerhaus – mit Bestand des Kundenartikels, jüngster Bestand zuerst, höchstens 200; Nachzug W6b, FW, A-159) | `WmsCodeInfo` wie Teil 3 6.1, dazu `Guid? LastIssueTaskId` (Etappe der letzten Auslagerung auf Auftrag); «an Lager» = Zustand 1, 2 | Teil 3 `IWmsScanLookup`, `IWmsDeviceCatalog.GetBinContentAsync`; Teil 5 `IWmsSerialLookup` |
| `IWmsSerialReader` (`W/Application/Wms/Serials/`, WL) | `ListByItemAsync(itemId, page, pageSize)`, `SearchAsync(prefix, take)` (im Sichtbereich), `ListByLinesAsync(lineIds)`, `ListLabelsAsync(serialIds)`, `MarkPrintedAsync(serialIds)` | Zustandstexte `SerialStateRules.Text(SerialState, language)` (WK, 4.11): 0 «erfasst», 1 und 2 «eingelagert», 3 «bei Kunde», 4 «entsorgt», 5 «wieder eingelagert», 6 «verkauft», 7 «Umlagerung» | Teil 2 Seriennummern, Etiketten, `WmsSerialStates.Text` |
| `IWmsLocationAdmin` (`W/Application/Wms/Locations/`, WL) | `IsWmsWarehouseAsync(locationId)` (Kennzeichen 3.7 am Lagerhaus des Orts), `ListWmsWarehouseIdsAsync()` | – | Teil 2 «Kennzeichen WMS-Lager» (WR-M70) |
| `IWmsStockHistoryReader` (`W/Application/Wms/History/`, WL) | `ListTotalsAsync(clientId, from, to)`; `CountSerialPalletsNowAsync(clientId)` (WR-80 auf den heutigen Stand, für L03); `CountJournalPalletsAsync(clientId, date)` (WR-81, für L05) | `WmsStockHistoryTotal(Guid ClientId, DateOnly RunDate, decimal Pallets, decimal TotalQuantity, int? LocationCount)`; `Pallets` = «Paletten (Seriennummern)»; ohne `Definition` (Nachführung 08.12.2026) | Teil 2 (L03, L04, L05, `xslager-desk-check`) |
| `IWmsBookingEngine` (8.6, WB) | `BookAsync(kind, input, order?, userId)` (auch `Register`, WR-47), `FindAsync(bookingId)` | alles oder nichts (WR-41); Wiederholung über `BookingId` (WR-40); Aufrufer: Teil 3 (`Origin = 2`), WA (Abschluss auf Auftrag) und WH (Handbuchung, `Origin = 1`, Arten `Store`, `Dispose`, `Relocate` und über `IWmsDeviceOrders.CompleteAsync` die Arten auf Auftrag) | Teil 3 `IWmsBookingService`, `IWmsSerialRegistry` |
| `IWmsDeviceOrders` (`W/Application/Wms/Orders/`, WA) | `ListAsync(direction, userId, today)` (WR-52; Standort aus `wms_user_settings`), `GetLinesAsync(taskId, direction, language)`, `GetLockAsync(taskId, direction)`, `AcceptAsync(taskId, direction, userId)`, `ReleaseAsync(taskId, direction, userId, isAdministrator)` (WR-51), `CompleteAsync(taskId, direction, input, allowOverbooking, allowAdditionalItems, userId)` (WR-53, WR-54 über `IWmsBookingEngine`), `NotifyTaskStatusAsync(taskId)` (WR-61; «Port», erst **nach** den eigenen Änderungen wie Schritt (c) in `GP` 3.3, als letzter Schritt des Befehls – nicht «nach dem Speichern»: gespeichert wird danach einmal; scheitert er, `TaskStatusSync = 1`). `AcceptAsync` und `CompleteAsync` ändern nur verfolgte Entitäten und speichern nicht; liefert `CompleteAsync` `Applied = false`, verwirft der Aufrufer seine ungespeicherten Änderungen, bevor er antwortet (WH: Ablauf 5, Schritt 5d; Nachbesserung 08.12.2026) | Datensätze von Teil 3 6.1 (`WmsDeviceOrderRow`, `WmsTaskLock`) mit `WmsDirection`; Zeilen als `WmsTaskLineView` (unten). Einlagerung: Soll-Zeilen nur, wenn `IWmsTrackingReader.HasInboundTrackingAsync` gilt, wie `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderDetailListMoveIn.sql:59-79` [Beobachtet]; bei der Abnahme zu bestätigen | Teil 3 `IWmsDeviceOrders` |
| `IWmsTaskDirectory` (`W/Application/Wms/Orders/`, WA) | `FindTaskAsync(orderNumber, taskNumber)`, `GetTaskAsync(taskId)`, `GetTasksAsync(taskIds)`, `ListTasksAsync(clientId, from, to, shownInSchedulingOnly)`, `GetOrderPartAsync(orderId)`, `ListLinesAsync(taskId, WmsDirection?)`, `ListLineTypesAsync(language)` (Liste 1087, `wms_line_types`) | `WmsTaskView` = `WmsTaskInfo` (6.1) + `ClientId`, `ClientName`, `ClientBranchId`, `LockedByUserId`, `LockedByName`, `LockedDirection`; `WmsTaskLineView(Guid LineId, Guid TaskId, Guid ItemId, string ItemNumber, string ItemName, bool HasSerialNumbers, bool HasAssetNumber, int LineTypeNumber, decimal Quantity, decimal DeliveredQuantity, decimal UnitPrice, string Room, WmsProcessingState State, bool IsAdditional, IReadOnlyList<WmsLocationHint> Hints, decimal? Duration = null, decimal? Available = null)` (die letzten zwei Nachzug W6, A-157); `ListTasksAsync` höchstens 2'000 Etappen (`WmsOrderLimits.MaxTasksPerPeriod`), gefiltert vor der Grenze (A-157) | Teil 5 `IWmsTaskDirectory`; Teil 2 `GetWmsOrderPart`, `ListWmsTaskLines`, P-WL1 (entfällt) |
| `IWmsAvailableStock` (`W/Application/Wms/Orders/WmsOrderQueries.cs`, Umsetzung `W/Infrastructure/Wms/Items/WmsStockFigures.cs`; Nachzug W6, WAZ, KLN; A-157, A-162) | `GetAsync(itemIds)` → `WmsItemStock` je Kundenartikel (fehlend = 0) | «Verfügbar» der Auftragszeile (WR-62): Mengenartikel nur unter Lagerhäusern ohne «Reparatur», in jeder Tiefe; Seriennummern an allen Orten; in Blöcken zu 200 Artikeln; benutzt von `GetWmsTaskHandler` (`WmsTaskLineView.Available`, dazu `Duration`) | – |
| `IWmsOrderLines` (`W/Application/Wms/Orders/`, WA) | `UpsertTrackedLineAsync(taskId, WmsDirection, itemId, deliveredQuantity)` (Teil 5 WR-T63: Zeile mit Menge 0 und `IsAdditional`, sonst gelieferte Menge setzen) | WR-50 | Teil 5 `IWmsOrderLines` |
| `IWmsPortalOrderIntake`, `IWmsPortalOrderDirectory` (Verträge `W/Application/Wms/Orders/WmsPortalOrderContracts.cs`, WA; gebaut im Kern in `W/Application/Wms/Orders/Portal/` – `WmsPortalOrderIntake`, `WmsPortalOrderDirectory`, `WmsPortalOrderMapping`, `WmsPortalOrderHeadSync` –, Nachzug W6, WAP, A-156) | wie Teil 4 B-4, B-5 | Portaldaten in `wms_order_portal_data` (3.9, A-156, A-163); Status, Nummern, Titel, Datum und Dossier live über den Order-Port; 99 = «nicht ändern», nie gespeichert, nur 14 → 15; 99 «erledigt» bei Abschlussdatum des Dossiers vor heute (A-161); Dossier gegen Kunde: Regel `wms.order.dossier_not_of_customer`; Notiz = Bemerkungen nur bei Aufträgen aus dem Portal, Kontakt-Id eines Maskenauftrags bleibt (`KeepCustomerContact`, A-161). Anlegen nach WR-56 mit `RequestId = OperationId` («Port»); `PortalAccountId` in `wms_orders` (3.9), in `WmsPortalOrderView` zusätzlich `LegacyOrderUserId` (Teil 4 B-6); Ändern nach WR-57 (409 `warehouse.wms.order.not_changeable`), Löschen nach WR-58 (`…not_deletable`); Anhänge über `IWmsTaskDocumentStore` (Art 2) | Teil 4 B-4, B-5 |
| `IWmsDeliveryNoteData` (`W/Application/Wms/Orders/`, WA) | `GetAsync(taskId, language)` | Zeilen = Kundenartikel-Zeilen und `ListDeliveryPositionsAsync` (WR-60) als `WmsDeliveryNoteLine` (Teil 2 8.3), Texte `WmsClientPaperFacts` | Teil 2 OD (Lieferschein, Bestätigungen für Teil 4); `GetDeliveryNoteData` |
| `IWmsTaskDocumentStore` (`W/Application/Wms/Orders/`, WA) | `StoreAsync(orderId, taskId, kind, fileName, contentType, content)` → Dokument-Id; `OpenAsync(documentId)`; `ListAsync(orderId)` | Port `IWmsDocumentArchive` (6.1), ohne Anbieter Ersatz-Ablage `wms_task_documents` (3.9) | Teil 2 P-WD2 (entfällt); Teil 4 B-5 `OpenDocumentAsync` |
| `IWmsTaskReleaseHook` (6.3, WK) | Umsetzung **S3** (Teil 3): verwirft die Scanliste der Etappe und Richtung | WA ruft ihn bei `ReleaseAsync` von aussen und bei `CloseWmsTask`; **WH** ruft ihn in `BookWmsDesk` nach dem gelungenen Abschluss einer Richtung auf Auftrag (Ablauf 5, Schritt 5e; nie bei einer Ablehnung; Nachbesserung 08.12.2026) | Teil 3 (dort bisher nicht genannt) |
| `IWmsTrackingJournal`, `IWmsTrackingReader` | Anbieter **TRK** (Teil 5, gleiche Welle); Benutzer WB, WA | `wms-tracking-entwurf.md` 6.3 | – |

---

## 7. Übernahme der WMS-Daten und der ERP-Seriennummern

### 7.1 Tabellen, Mengen, Befehle

| Alt-Tabelle (Datenbank) | Zeilen (Grösse) | Ziel | Befehl |
|---|---|---|---|
| `tblCompanyDepartment`, `…Branch` (WMS) | 11, 12 | `wms_clients`, `wms_client_branches` | `wms-clients` |
| `tblUser` (WMS) | 184 (nur Name, Personal-Nr., `strOccupation`) | `wms_user_settings`, `wms_legacy_keys` (`user`); einzige Übernahme des Standorts (Teil 3 nur Bericht) | `wms-clients` |
| `tblTypeMaster` Gruppe 1087 (WMS) | (Teil von 411) | `wms_line_types` | `wms-clients` |
| `tblItemGroup`, `tblItemCategory`, `tblItemManufacturer` (WMS) | 156, 61, 74 | Stamm 3.4 | `wms-items` |
| `tblItem` (WMS) | 3'453 (1,76 MB) | `wms_items`; Nicht-Kundenartikel → `wms_legacy_keys` (`erp-item`) | `wms-items` |
| `tblItemPicture` (WMS) | 2'267 (1'227,39 MB) | `wms_item_pictures`, `wms_files` | `wms-pictures` |
| `tblWarehouse`, `…Floor`, `…Rack`, `…Bin`, `…Mapping` Typ 1–4 (WMS) | 6, 15, 29, 3'393, 6'388 | `storage_locations` (+ 3.7) | `wms-locations` |
| `tblWarehouseDetail` + Mapping Typ 7 (WMS) | 2'919 (1,07 MB) | `stock_balances` | `wms-stock` |
| `tblWarehouseJournal` (WMS) | 29'159 (11,20 MB), alle Jahre | `stock_movements` | `wms-stock` |
| `tblItemSerialNo`, `…Journal` (WMS) | 37'677 (4,95 MB), 80'382 (16,51 MB) | `serial_numbers`, `serial_number_journal` | `wms-serials` (das Tracking-Journal, 10'665 Zeilen, übernimmt Teil 5 mit `wms-tracking`; Abgleich 26.11.2026) |
| `xst_AutoId` (WMS, Schlüssel `ITEMSERIAL_*`) | 161 | `warehouse_counters` | `wms-serials` |
| `tblItemSerialNo`, `…Journal` (ERP) | 104'522 (14,61 MB), 3'327'989 (781,88 MB) | `serial_numbers`, `serial_number_journal` (`Origin = 1`) | `serial-numbers [--from-year 2020]` |
| `tblOrder`, `tblOrderTask`, `tblOrderDetail` (WMS) | 6'321, 6'383, 23'924 (9,45 MB) | `wms_orders`, `wms_tasks`, `wms_order_lines` (nur Kundenartikel) | `wms-orders [--create-missing]` |
| `tblOrder` (Kopf, Kontakt, Kostenstelle) und `tblOrderAddress` der Etappe 1 (WMS; Export `wms-orders.WMS_tblOrderAddress.sql` → `WMS_tblOrderAddress.json`, Pflichtdatei) | je Auftrag eine Zeile | `wms_order_portal_data` (3.9; Nachzug W6b, WUP, A-163; `tools/Helios.LegacyImport/WmsOrderPortalImport.cs`; wiederholbar, in Helios geänderte Zeilen bleiben mit Befund) | `wms-orders` |
| `tblItemPriceModel*` (WMS) | 4, 29, 20, 5, 32 | Preismodell 3.10 | `wms-pricing` |
| `xst_trtWMSStockHistoryQueue`, `…Total` (WMS) | 11'268, 11'268 (1,07 MB) | `wms_stock_history_runs` (Zahlen des Originals unverändert; `LocationCount` zählt der Export je Lauf aus den Detailzeilen, WR-82) | `wms-history [--with-lines]` |
| `xst_trtWMSStockHistoryDetail` (WMS) | 2'522'570 (523,76 MB) | `wms_stock_history_lines` nur mit `--with-lines` (Q-WK-1) | `wms-history` |
| – | – | Prüfungen, schreibt nichts | `wms-check` |
| – | – | Angleichung der Seriennummern an den Bestand am Stichtag (C-097, A-148; 7.4): Vorschau, Auswahl, Bericht | `wms-align [--client] [--selection <json>] [--accept-proposal] [--report] [--dry-run]` |

### 7.2 Exporte (nur lesend über `scripts/20_export_masterdata.py`)

- Dateien `IMP/exports/<befehl>.<Name>.sql`; das Skript schreibt `output/export/masterdata/<Name>.json` nach dem
  **mittleren Teil** des Dateinamens (`scripts/20_export_masterdata.py:4-8`, `:98-110`). WMS-Exporte heissen deshalb
  `wms-….WMS_<Tabelle>.sql` (Ausgabe `WMS_<Tabelle>.json`) und überschreiben keine ERP-Datei (`tblItem.json`,
  `tblCompanyDepartment.json`, `xst_AutoId.json`, `GP` 5 letzter Absatz); der ERP-Export heisst
  `serial-numbers.tblItemSerialNo.sql`, `serial-numbers.tblItemSerialNoJournal.sql` (`LE` übernimmt sie nicht, `LE:765`).
- Aufruf: `python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only wms-clients` (je Befehl);
  `serial-numbers` mit der Vorgabe `--db XS_ERP_V250_Welti`. **Schutz gegen falsche Datenbank:** jede Abfrage liefert
  `DB_NAME() AS strSourceDb` und filtert `WHERE DB_NAME() = N'XS_WMS_DATA_Welti'` (bzw. `N'XS_ERP_V250_Welti'`); die
  Übernahme bricht ab, wenn die Datei leer ist oder `strSourceDb` nicht passt («WMS_tblItem.json stammt nicht aus der
  WMS-Datenbank»). So schadet ein WMS-Befehl gegen die ERP-Datenbank nicht. Umgekehrt ist `--only` mit `--db XS_WMS_DATA_Welti` **Pflicht**:
  ohne liefen alle ERP-Abfragen gegen die WMS-Datenbank und überschrieben deren `<Tabelle>.json`
  (`scripts/20_export_masterdata.py:77-78`, `:98`). Regel und Prüfung `strSourceDb` gelten für alle WMS-Exporte der Teile 2
  bis 5 (`WG` 7.4).
- Feste Spaltenlisten (`SELECT *` lehnt das Skript ab, `:40-41`); keine Spalte mit Zugangsdaten (`strToken`,
  `strMobilePsw`, `strMobileUser`, `strUserId` werden nicht genannt). Texte über `tblTextDetail` wie
  `IMP/exports/items.tblItem.sql:4-9`, `:85-120` (Sprachen 1 bis 4, jüngste Zeile). Gelöschte Zeilen werden geliefert.
- Bilder: das Skript liefert `varbinary` als Hex (`scripts/20_export_masterdata.py:62`); `WMS_tblItemPicture.json`
  wird rund 2,5 GB gross und gestreamt gelesen (`JsonSerializer.DeserializeAsyncEnumerable`, wie
  `IMP/OrderImportSupport.cs:917`).

```sql
-- wms-clients.WMS_tblCompanyDepartment.sql (Nur lesend. Ergebnis als <Export-Ordner>/WMS_tblCompanyDepartment.json)
SELECT DB_NAME() AS strSourceDb, D.intCompDepID, D.intDepNumber, D.strAbbr, D.strName, D.strNotes, D.intPriceID, D.strOtherPagesTray,
       D.strEMail, D.intCustomerID, D.intText1_tx_key, D.intText2_tx_key, D.intText3_tx_key, D.intText4_tx_key, D.intText5_tx_key,
       D.intText6_tx_key, D.intCompanyID, D.dbStatus, D.dtmCreatedDate, D.dtmUpdatedDate
FROM dbo.tblCompanyDepartment AS D WHERE DB_NAME() = N'XS_WMS_DATA_Welti' ORDER BY D.intCompDepID;
-- wms-clients.WMS_tblTextDetail.sql: Texte der Lagerkunden (Schlüssel aus obiger Abfrage), alle Sprachen
SELECT DB_NAME() AS strSourceDb, T.intTxtDID, T.intTxtID, T.intLanguageID, T.strText
FROM dbo.tblTextDetail AS T
WHERE DB_NAME() = N'XS_WMS_DATA_Welti' AND T.intTxtID IN (SELECT K.k FROM dbo.tblCompanyDepartment AS D
      CROSS APPLY (VALUES (D.intText1_tx_key), (D.intText2_tx_key), (D.intText3_tx_key), (D.intText4_tx_key), (D.intText5_tx_key), (D.intText6_tx_key)) AS K(k))
ORDER BY T.intTxtID, T.intLanguageID, T.intTxtDID;
-- wms-clients.WMS_tblCompanyDepartmentBranch.sql
SELECT DB_NAME() AS strSourceDb, B.intCompDepBraID, B.intCompDepID, B.intDepBraNumber, B.strAbbr, B.strName, B.strNotes, B.dbStatus
FROM dbo.tblCompanyDepartmentBranch AS B WHERE DB_NAME() = N'XS_WMS_DATA_Welti' ORDER BY B.intCompDepBraID;
-- wms-clients.WMS_tblUser.sql (ohne Zugangsdaten)
SELECT DB_NAME() AS strSourceDb, U.intUserID, U.strUserName, U.intAbacusID, U.strOccupation, U.dbStatus
FROM dbo.tblUser AS U WHERE DB_NAME() = N'XS_WMS_DATA_Welti' ORDER BY U.intUserID;

-- wms-serials.WMS_tblItemSerialNo.sql
SELECT DB_NAME() AS strSourceDb, S.intSerialID, S.intItemID, S.strSerialNo, S.intStatus, S.IsPrinted, S.intMappingID, M.intType AS intMappingType,
       M.intParentID AS intMappingParentID, S.intOrderDID, S.intStatusTracking, S.dbStatus, S.dtmCreatedDate, CU.strUserName AS strCreatedByName, S.dtmUpdatedDate
FROM dbo.tblItemSerialNo AS S
LEFT JOIN dbo.tblWarehouseMapping AS M ON M.intMappingID = S.intMappingID AND S.intMappingID <> 0
LEFT JOIN dbo.tblUser AS CU ON CU.intUserID = S.intCreatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti' ORDER BY S.intSerialID;

-- serial-numbers.tblItemSerialNoJournal.sql (ERP, 3,3 Mio. Zeilen; das Jahr und die offenen Mietzeilen filtert die Übernahme)
SELECT DB_NAME() AS strSourceDb, J.intSerialJournalID, J.intSerialID, J.intItemID, J.intRentAccountDID, J.intOrderDID, J.intCustomerID, J.intMappingID,
       J.intMoveType, J.intStatus, J.strRemarks, J.intReadCount, J.intQueueID, J.dbStatus, J.dtmCreatedDate, CU.strUserName AS strCreatedByName
FROM dbo.tblItemSerialNoJournal AS J LEFT JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
WHERE DB_NAME() = N'XS_ERP_V250_Welti' ORDER BY J.intSerialID, J.intSerialJournalID;
```

Die übrigen Exporte folgen demselben Muster mit allen Spalten der Tabellenköpfe (`WSQL/tables/<Tabelle>.sql`), die
Positionen zusätzlich mit `IGR.intType`, `ITM.intCompDepID` und `ITM.IsSerialNo` des Artikels und `intReferenceOrderDID`;
die Lagerorte mit `strAbbr` und den Massen; die Historie ohne Detailzeilen ausser im eigenen Export
`wms-history-lines.WMS_xst_trtWMSStockHistoryDetail.sql`. `wms-serials.WMS_xst_AutoId.sql` liest nur
`strTableName LIKE N'ITEMSERIAL[_]%'` (WMS-Datei, keine Kollision mit `xst_AutoId.json`).

### 7.3 Zuordnung der alten Schlüssel und Umsetzungen

| Alt | Neu | Regel |
|---|---|---|
| `tblCompanyDepartment.intCustomerID` (ERP-Kunde) | `CustomerId` über `Customer.LegacyId` | fehlt → Lagerkunde nicht übernommen, Bericht |
| Bereich, Sparte, Zuständige des Lagerkunden | aus dem jüngsten Helios-Dossier des Kunden mit `IsWarehouseDossier`; sonst Bereich `--department-number` (Vorgabe 301) / Sparte `--branch-number` (Vorgabe 3) (`ESQL/…SaveOrder.sql:247-248`); Zuständige aus diesem Dossier | Bericht nennt die Herkunft je Lagerkunde |
| `tblUser` (WMS) | Helios-Benutzer über `AbacusNumber = intAbacusID`, sonst über den Benutzernamen; `strOccupation` → `wms_user_settings.OrderGroup` | ohne Treffer → Bericht; Name bleibt in Journalen als Text; Konten für Benutzer ohne Helios-Gegenstück legt der Administrator nach dem Bericht von Hand an, keine automatische Anlage (entschieden 08.12.2026, Q-WK-6 = `WG` F-13) |
| `tblItem` mit Lagerkunde (`intCompDepID` und Gruppe eines Lagerkunden) | `wms_items` | übrige WMS-Artikel: gleicher `intItemID` **und** gleiche Nummer im Helios-Artikelstamm (`Item.LegacyId`) → `wms_legacy_keys` (`erp-item`); sonst Bericht |
| `tblWarehouseMapping` Typ 1–4 + Stammzeile | `StorageLocation.Create(…, legacyMappingId: null)` unter einem neuen Lagerhaus je WMS-Lager; Zuordnung `location` (Mapping-Id) | Lagerhaus: Bereich 301 (entschieden 08.12.2026, Q-WK-4; Schalter `--department-number`), Kennzeichen «WMS-Lagerhaus» gesetzt; Kürzel, Masse, Paletten über `SetWmsAttributes`; gelöschte als gelöscht |
| `tblWarehouseDetail` + Typ 7 | `StockBalance.Open` am Fach (Eltern-Mapping); Zuordnung `stock` | wie `LE` 7 «Bestand»; Summen je Ort und Artikel (negative Bestände, im Original seit dem 17.11.2016 möglich, behandelt die Übernahme wie `LE` 7 und nennt sie im Bericht); Abweichung zur Zahl der Seriennummern am Fach → Bericht; die Übernahme gleicht nicht an. Angeglichen wird nur bewusst mit `AlignSerialStock` bzw. `wms-align`, und zwar die Seriennummern an den Bestand (C-097, A-148). Abweichungen sind zu erwarten, wo in XS:Lager am Desktop gebucht wurde (F-WK-31; Vorgehen WR-97, Q-WK-8) |
| `tblWarehouseJournal` | `StockMovement.Record(…, Origin 9)`; Zuordnung `movement`; `BookingId` = UUID v5 aus («wms-queue», `intQueueID`); bei `intQueueID` 0 oder leer (NULL) je Zeile | Umlagerungszeilen mit nur einer Seite → Art 2 bzw. 1 mit Text «Umlagerung Ausgang/Eingang» (A-WK-05) |
| `tblItemSerialNo.intMappingID` | WMS: Fach = Eltern-Mapping des Typs 7; ERP: Fach über `StorageLocation.LegacyMappingId` (`LE` 7) | 0, gelöscht, unbekannt → leer; Zustand 1/2 ohne Fach → Bericht, getrennt nach Ursache (Fachbezug leer · 0 · Bestandszeile nicht vorhanden oder ohne Fach), weil das Original diese Fälle bei «Paletten (Seriennummern)» verschieden zählt (WR-80, WR-83; Nachbesserung 08.12.2026) |
| `intRentAccountDID` (ERP-Journal) | `RentAccountLineId` über `RentAccountLine.LegacyId` (`ME`) | 0 → leer; unbekannt → leer, Bericht |
| `intOrderDID` (WMS) | Kundenartikel-Position → `wms_order_lines` (`LegacyId`); sonst über `intReferenceOrderDID` → `OrderPosition.LegacyId` | Bericht |
| `intOrderDID` (ERP) | `OrderPosition.LegacyId` | – |
| `tblOrder.intReferenceOrderID`, `tblOrderTask.intReferenceOrderTaskID` | Helios-Auftrag und -Etappe über `LegacyId`; `wms_orders`, `wms_tasks` | ohne Gegenstück → Bericht; mit `--create-missing` über `CreateWarehouseOrder` mit `RequestId` = UUID v5 aus («wms-order», `intOrderID`) im Monatsdossier, Kontakt und Kostenstelle aus `tblOrder` im Auftragskopf (gekürzt; Nachzug W6b, A-161, A-163) |
| `tblOrderDetail` mit Gruppenart 1 eines Kundenartikels und `intReferenceOrderDID = 0` | `wms_order_lines`; Stand: Status ≥ 25 → 25, 21 → 21, sonst 15; `intOrderTyp` → `LineTypeNumber` | übrige Positionen sind mit den ERP-Aufträgen schon übernommen (Bericht zählt) |
| `tblOrderTask.intStatusTransfer` ≠ 0 | Sperre `LockedByUserId` über die Personal-Nr. | Bericht (offene Zwischenstände vor dem Stichtag abschliessen, `WG` 5) |
| `tblItemSerialNo` mit `Kind = 2` (Artikel ohne Seriennummern) | `serial_numbers` mit `Kind = 2`, ohne Ort und Zustand | – |
| `strSerialNo` doppelt (nicht gelöscht, gleiche Herkunft) | erste Zeile behält die Nummer, weitere → gelöscht übernommen | Bericht mit alten Schlüsseln |
| `xst_trtWMSStockHistoryQueue/Total` | `wms_stock_history_runs`: `Pallets` = `decTotalPalette`, `TotalQuantity` = `decTotalQty`, `LocationCount` = Zahl der verschiedenen `strWarehouseLocation` der Detailzeilen des Laufs (im Export gezählt) | – |

Alle Befehle: `--dry-run --report` zuerst; wiederholbar (vorhandene `LegacyId` bzw. Einträge in `wms_legacy_keys`
werden übersprungen); Berichte nennen nur alte Schlüssel und Zahlen.

### 7.4 Reihenfolge (Schritt 6 nach `GP` 5, nach W4)

Voraussetzung: `GP` 5 Schritte 0 bis 3 (`identity`, `departments`, `items`, `customers`, `dossiers`, `orders`,
`order-tasks`, `order-positions`, …; `rent-accounts`; `warehouse-locations`). Dann:
`wms-clients` → `wms-items` → `wms-pictures` → `wms-locations` → `wms-stock` → `serial-numbers --from-year 2020` →
`wms-serials` → `wms-orders [--create-missing]` → `wms-pricing` → `wms-history`; danach die Befehle der Teile 3 bis 5
(`wms-tracking` als letzter Übernahmebefehl) und am Ende `wms-check` (Gesamtreihenfolge `WG` 7.4). `wms-serials` braucht
`wms-orders` nicht (Zeilenverweise setzt `wms-orders` nach); beide sind wiederholbar. Am Stichtag: XS:Lager anhalten,
offene Zwischenstände abschliessen, Exporte neu ziehen, alle Befehle erneut (nur neue Zeilen). Danach in der Reihenfolge
von WR-97 (C-097, A-148; Nachführung 17.12.2026): Abweichungsliste (`wms-check`, `ListSerialStockDeviations`) mit dem
Fachbereich klären, falsche Bestände mit der Handbuchung berichtigen; dann `wms-align --dry-run --report` (Vorschau mit
Vorschlag), Auswahl der auszubuchenden Seriennummern prüfen und `wms-align --selection <json>` (oder
`--accept-proposal`); fehlende Seriennummern entstehen dabei neu, ihre Etiketten werden danach gedruckt. Die Angleichung
ändert keinen Bestand.

### 7.5 Nicht übernommen

| Was | Grund |
|---|---|
| `xst_trtWMSOrderTask` (1'641), `…MoveIn` (1) | Zwischenstände Teil 3; vor dem Stichtag abschliessen (`WG` 5) |
| `xst_trtWarehouseDetailDelete` (8'216), `xst_trtWarehouseMappingDelete` (8'217), `xst_PrintServiceQueue` (19'452), `xst_TriggerExecution` (40), `xst_SystemSettings` | Protokolle, Druckwarteschlange, Steuerung der Trigger |
| `tblProject` (226), `tblProjectDetail*` des WMS | WMS-Monatsdossiers; massgebend sind die übernommenen ERP-Dossiers der Aufträge |
| `tblOrderAddress` (13'529), `tblOrderTaskFunctionLicense` (3'645), Leistungspositionen | per Trigger im ERP, mit den ERP-Aufträgen übernommen; nur die Adressen der Etappe 1 gehen zusätzlich in die Portaldaten `wms_order_portal_data` (`wms-orders`, Nachzug W6b, A-163) |
| `tblDocument` (5'826, 1'979 MB) | per Trigger als Dokument der ERP-Etappe kopiert (`utr_ORDE_UpdDocument`); gehört zur Übernahme der Dokumentablage |
| `tblWarehouseShare` (3) | Freigaben je Lagerkunde; keine Prüfung des Scanners liest sie (Bericht zählt) |
| `tblAddress` (811), `AspNet*`, `xst_WMSContext*` | Teil 4 |
| `tblItemSerialTrackingJournal` (10'665) | übernimmt Teil 5 (`wms-tracking`); `intStatusTracking` an Seriennummer und Journal wird nicht übernommen (A-WK-13) |
| `tblCustRentAccount` (21 Köpfe ohne Positionen) | im WMS ungenutzt, kein Mietkonto des WMS (`WG` 3.1) |
| `tblCompanyDepartmentLocation` (0) | leer; Tabelle der Disposition des ERP-Schemas (W-WK-12) |
| Importtabellen (`Artikelliste*`, `CSAddress*` usw.), leere Tabellen | `WG` 2.2 |
| `tblItem.intType`, `decQtyTotal`, `decQtyAtCustomer`, `decQtyReserved` des WMS | ohne Regel bzw. abgeleitet (Bericht: Werte ≠ 0) |
| ERP-Journal vor `--from-year` | ausser Zeilen offener Mietzeilen und der letzten Zeile je Seriennummer (Q-WK-3) |

### 7.6 Prüfungen im Bericht (`wms-check` und Berichte der Befehle)

Anzahl je Tabelle gegen Export; Lagerkunden ohne Kunde; Kundenartikel mit doppelter Nummer je Lagerkunde; Fächer mit
doppeltem Platzcode (WR-32); Bestand ≠ Zahl der Seriennummern je Artikel und Fach (WR-23); Seriennummern an Lager ohne
Fach, je Lagerkunde und Zustand und getrennt nach Ursache im Original (Fachbezug leer · 0 · Bestandszeile nicht vorhanden
oder ohne Fach; WR-83, A-WK-06 e; Nachbesserung 08.12.2026); WMS-Aufträge ohne ERP-Gegenstück (`WG` 3.2 [Unbekannt]); Positionen ohne Gegenstück, die keine Kundenartikel
sind; **verdächtige ERP-Positionen** (F-WK-19): ERP-Positionen auf Etappen von WMS-Aufträgen, deren Artikel-Schlüssel
dem Schlüssel eines Kundenartikel-Positionsartikels derselben WMS-Etappe gleicht (nur Liste, keine Änderung im
Auftrag); «Paletten (Seriennummern)» am letzten übernommenen Lauftag je Lagerkunde, aus den übernommenen Seriennummern
nachgerechnet, gegen die übernommene Summe (WR-83; Nachführung 08.12.2026); Zahl der Lagerjournal-Zeilen ohne
Scanner-Vorgang (`intQueueID` **0 oder leer**: die Prozeduren der Handbuchung schreiben die Vorgabe 0,
`WSQL/procedures/usp_WARE_SaveSimpleStorage.sql:44`, `…SaveSimpleRemoval.sql:42`, `…SaveMoveItem.sql:40`; die Spalte lässt
auch NULL zu, `WSQL/tables/tblWarehouseJournal.sql:35`; Nachbesserung 08.12.2026) auf Kundenartikel mit Seriennummern je Lagerkunde und Jahr, als Mass für den Umfang
der Handbuchungen ohne Seriennummer (F-WK-31; [Abgeleitet], am Export zu bestätigen).
Neu (Abgleich 26.11.2026): Seriennummern im
Zustand 1 je Kundenartikel gegen die Zugänge im Seriennummer-Journal (Prüfung wie `xsp_WMS_ITEM_CompareItemSerialWithJournal`,
im Original ohne Aufrufer); WMS-Dokumente ohne ERP-Gegenstück (`tblDocument.intReferenceDocID = 0`), damit sie mit der
Übernahme der Dokumentablage nicht verloren gehen; WMS-Benutzer mit Buchungen im Journal, aber ohne Helios-Konto (der
Administrator legt sie nach diesem Bericht von Hand an, Q-WK-6 entschieden 08.12.2026).

---

## 8. Baupakete

### 8.0 Voraussetzungen und Vorarbeiten

- W1 bis W3 des `GP` zusammengeführt (LK, MK, LS, LU, MU, LB). Stand 08.12.2026: Die Lager-Welle W4 (KO, LN, PL, PO, NZ)
  läuft ohne WMS-Pakete; Teil 1 ist deshalb **W5** (Rückfall nach `WG` 7.1 Begründung 7; `WG` 7.6), zusammen mit TRK
  (Teil 5), OX (Teil 2) und S2 (Teil 3). Teil 1 programmiert gegen `LE` 8.3, `GP` 3.1, 3.3, `ME` 8.4 und die Signaturen von
  TRK und OX derselben Welle. Wo dieser Entwurf noch «W4» für die Welle von Teil 1 nennt, ist W5 gemeint.
- **VW-1 (Klarstellung an LB, Koordinator):** `IStockBookingService.BookAsync` ändert verfolgte Entitäten und speichert
  nicht; ohne `PositionId` und `OrderId` gibt es keinen Aufruf über `ISender` (Schritt (c) in `GP` 3.3). `LE` 8.3 sagt es
  nicht ausdrücklich; der Test `TW/Wms/Bookings/StockBookingContractTests.cs` hält es fest.
- **VW-2:** `IRentSerialNumbers` ist in `W/Application/Rental/Common/Ports/RentSerialNumbers.cs` (MK) mit `IsAvailable`
  und `CancellationToken` angelegt (Muster); sonst nennt WL die Abweichung im Bericht.
- **VW-3:** Teil 3 meldet seine Umsetzung von `IWmsTaskReleaseHook` (S3); bis dahin wirkt die leere Vorgabe.
- **VW-4:** gestrichen (Entscheid 08.12.2026, Q-WK-5 = `WG` F-14, Register C-095). Die Maske «Lager» sperrt keine Orte;
  Kundenartikel werden dort mit Seriennummern gebucht (4.12, Paket WH, Schutz WR-98).
- **VW-5 (neu 08.12.2026, festgelegt in der Nachbesserung; Koordinator mit LN aus W4, gebaut von WH in W5):** Die
  Inventur bucht Korrekturen über `IStockBookingService` (Herkunft «Inventur»,
  `W/Application/Inventory/InventoryCommands.cs:515-557`) und kennt keine Seriennummern. Bis zu dieser Vorarbeit schützt
  nichts den Bestand eines Kundenartikels mit Seriennummern vor einer Inventurkorrektur (Ausnahme in WR-23); vor W5 gibt
  es in Helios keine Kundenartikel.
  - *Regel:* Die Inventur zeigt für Kundenartikel mit Seriennummern die Differenz und verbucht sie nicht; berichtigt wird
    mit der Handbuchung (WR-97). Mengenartikel verbucht sie wie bisher. Regelname `warehouse.inventory.wms_serial_item`
    (Meldung in 4.12).
  - *Ort der Prüfung:* vorgeschalteter Schritt `BookInventoryWmsItemGuard` (WH, 8.9) vor `BookInventoryCorrections`. Er
    prüft jede Korrektur mit gesetzter «effektiver Lagermenge» (`CorrectedQuantity`); nur diese verbucht der Befehl
    (`InventoryCommands.cs:645-649`). Keine Datei von LN wird geändert. Rückfall, wenn der Koordinator den Pipeline-Schritt
    ablehnt: benannte Änderung in `BookInventoryCorrectionsHandler` (ein Parameter `IWmsItemReader`, dieselbe Prüfung nach
    `Plan` und vor der ersten Buchung, `InventoryCommands.cs:499-510`).
  - *Erwartetes Testergebnis* (`BookInventoryWmsItemGuardTests`, 8.9): eine Korrektur auf einen Kundenartikel mit
    Seriennummern → Ergebnis ohne Bewegung mit einer Meldung `warehouse.inventory.wms_serial_item` an der Stelle der
    Korrektur; Bestand, Seriennummern und Lauf unverändert (Status 2); `IStockBookingService` nie gerufen; auch die
    übrigen Korrekturen desselben Aufrufs sind nicht verbucht (alles oder nichts wie `InventoryCommands.cs:529-540`).
    Derselbe Aufruf ohne diese Zeile verbucht. Mengenartikel und Artikel des Moduls Artikel verbuchen wie bisher.
  - *An LN jetzt (W4):* `BookInventoryCorrections(Guid Id, uint ExpectedVersion, IReadOnlyList<InventoryCorrectionInput>
    Corrections)` und `InventoryCorrectionInput` bleiben öffentlich mit `ItemId` je Korrektur. Die Maske der Inventur
    zeigt die Meldungen eines Ergebnisses ohne Bewegung je Zeile (`StockBookingResult.Issues`, `LineNumber` = Stelle in
    `Corrections` ab 1), wie sie es für abgelehnte Zeilen des Buchungswegs schon muss (`InventoryCommands.cs:537-539`).
    Mehr braucht LN nicht zu ändern.
- **VW-6 (neu 08.12.2026, geändert in der Nachbesserung; Koordinator):** Maske der Rechte `WmsDeskBooking` im
  Masken-Katalog: in `MenuCatalog.cs` `PermissionPrefixes` die Zeile `["WmsDeskBooking"] = "warehouse.wms.deskbookings",`
  (nach `["Warehouse"] = "warehouse.stock",`, `MenuCatalog.cs:79`) und in `menu.json` unter `screens` ein Eintrag mit
  Schlüssel `WmsDeskBooking`, Titel «Lager: Kundenartikel buchen» und fester neuer Kennung, **ohne** Menüknoten (4.9;
  `WG` 7.5). Das Zusatzrecht `.wmsbook` an der Maske «Lager» entfällt.

### 8.1 Übersicht (alle in W5; programmieren gleichzeitig gegen die Signaturen 8.3 bis 8.9, TRK und OX)

| Nr. | Paket | Eigene Ordner und Dateien | Voraussetzung |
|---|---|---|---|
| WK | **Kern:** Domäne `Wms` (Ids, Aufzählungen, Aggregate 3.3 bis 3.12, Regeln 4.11, Repositories), `Common` (Ports 6.1 mit Ersatz, Rechte, Fehler, Einstellungen, `IWmsCounter`, `IWmsFileStore`, `IWmsItemReader`, `IWmsTaskReleaseHook`), Persistenz (Konfigurationen, Repositories, Leser), Katalog-Dekorator; benannt die LK-Spalten 3.7 | `W/Domain/Wms/**` und `W/Infrastructure/Persistence/Wms/**` **ohne** die Unterordner `Devices/`, `Portal/`, `Tracking/` (Teile 3 bis 5; Abgleich 26.11.2026), `W/Application/Wms/Common/**`, `I/Warehouse/Wms/Core/**`, `I/Warehouse/Wms/WmsIntegrationRegistration.cs` (danach gemeinsame Datei, 8.2); benannt `W/Domain/Locations/StorageLocation.cs`, `W/Infrastructure/Persistence/Stock/StorageLocationConfiguration.cs`; Tests `TW/Wms/Domain/**`, `TW/Wms/Persistence/**`, `TI/Warehouse/Wms/Core/**` | LK, MK |
| WS | **Stammdaten-Server:** Lagerkunden, Sparten, Benutzer-Auftragsgruppen, Kundenartikel, Gruppen, Kategorien, Hersteller, Bilder, Preismodell mit Preisberechnung | `W/Application/Wms/Clients/**`, `…/Items/**`, `…/Pricing/**`; `W/Infrastructure/Wms/Clients/**`, `…/Items/**`, `…/Pricing/**`; `W/Api/Wms/Clients/**`, `…/Items/**`, `…/Pricing/**`; Tests `TW/Wms/Clients/**`, `TW/Wms/Items/**`, `TW/Wms/Pricing/**` | Signaturen WK |
| WL | **Lagerorte, Seriennummern, Historie:** Platzcode, WMS-Attribute, Fachgenerator, Fächer löschen, Etiketten-Daten, Seriennummern-Abfragen, Etikettennummern, Lagerinformation, `IRentSerialNumbers`, Abweichungen und Angleichen (Nachzug W6, WN: Seriennummern an den Bestand, ohne Buchungsdienst, A-148), Nachtlauf, `WmsJobsWorker` | `W/Application/Wms/Locations/**`, `…/Serials/**`, `…/History/**`; `W/Infrastructure/Wms/Locations/**`, `…/Serials/**`, `…/History/**`; `W/Api/Wms/Locations/**`, `…/Serials/**`, `…/History/**`; Tests `TW/Wms/Locations/**`, `TW/Wms/Serials/**`, `TW/Wms/History/**` | Signaturen WK; ~~LB (Angleichen)~~ entfällt mit C-097 (die Angleichung bucht keinen Bestand, A-148) |
| WB | **Buchungsdienst:** Erfassen, Einlagern, Entsorgen, Umlagern (Ausgang, Eingang und – für die Handbuchung – in einem Schritt), Abschluss Aus-/Einlagern auf Auftrag (gemeinsamer Kern `WmsBookingEngine`), Vorgang, Beleg, offene Umlagerungen, Bestand und Reservierung je Lagerkunde | `W/Application/Wms/Bookings/**`, `W/Infrastructure/Wms/Bookings/**`, `W/Api/Wms/Bookings/**`; Tests `TW/Wms/Bookings/**`; keine Datei von LB | Signaturen WK, TRK (`IWmsTrackingJournal`); LB |
| WH | **Handbuchung der Kundenartikel (Server; neu 08.12.2026):** Befehl `BookWmsDesk`, Auswahllisten, Vorprüfung der Seriennummern und Vorschlag «aus Auftrag übernehmen» für den Reiter «Artikel-Lagerung» der Maske «Lager»; Schutz `BookStockWmsItemGuard` vor `BookStock` (WR-98) und `BookInventoryWmsItemGuard` vor `BookInventoryCorrections` (VW-5; Nachbesserung 08.12.2026). Die Oberfläche baut OA (Teil 2, folgende Welle) | `W/Application/Wms/DeskBookings/**`, `W/Infrastructure/Wms/DeskBookings/**`, `W/Api/Wms/DeskBookings/**`; Tests `TW/Wms/DeskBookings/**`; keine Datei von LB und keine von LN | Signaturen WK, WB (`IWmsBookingEngine`), WA (`IWmsDeviceOrders`, `IWmsTaskDirectory`), WS (`IWmsItemCatalog`, `IWmsClientDirectory`), WL (`IWmsSerialReader`, `IWmsLocationAdmin`); LB, LS, LN gebaut |
| WA | **Lageraufträge und Zulieferungen:** WMS-Teil des Auftrags, Sperre, Geräteliste, Anlegen/Ändern/Löschen, Abschliessen, Lieferschein-Daten und -Ablage, Schrittkosten, Abgleich; Adapter der Ports 6.1; Angebote 6.4 in Auftrag und Dossier | `W/Application/Wms/Orders/**`, `W/Infrastructure/Wms/Orders/**`, `W/Api/Wms/Orders/**`, `I/Warehouse/Wms/Orders/**`; `O/Application/Integration/Wms/**`, `O/Domain/Wms/**`, `O/Infrastructure/Persistence/Wms/**`; `P/Application/DossierIntegration/WarehouseDossierCommands.cs`; benannt `P/Domain/Dossiers/Dossier.cs` (`MarkAsWarehouseDossier`); Tests `TW/Wms/Orders/**`, `TO/Integration/Wms/**`, `TP/DossierIntegration/WarehouseDossierCommandsTests.cs`, `TI/Warehouse/Wms/Orders/**` | Signaturen WK, WB (`WmsBookingEngine` für den Abschluss), TRK (`IWmsTrackingReader`) |
| WU | **Übernahme:** elf Befehle, Exporte; Nachzug W6: `wms-align` (`IMP/WmsAlign.cs`, A-148) und die Portaldaten in `wms-orders` (`IMP/WmsOrderPortalImport.cs`, Export `wms-orders.WMS_tblOrderAddress.sql`, A-163) | `IMP/Wms*.cs` **ohne** `WmsScanner*`, `WmsBarcode*`, `WmsScanDraft*`, `WmsTracking*` (Teile 3, 5), `IMP/SerialNumberImport*.cs`; `IMP/exports/wms-{clients,items,pictures,locations,stock,serials,orders,pricing,history,history-lines,check}.*.sql`, `IMP/exports/serial-numbers.*.sql`; Tests `TW/Wms/Import/**` | Signaturen WK; LU, MU gelaufen |

Ordnerprüfung: Kein Ordner wird mit einem Paket von W1 bis W4 geteilt (`GP` 4.6), auch nicht mit TRK (`…/Wms/Tracking/**`)
und OX (`Helios.Shared`) derselben Welle (`WG` 7.2): `O/Application/Integration/Wms/` neben
`…/Warehouse/` (LZ) und `…/Rental/` (MV); `O/Domain/Wms/` neben `O/Domain/Warehouse/` (LZ); `I/Warehouse/Wms/` neben den
Unterordnern von LK, MV, LB, LD, KV; `IMP/Wms*.cs` neben `IMP/Warehouse*.cs` (LU). Die benannten Dateien von LK
(W1, abgeschlossen) ändert nur WK; Dateien von LB, LS und LN ändert kein Paket von Teil 1 (WH liegt in
`…/Wms/DeskBookings/` neben `…/Wms/Bookings/` von WB). Zuerst zusammengeführt: WK (Migration), dann WB, WA, WS, WL, WH, WU.
**Erster nutzbarer Stand:** WK + WS + WL + WB mit den Altdaten aus `wms-clients` bis `wms-serials`; **zweiter:** + WA +
WH + `wms-orders`, `wms-pricing`, `wms-history` (die Handbuchung ist ohne Oberfläche über die Route `desk-bookings`
prüfbar). Bei weniger Agenten: 4 → WK · WS+WL · WB+WA+WH · WU.

### 8.2 Gemeinsame Dateien (ändert nur der Koordinator; die Pakete nennen die Zeilen)

| Datei | Zeile | Paket |
|---|---|---|
| `W/Infrastructure/DependencyInjection.cs` | `services.AddWmsFoundation();` · `services.AddWmsMasterData();` · `services.AddWmsSerials();` (nach `AddRentalPersistence()`) · `services.AddWmsBookings();` · `services.AddWmsOrders();` · `services.AddWmsDeskBookings();` (nach `AddWarehouseBookings…` von LB und der Anmeldung der Inventur von LN; meldet auch `BookStockWmsItemGuard` und `BookInventoryWmsItemGuard` an) | WK · WS · WL · WB · WA · WH |
| Masken-Katalog (`MenuCatalog.cs` `PermissionPrefixes`; `menu.json` `screens`) | `["WmsDeskBooking"] = "warehouse.wms.deskbookings",` und der Eintrag `WmsDeskBooking` «Lager: Kundenartikel buchen» unter `screens`, ohne Menüknoten (VW-6; Nachbesserung 08.12.2026: kein Zusatzrecht an der Maske «Lager») | WH |
| `I/Warehouse/WarehouseIntegrationRegistration.cs` | am Ende von `AddHeliosWarehouseIntegration`: `services.AddWarehouseWmsIntegration(configuration);` (Datei `I/Warehouse/Wms/WmsIntegrationRegistration.cs` von WK, liest und prüft die Einstellungen, ruft `AddWmsCatalog()` (WK), `AddWmsOrderAdapters()` (WA) und `AddWarehouseWmsTrackingIntegration()` (TRK)) | WK, WA |
| `O/Infrastructure/DependencyInjection.cs` | `services.AddOrderWms();` | WA |
| Registrierung des Dossiers | Anmeldung der zwei Angebote, falls nicht über die Assembly gefunden | WA |
| Migrationen | `warehouse`: `WarehouseWms` (alle Tabellen 3.3 bis 3.12, Spalten und Index 3.7 und `wms_tracking_entries` von TRK: eine Migration je Welle, `GP` 1.2); `orders`: `OrderWarehouseRequests`; `project`: keine. Welle W6 (17.12.2026): `warehouse`: `20261217121858_WarehouseWmsDevicesPortal` (Tabellen der Teile 3 und 4, `wms_order_portal_data`, Index `(tenant_id, order_line_id)` auf `serial_number_journal`); `orders`: keine neue | Koordinator |
| `I/Warehouse/Wms/WmsIntegrationRegistration.cs` | nach dem Zusammenführen von WK gemeinsame Datei des Bereichs: die Zeilen `AddWarehouseWms…Integration()` von WA, TRK und den Teilen 2 bis 5 trägt nur der Koordinator ein | Koordinator |
| `IMP/Program.cs` | elf Einträge in `tableImports` und der Hilfe (`IMP/Program.cs:50-117`); `serial-numbers`, `wms-orders`, `wms-history` mit `args` wie `OfferImport` | WU |
| `src/Helios.Api/appsettings.json` | Abschnitt `Helios:Warehouse:Wms` (`HistoryEnabled` (Entwicklung `false`), `HistoryTime` `"23:00"`, `SyncIntervalMinutes` 15, `UnboundedOrderGroups` `["IET"]`, `OpenRelocationWarnDays` 2, `MaxPictureBytes` 10485760, `FileStore` `"Database"`, `MonthDossierName` `"Lager Monatsdossier {0} {1}"`, `JournalPalletsRelocationAtBothBins` `true` (WR-81; Code-Vorgabe `false`, `true` ab Stichtag nach C-097)); Welle W6 dazu `Desk:Reports` mit `MaxExportRows` 100000, `PageSize` 100, `ExportCommandTimeoutSeconds` 600 (Frist nur des Excel-Exports, 30 bis 3600; Nachzug W6b, KLN, A-162; IIS muss mindestens 10 min zulassen) | WK |

### 8.3 Signaturen WK (Kern; Namensraum `Helios.Modules.Warehouse.Domain.Wms…`)

```csharp
// Ids (Muster O/Domain/Orders/OrderIds.cs)
public readonly record struct WmsClientId(Guid Value) : IGuidStronglyTypedId<WmsClientId>;
// ebenso WmsClientBranchId, WmsItemId, WmsItemGroupId, WmsItemCategoryId, WmsManufacturerId, WmsItemPictureId, WmsFileId,
// SerialNumberId, WmsOrderId, WmsOrderLineId, WmsRelocationId, WmsPriceModelId, WmsPriceStepId, WmsPriceDistanceId, WmsStockHistoryRunId

public enum DataOrigin { Erp = 1, Wms = 2 }
public enum SerialKind { Serial = 1, ItemCode = 2 }
public enum SerialState { Captured = 0, InStock = 1, InStockReturned = 2, Issued = 3, Disposed = 4, Reactivated = 5, Sold = 6, InTransit = 7 }
public enum SerialMove { Captured = 0, Inbound = 1, Outbound = 2, Relocation = 3 }
public enum WmsBookingKind { Register = 1, Store = 2, Dispose = 3, RelocateOut = 4, RelocateIn = 5, IssueForOrder = 6, ReceiveForOrder = 7,
    Relocate = 8 /* Umlagern in einem Schritt, nur Handbuchung (WR-93; Nachführung 08.12.2026) */,
    AlignStock = 9 /* Angleichung der Seriennummern an den Bestand, nur AlignSerialStock; legt Seriennummern an (0 → 1) oder bucht sie aus (1, 2 → 4), bucht keinen Bestand (WR-97; C-097, A-148, Nachführung 17.12.2026) */ }
public enum WmsProcessingState { Open = 15, InProgress = 21, Completed = 25 }
public enum WmsDirection { Issue = 1, Receipt = 2 }
public enum WmsOrderSource { QuickEntry = 1, Portal = 2, Mask = 3, Migration = 9 }

public sealed record WmsClientTexts(IReadOnlyDictionary<string, WmsClientTextSet> ByLanguage);   // "de", "fr", "it", "en"
public sealed record WmsClientTextSet(string DisplayName, string DocumentHeader, string Terms, string DocumentFooter);
public sealed record WmsClientData(int Number, string Abbreviation, string Name, Guid CustomerId, Guid DepartmentId, Guid BranchId,
    Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId, Guid? OrderChecklistId, string Email,
    WmsClientTexts Texts, string OrderGroup, WmsPriceDistanceId? DefaultDistanceId, string Notes);   // Portal-Felder: Teil 4
public sealed class WmsClient : AuditableEntity<WmsClientId>
{
    /* Felder nach 3.3 */ public IReadOnlyList<WmsClientBranch> Branches { get; } public int? LegacyId { get; }
    public static WmsClient Create(WmsClientId id, WmsClientData data, int? legacyId = null);       // WR-01
    public void Update(WmsClientData data);
    public WmsClientBranch AddBranch(int number, string abbreviation, string name, string notes, int? legacyId = null);   // WR-03
    public void UpdateBranch(WmsClientBranchId id, int number, string abbreviation, string name, string notes);
    public void RemoveBranch(WmsClientBranchId id);
}
public sealed record WmsItemData(WmsClientId ClientId, string Number, string Number1, string Number2, string Number3, string Number4,
    string Name, string Description, string? TranslationsJson, WmsItemGroupId? GroupId, WmsItemCategoryId? CategoryId,
    WmsManufacturerId? ManufacturerId, int UnitNumber, decimal Price, decimal Volume, decimal Weight, decimal Length, decimal Width,
    decimal Height, decimal MinQuantity, decimal MaxQuantity, decimal QuantityInBox, decimal QuantityOnPallet, string Color,
    string Material, string Owner, bool IsFifo, bool IsLot, bool HasAssetNumber, bool HasSerialNumbers, bool IsWarehouseBox, bool IsActive);
public sealed class WmsItem : AuditableEntity<WmsItemId>
{
    public static WmsItem Create(WmsItemId id, WmsItemData data, int? legacyId = null);             // WR-10, WR-12
    public void Update(WmsItemData data, bool hasSerialsOrStock);                                   // WR-13
}
// WmsItemGroup, WmsItemCategory, WmsManufacturer, WmsItemPicture, WmsFile: Create/Update nach 3.4, 3.5
public sealed class SerialNumber : AuditableEntity<SerialNumberId>
{
    public DataOrigin Origin { get; } public SerialKind Kind { get; } public string Number { get; } public Guid ItemId { get; }
    public WmsClientId? ClientId { get; } public SerialState State { get; } public StorageLocationId? LocationId { get; }
    public Guid? OrderLineId { get; } public Guid? OrderPositionId { get; } public bool IsPrinted { get; }   // kein Tracking-Stand (Teil 5)
    public int? LegacyId { get; }
    public static SerialNumber Register(SerialNumberId id, DataOrigin origin, SerialKind kind, string number, Guid itemId, WmsClientId? clientId);
    public static SerialNumber Import(SerialNumberId id, SerialImportData data);
    public SerialJournalEntry Apply(SerialTransition transition, DateTimeOffset at, string byName);  // WR-21, WR-22, WR-26; wirft bei unzulässigem Übergang
    public void MarkPrinted();                                                                      // Druckkennzeichen (Teil 2 WR-M60)
}
public sealed record SerialTransition(WmsBookingKind Kind, SerialState NewState, StorageLocationId? LocationId, decimal Quantity,
    Guid? BookingId, Guid? OrderLineId, Guid? OrderPositionId, Guid? RentAccountLineId, Guid? CustomerId, string AssetNumber,
    string Remarks);
public sealed class SerialJournalEntry : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp { /* Felder 3.6 */ }
// WmsTrackingEntry: gehört Teil 5 (TRK, wms-tracking-entwurf.md 8.2); Teil 1 schreibt nur über IWmsTrackingJournal (Abgleich 26.11.2026)
public sealed class WmsBooking : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{ public Guid BookingId { get; } public WmsBookingKind Kind { get; } public string ResultJson { get; }
  public static WmsBooking Record(Guid id, Guid bookingId, WmsBookingKind kind, WmsClientId? clientId, Guid? taskId, Guid? userId,
      int origin, DateTimeOffset at, int lineCount, string resultJson); }
public sealed class WmsRelocation : AuditableEntity<WmsRelocationId>
{ public static WmsRelocation Start(WmsRelocationId id, Guid outBookingId, Guid itemId, SerialNumberId? serialId, decimal quantity,
      StorageLocationId from, DateTimeOffset at, Guid? userId);
  public decimal Close(decimal quantity, Guid inBookingId, DateTimeOffset at); }                  // WR-46; liefert die verbrauchte Menge
public sealed class WmsOrder : AuditableEntity<WmsOrderId>
{
    public Guid OrderId { get; } public WmsClientId ClientId { get; } public WmsClientBranchId? ClientBranchId { get; } public WmsOrderSource Source { get; }
    public Guid? RequestId { get; } public IReadOnlyList<WmsTask> Tasks { get; } public IReadOnlyList<WmsOrderLine> Lines { get; } public int? LegacyId { get; }
    public static WmsOrder Create(WmsOrderId id, Guid orderId, WmsClientId clientId, WmsClientBranchId? branchId, WmsOrderSource source, Guid? requestId,
        Guid? portalAccountId = null, int? legacyOrderUserId = null, int? legacyId = null);
    public WmsTask AddTask(Guid taskId, int? legacyId = null);
    public WmsOrderLine AddLine(Guid taskId, WmsLineInput input, bool isAdditional = false, int? legacyId = null);   // WR-50
    public void UpdateLine(WmsOrderLineId id, WmsLineInput input);  public void RemoveLine(WmsOrderLineId id);    // nur Stand 15, ohne Lieferung
    public void Lock(Guid taskId, Guid userId, WmsDirection direction, DateTimeOffset at, bool isAdministrator);   // WR-51
    public void Release(Guid taskId, Guid userId, WmsDirection direction, bool isAdministrator);
    public void RecordDelivery(WmsOrderLineId lineId, decimal quantity);
    public void CompleteDirection(Guid taskId, WmsDirection direction);                            // alle Zeilen der Richtung → 25, Sperre frei
    public void CloseTask(Guid taskId, DateTimeOffset at);                                          // WR-59
    public void MarkTaskStatusSync(Guid taskId, SyncState state, string? note = null);              // WR-61
}
public sealed record WmsLineInput(WmsItemId ItemId, decimal Quantity, int LineTypeNumber, string Room, decimal UnitPrice, decimal? Duration);
// WmsPriceModel (mit Steps, StepGroups, Prices), WmsPriceDistance, WmsStockHistoryRun (mit Lines), WmsUserSetting, WmsLegacyKey, WmsLineType, WmsTaskDocument: nach 3.9 bis 3.12

// Repositories (je Aggregat Get, Find…, Add, Update; Leser geblättert): IWmsClientRepository, IWmsItemRepository (FindByNumberAsync(clientId, number)),
// ISerialNumberRepository (FindByNumbersAsync(origin, numbers), ListAtLocationsAsync, ListByRentLinesAsync), IWmsBookingRepository (FindAsync(bookingId)),
// IWmsRelocationRepository (ListOpenAsync(itemId)), IWmsOrderRepository (GetByOrderAsync, GetByTaskAsync, ListLockedByAsync),
// IWmsPriceModelRepository, IWmsHistoryRepository, IWmsUserSettingRepository, IWmsLegacyKeyStore.

// Rules/ (rein) – Signaturen 4.11.
```

`W/Application/Wms/Common/` (WK): `WmsPermissions` (4.9), `WmsErrors` (Regelnamen `wms.<teil>.<regel>`), `WmsSettings`
(8.2; mit `bool JournalPalletsRelocationAtBothBins`, Code-Vorgabe `false`, `appsettings.json` `true` ab Stichtag nach C-097, WR-81), `IWmsCounter` (`Task<IReadOnlyList<string>> ReserveSerialLabelsAsync(int clientNumber, int count, CancellationToken)`,
Umsetzung über `WarehouseCounterStore`), `IWmsFileStore` (`Task<WmsFileId> PutAsync(byte[] content, string contentType,
CancellationToken)`, `Task<(byte[] Content, string ContentType)?> GetAsync(WmsFileId id, CancellationToken)`),
`IWmsItemReader` (`Task<IReadOnlyList<WmsItemSummary>> GetManyAsync(IReadOnlyCollection<Guid> ids, string language,
CancellationToken)`; `WmsItemSummary` trägt mindestens `ItemId`, `ClientId`, `Number`, `Name` und `HasSerialNumbers` – die
Schritte von WH lesen daran «Kundenartikel» und «mit Seriennummern», 8.9), `IWmsTaskReleaseHook` (6.3), `IWmsLocationReader` (`Task<IReadOnlyList<WmsBinRef>>
ResolveCodesAsync(IReadOnlyCollection<string> codes, CancellationToken)` mit `WmsBinRef(string Code, StorageLocationId?
LocationId, string? Rule)`). Registrierung `AddWmsFoundation()` mit den Ersatz-Umsetzungen der drei Ports
(`TryAddScoped<IWmsOrderGateway, UnavailableWmsOrderGateway>()` usw.) und `TryAddScoped<IWmsTaskReleaseHook,
NoWmsTaskReleaseHook>()`.

### 8.4 Signaturen WS (Routen `api/v1/warehouse/wms/`)

| Name und Signatur | Recht | Route |
|---|---|---|
| `SearchWmsClients(string? Search, bool IncludeDeleted, int Page, int PageSize) : IQuery<PagedResult<WmsClientRowDto>>` · `GetWmsClient(Guid Id) : IQuery<WmsClientDto>` | `wms.clients.view` | `GET clients`, `GET clients/{id}` |
| `SaveWmsClient(Guid? Id, uint? ExpectedVersion, WmsClientInput Input) : ICommand<Guid>` · `DeleteWmsClient(Guid Id, uint ExpectedVersion)` · `SaveWmsClientBranch(Guid ClientId, Guid? BranchId, int Number, string Abbreviation, string Name, string Notes)` · `DeleteWmsClientBranch(Guid ClientId, Guid BranchId)` | `wms.clients.edit/.delete` | `POST/PUT/DELETE clients…`, `…/branches` |
| `SetWmsUserOrderGroup(Guid UserId, string OrderGroup) : ICommand` · `ListWmsUserSettings : IQuery<IReadOnlyList<WmsUserSettingDto>>` (Abgleich: Reiter «Scanner-Benutzer» von Teil 3) | `warehouse.wms.scannersetup.view/.edit` (4.9) | `GET users/order-groups`, `PUT users/{id}/order-group` |
| `SearchWmsItems(Guid ClientId, string? Search, Guid? GroupId, Guid? CategoryId, string? SerialNumber, bool OnlyActive, int Page, int PageSize) : IQuery<PagedResult<WmsItemRowDto>>` (mit Bestand und Reservierung, WR-62) · `GetWmsItem(Guid Id)` | `wms.items.view` | `GET items`, `GET items/{id}` |
| `SaveWmsItem(Guid? Id, uint? ExpectedVersion, WmsItemInput Input) : ICommand<Guid>` · `DeleteWmsItem(Guid Id, uint ExpectedVersion)` | `wms.items.edit/.delete` | `POST/PUT/DELETE items…` |
| `SaveWmsItemGroup`, `DeleteWmsItemGroup`, `SaveWmsItemCategory`, `DeleteWmsItemCategory`, `SaveWmsManufacturer`, `DeleteWmsManufacturer`; Listen `ListWmsItemGroups(Guid ClientId)` usw. | `wms.items.*` | `clients/{id}/groups`, `…/categories`, `…/manufacturers` |
| `UploadWmsItemPicture(Guid ItemId, string FileName, string ContentType, string Description, byte[] Content) : ICommand<Guid>` · `GetWmsItemPictureContent(Guid PictureId) : IQuery<WmsFileDto>` · `DeleteWmsItemPicture(Guid PictureId)` | `wms.items.edit` / `.view` | `items/{id}/pictures…` |
| `GetWmsPriceModel(Guid ClientId) : IQuery<WmsPriceModelDto>` · `SaveWmsPriceModel(Guid ClientId, uint? ExpectedVersion, WmsPriceModelInput Input) : ICommand<Guid>` · `CalculateWmsPrices(Guid ClientId, int LineTypeNumber, IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<WmsItemPriceDto>>` (WR-71; auch Teil 4) | `wms.pricing.view/.edit`; Berechnung Anmeldung | `GET/PUT pricing/{clientId}`, `POST pricing/{clientId}/prices` |

### 8.5 Signaturen WL

| Name und Signatur | Recht | Route |
|---|---|---|
| `ResolveLocationCode(string Code) : IQuery<WmsBinRefDto>` · `SetLocationWmsAttributes(Guid LocationId, uint ExpectedVersion, string Abbreviation, decimal? BinLengthCm, decimal? BinWidthCm, decimal? BinHeightCm, int? PalletCapacity, bool IsWmsWarehouse) : ICommand` | Anmeldung / `wms.locations.edit` | `GET locations/resolve?code=`, `PUT locations/{id}/wms` |
| `GenerateRackBins(Guid RackId, RackBinPlanInput Plan, bool DryRun) : ICommand<RackBinResultDto>` · `DeleteRackBins(Guid RackId, bool DryRun) : ICommand<RackBinResultDto>` (WR-34, WR-35; `DryRun` = Vorschau «n neu, m übersprungen» bzw. «n leer, m mit Inhalt» für Teil 2, speichert nichts) | `wms.locations.edit` | `POST locations/{id}/bins`, `DELETE locations/{id}/bins` |
| `ListLocationLabels(Guid LocationId) : IQuery<IReadOnlyList<LocationLabelDto>>` (Platzcode, Name, Ebene) | `wms.items.view` | `GET locations/{id}/labels` |
| `SearchSerialNumbers(SerialSearch Criteria, int Page, int PageSize)` · `GetSerialNumber(Guid Id)` (mit Journal und Tracking) · `GetSerialLocationInfo(string Number)` · `GetBinContent(Guid LocationId)` (Artikel und Seriennummern im Zustand 1, 2) | `wms.items.view` | `GET serials…`, `GET locations/{id}/content` |
| `ReserveSerialLabelNumbers(Guid ClientId, int Count) : ICommand<IReadOnlyList<string>>` · `MarkSerialsPrinted(IReadOnlyList<Guid> SerialIds) : ICommand<int>` · `ListSerialLabelData(IReadOnlyList<Guid> SerialIds)` · `GetWmsItemInfoSheet(Guid ItemId)`; ~~`ListItemNumberLabelData`~~ (Route `item-labels/data`) entfällt mit dem Artikelnummer-Etikett (C-097, OD; Nachzug W6, A-157) | `wms.items.edit` / `.view` | `POST serials/labels`, `POST serials/printed`, `POST serials/labels/data`, `GET serials/items/{itemId}/info-sheet` |
| `ListSerialStockDeviations(Guid? ClientId) : IQuery<IReadOnlyList<SerialStockDeviationDto>>` · `PreviewSerialStockAlignment(Guid? ClientId) : IQuery<SerialAlignPreviewDto>` (bucht nichts; je Kundenartikel und Fach `SerialAlignCellDto` mit `Action` (`SerialAlignAction` None, Create, Remove), `Count`, Seriennummern mit letzter Bewegung und Vorschlag – älteste letzte Bewegung zuerst –, Hinweis `Rule`/`Note`; `Remaining`) · `AlignSerialStock(Guid? ClientId, Guid BookingId, IReadOnlyList<SerialAlignCellInput> Cells) : ICommand<SerialAlignResult>` mit `SerialAlignCellInput(Guid ItemId, Guid LocationId, decimal ExpectedStock, int ExpectedSerialCount, IReadOnlyList<Guid> SerialNumberIds)` und `SerialAlignResult(Guid BookingId, bool Applied, bool WasRepeated, Created, Removed, Issues)`. Richtet die Seriennummern nach dem Bestand (C-097, A-148): fehlende aus dem Nummernkreis (WR-25) mit Zustand 0 → 1 und Bemerkung «Angleichung an Bestand», überzählige genau die gewählten nach Zustand 4; kein Bestand, keine Bewegung, kein `IStockBookingService`; Vorgang der Art `AlignStock` mit Herkunft 1 ohne `StockBookingId`; alles oder nichts unter `IWmsSerialAlignGuard` (Transaktion mit `pg_advisory_xact_lock` je Mandant); Stand seit der Vorschau geändert → `wms.align.changed`, Auswahl falsch → `wms.align.selection`; höchstens 2'000 Abweichungen und 10'000 Seriennummern je Aufruf (`WmsAlignLimits`), darüber `wms.align.more_remaining`; Wiederholung über `BookingId` (WR-40); WR-97. ~~zwei Durchgänge über den Buchungsdienst~~ entfällt (Nachbesserung 08.12.2026 überholt) | `wms.admin` (nur `system.administrator`) | `GET serials/deviations`, `GET serials/align/preview`, `POST serials/align` |
| `RunWmsStockHistory(DateOnly Date) : ICommand<int>` (WR-80, WR-82) · `ListWmsStockHistory(Guid ClientId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<WmsHistoryRunDto>>` mit `WmsHistoryRunDto(DateOnly RunDate, decimal SerialPallets, decimal TotalQuantity, int? LocationCount)` · `GetWmsPalletCounts(Guid ClientId, DateOnly? JournalDate) : IQuery<WmsPalletCountsDto>` mit `WmsPalletCountsDto(int SerialPalletsNow, decimal SerialQuantityNow, int? JournalPallets)` (WR-80 auf den heutigen Stand, WR-81 zum Datum; Nachführung 08.12.2026) | `wms.admin` / `wms.items.view` | `POST history/run`, `GET history`, `GET history/pallets` |
| `WmsRentSerialNumbers : IRentSerialNumbers` (6.3) · `WmsJobsWorker` (Hosted Service: Nachtlauf `HistoryTime`, alle `SyncIntervalMinutes` `SyncWmsTaskStatuses` über `ISender`; Muster `…Quotation.Infrastructure/OfferMailing/OfferFollowUpWorker.cs`) | – | – |

**Pflichttests `AlignSerialStock`** (Nachführung 17.12.2026, C-097, A-148; die Fassung vom 08.12.2026 mit echtem
`StockBookingService`, Herkunft 1 in zwei Durchgängen und Teilen von 200 Zeilen entfällt). `TW/Wms/Serials/AlignSerialStockTests`:
Vorschau bucht nichts und schlägt je Fach vor (älteste letzte Bewegung zuerst); fehlende Seriennummern entstehen aus dem
Nummernkreis an Lager mit Bemerkung, ohne Lagerbewegung, eine belegte Nummer wird übersprungen; überzählige: genau die
gewählten nach Zustand 4; Bestand oder gewählte Seriennummer seit der Vorschau geändert → abgelehnt, nichts gebucht;
Auswahl passt nicht zur Vorschau → abgelehnt; negativer Bestand zählt als 0 mit Hinweis; Bestand keine ganze Zahl, kein
Fach, zu gross → Hinweis, keine Handlung; Mengenartikel erscheinen nie; höchstens 2'000 Abweichungen (Warnung) und
10'000 Seriennummern je Aufruf; dieselbe `BookingId` liefert das gespeicherte Ergebnis (WR-40); Vorgang Art 9,
Herkunft 1, ohne Bewegungen, nennt jede Seriennummer; ohne Administrator abgelehnt; Ausführung nur unter der Sperre, ein
zweiter Aufruf legt nichts doppelt an. Dazu `TW/Wms/Serials/WmsSerialAlignReaderTests` (Leser) und
`TW/Wms/Import/WmsAlignTests` (Werkzeug `wms-align`).

### 8.6 Signaturen WB

```csharp
// W/Application/Wms/Bookings/WmsBookingContracts.cs
// Nachführung 08.12.2026 (Handbuchung, 4.12): zwei angehängte Parameter mit Vorgabe; Aufrufe von Teil 3 bleiben unverändert.
public sealed record WmsBookingLineInput(int LineNumber, string? SerialNumber, Guid? ItemId, string? ItemCode, decimal Quantity,
    string? SourceLocationCode, Guid? SourceLocationId, string? TargetLocationCode, Guid? TargetLocationId, string? AssetNumber,
    string? Description = null);          // gesetzt: Text der Bewegung und Remarks des Seriennummer-Journals (WR-45, WR-96)
    // LineNumber muss nicht eindeutig sein: Die Handbuchung gibt allen Seriennummern einer Maskenzeile deren Nummer;
    // Meldungen tragen LineNumber und nennen die Seriennummer im Text. Mit SerialNumber UND ItemId muss die Nummer zum Artikel gehören
    // (wms.serial.wrong_item); mit SerialNumber UND SourceLocationId muss sie dort liegen (wms.serial.not_at_source, WR-43).
public sealed record WmsBookingInput(Guid BookingId, Guid ClientId, IReadOnlyList<WmsBookingLineInput> Lines, int Origin /* 1 Maske, 2 Gerät */,
    bool RegisterMissingSerials = false); // nur Store: unbekannte Nummern (mit ItemId) im selben Vorgang erfassen und einlagern (WR-47, WR-93)
public sealed record WmsBookingIssue(int LineNumber, string Rule, string Message, bool IsWarning);
public sealed record WmsBookingResult(Guid BookingId, bool Applied, bool WasRepeated, int SerialCount, decimal Quantity,
    IReadOnlyList<WmsBookingIssue> Issues, IReadOnlyList<Guid> MovementIds);
public sealed record RegisterSerialNumbers(Guid BookingId, Guid ClientId, Guid ItemId, IReadOnlyList<string> Numbers) : ICommand<WmsBookingResult>;   // WR-47
public sealed record StoreWms(WmsBookingInput Input) : ICommand<WmsBookingResult>;
public sealed record DisposeWms(WmsBookingInput Input) : ICommand<WmsBookingResult>;
public sealed record RelocateOut(WmsBookingInput Input) : ICommand<WmsBookingResult>;
public sealed record RelocateIn(WmsBookingInput Input) : ICommand<WmsBookingResult>;
public sealed record GetWmsBooking(Guid BookingId) : IQuery<WmsBookingDto>;
public sealed record ListOpenRelocations(Guid? ClientId, int? OlderThanDays, int Page, int PageSize) : IQuery<PagedResult<WmsRelocationRowDto>>;
public sealed record ListWmsStock(Guid ClientId, Guid? ItemId, Guid? LocationId, int Page, int PageSize) : IQuery<PagedResult<WmsStockRowDto>>;
public sealed record ListReservedItems(Guid ClientId) : IQuery<IReadOnlyList<WmsReservedItemDto>>;

// W/Application/Wms/Bookings/WmsBookingEngine.cs – gemeinsamer Kern, auch von WA (Abschluss auf Auftrag) benutzt
public sealed record WmsOrderBookingContext(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, WmsDirection Direction,
    bool AllowOverbooking, bool AllowAdditionalItems);
public interface IWmsBookingEngine
{
    /// Prüft, verdichtet, ruft IStockBookingService.BookAsync, ändert Seriennummern, Journal, Tracking, Umlagerungen und (mit Auftrag)
    /// die Zeilen; schreibt wms_bookings; speichert NICHT (der Befehl speichert einmal, WR-40).
    /// Ablehnung (Nachbesserung 08.12.2026): Die Engine prüft alle Zeilen und ruft IStockBookingService, BEVOR sie eine eigene Entität
    /// ändert. Bei Applied = false hinterlässt sie deshalb keine verfolgte Änderung und keine Zeile in wms_bookings. Ein Aufrufer, der
    /// vorher selbst etwas geändert hat (WH: AcceptAsync), verwirft es mit IStockBookingSession.DiscardUnsavedChanges(), bevor er
    /// antwortet – die Antwort ist ein gelungenes Result, UnitOfWorkBehavior speichert sonst (Ablauf 5, Schritt 5d).
    Task<Result<WmsBookingResult>> BookAsync(WmsBookingKind kind, WmsBookingInput input, WmsOrderBookingContext? order, Guid? userId, CancellationToken cancellationToken);
    Task<WmsBookingResult?> FindAsync(Guid bookingId, CancellationToken cancellationToken);   // gespeichertes Ergebnis (Teil 3 WR-S27; Abgleich 26.11.2026)
    // Art Relocate (Nachführung 08.12.2026): je Zeile Quelle UND Ziel; Seriennummer 1, 2 → 1 am Ziel, eine Journalzeile «Umlagerung»;
    // an IStockBookingService eine Zeile je Artikel und Fachpaar mit BookingMode.Move; keine Zeile in wms_relocations.
}
```

Routen (Abgleich 26.11.2026): nur `GET bookings/{bookingId}`, `GET relocations`, `GET stock`, `GET stock/reserved` (Recht
`wms.items.view`); gebucht wird über `IWmsBookingEngine` aus Teil 3 (6.6) und aus der Handbuchung der Maske «Lager» (WH,
8.9, mit eigener Route); WB selbst hat keine Buchungsrouten. Registrierung `AddWmsBookings()`.

### 8.7 Signaturen WA

| Name und Signatur | Recht | Route |
|---|---|---|
| `CreateWmsOrder(Guid RequestId, Guid ClientId, Guid? ClientBranchId, Guid? DossierId, Guid? ChecklistId, WmsOrderInput Order, IReadOnlyList<WmsLineInputDto> Lines, WmsOrderSource Source) : ICommand<WmsOrderCreatedDto>` (WR-55, WR-56) | `wms.orders.edit` | `POST orders` |
| `UpdateWmsOrder(Guid OrderId, WmsOrderInput Order, WmsOrderSource Source) : ICommand` · `DeleteWmsOrder(Guid OrderId) : ICommand` (WR-57, WR-58) | `wms.orders.edit/.delete` | `PUT orders/{id}`, `DELETE orders/{id}` |
| `GetWmsTask(Guid TaskId) : IQuery<WmsTaskDto>` (Kopf über Port, Lagerkunde, Zeilen, Sperre, Seriennummern je Zeile) · `SaveWmsOrderLines(Guid TaskId, IReadOnlyList<WmsLineChangeDto> Changes) : ICommand` (WR-50) | `wms.orders.view/.edit` | `GET tasks/{id}`, `PUT tasks/{id}/lines` |
| `ListDeviceTasks(WmsDirection Direction) : IQuery<IReadOnlyList<WmsDeviceTaskDto>>` (WR-52) · `AcceptWmsTask(Guid TaskId, WmsDirection Direction)` · `ReleaseWmsTask(Guid TaskId, WmsDirection Direction)` (WR-51) | `wms.bookings.edit` | keine Route (Abgleich: Teil 3 über `IWmsDeviceOrders`, 6.6) |
| `CompleteTaskIssue(Guid TaskId, WmsBookingInput Input, bool AllowOverbooking, bool AllowAdditionalItems) : ICommand<WmsBookingResult>` · `CompleteTaskReceipt(…)` (WR-53, WR-54; Kern `IWmsBookingEngine`, danach WR-61) | `wms.bookings.edit` | keine Route (Teil 3, 6.6) |
| `CloseWmsTask(Guid TaskId, bool DryRun) : ICommand<int>` (WR-59; `DryRun` liefert nur die Anzahl, Teil 2 WR-M74) | `warehouse.stock.wmsclosetask` (4.9) | `POST tasks/{id}/close` |
| `GetDeliveryNoteData(Guid TaskId) : IQuery<WmsDeliveryNoteDto>` · `ArchiveDeliveryNote(Guid TaskId, string FileName, byte[] Content) : ICommand<Guid>` (WR-60) | `wms.orders.view/.edit` | `GET tasks/{id}/delivery-note`, `POST tasks/{id}/delivery-note` |
| `ListStepCosts(Guid ClientId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<WmsStepCostRowDto>>` (WR-72; höchstens 366 Tage) | `wms.pricing.view` | `GET step-costs` |
| `SyncWmsTaskStatuses(int Take = 200) : ICommand<int>` (WR-61) | Administrator | `POST tasks/sync` |
| Adapter `WmsOrderGatewayAdapter`, `WmsDossierGatewayAdapter` (`I/Warehouse/Wms/Orders/`), Angebote 6.4 mit `IOrderWmsStore` (`O/Application/Integration/Wms/OrderWmsStore.cs`, Umsetzung `O/Infrastructure/Persistence/Wms/`), `AddOrderWms()`; Angebot und Methode im Dossier 6.4 | – | – |

### 8.8 Signaturen WU (Übernahme)

```
Helios.LegacyImport wms-clients    --dir <export-ordner> --tenant <guid> [--department-number <nr, Vorgabe 301>] [--branch-number <nr, Vorgabe 3>] [--settings <json>] [--report [<json>]] [--dry-run]
Helios.LegacyImport wms-items      --dir … --tenant …   (Gruppen, Kategorien, Hersteller, Kundenartikel, Zuordnung der übrigen Artikel)
Helios.LegacyImport wms-pictures   --dir … --tenant …   (gestreamt; je 100 Bilder eine Speicherung)
Helios.LegacyImport wms-locations  --dir … --tenant … --department-number <nr>
Helios.LegacyImport wms-stock      --dir … --tenant …   (Bestände und Lagerjournal)
Helios.LegacyImport serial-numbers --dir … --tenant … [--from-year <jahr, Vorgabe 2020>]   (ERP)
Helios.LegacyImport wms-serials    --dir … --tenant …   (Seriennummern, Journal, Zähler; das Tracking-Journal übernimmt Teil 5)
Helios.LegacyImport wms-orders     --dir … --tenant … [--create-missing]   (mit den Portaldaten aus WMS_tblOrderAddress.json, Nachzug W6b, A-163)
Helios.LegacyImport wms-pricing    --dir … --tenant …
Helios.LegacyImport wms-history    --dir … --tenant … [--with-lines]
Helios.LegacyImport wms-check      --dir … --tenant …   (schreibt nichts)
Helios.LegacyImport wms-align      --dir … --tenant … [--client <guid>] [--selection <json>] [--accept-proposal] [--report [<json>]] [--dry-run]
                                    (Nachzug W6, WN, A-148: Vorschau mit Vorschlag, dann Angleichung der gewählten Zellen; 7.4)
```

Klassen je Befehl mit `Command` und `RunAsync` (Muster `IMP/Program.cs:50-117`); gemeinsame Hilfen in
`IMP/WmsImportSupport.cs` (Quell-Prüfung `strSourceDb`, UUID v5, `wms_legacy_keys`, Benutzer- und Ortszuordnung).
Zähler `wms-serial-label:<Nr>` über `WarehouseCounter` (`GP` G-W23): grösster Wert aus `xst_AutoId` und höchster
übernommener Etikettennummer des Lagerkunden.

### 8.9 Signaturen WH (Handbuchung der Kundenartikel; Nachführung 08.12.2026)

```csharp
// W/Application/Wms/DeskBookings/WmsDeskBookingContracts.cs – Namensraum Helios.Modules.Warehouse.Application.Wms.DeskBookings
public sealed record WmsDeskLineInput(int LineNumber, Guid ItemId, decimal Quantity, IReadOnlyList<string>? SerialNumbers,
    Guid? SourceLocationId, Guid? TargetLocationId, string Description);
public sealed record BookWmsDesk(Guid BookingId, Guid ClientId, BookingMode Mode /* LB: Store 1, Remove 2, Move 3 */, Guid? TaskId,
    bool RegisterNewSerials, IReadOnlyList<WmsDeskLineInput> Lines) : ICommand<WmsBookingResult>;          // WR-90 bis WR-96
public sealed class BookWmsDeskValidator : AbstractValidator<BookWmsDesk>;   // Form: BookingId, Mode, 1 bis 200 Zeilen, Zeilennummern eindeutig > 0,
                                                                              // höchstens 2'000 Seriennummern, Beschreibung ≤ 1'000 Zeichen
public sealed record WmsDeskLocationFacts(Guid LocationId, string Code, bool IsBin, bool IsStored, bool IsDeleted, bool IsInWmsWarehouse, bool IsInScope);
public sealed record WmsDeskLineFacts(int LineNumber, BookingMode Mode, bool ItemKnown, bool ItemActive, bool HasSerialNumbers, decimal Quantity,
    IReadOnlyList<string> SerialNumbers, WmsDeskLocationFacts? Source, WmsDeskLocationFacts? Target, string Description,
    int? DuplicateOfLine, bool HasTask);                                                                   // für WmsDeskLineRules (4.11)

// Abfragen der Maske (lesen ohne Verfolgung; Lagerkunde und Fächer nur im Sichtbereich). Grenzen (Nachbesserung 08.12.2026), geprüft in
// den Validatoren der Abfragen, Verstoss = 400 wie bei LN (InventoryLimits.MaxPageSize):
public static class WmsDeskLimits { public const int MaxPageSize = 200, MaxTake = 200, MaxSerials = 2_000, MaxTaskLines = 200; }
public sealed record ListWmsDeskClients() : IQuery<IReadOnlyList<WmsDeskClientDto>>;      // aktive, nicht gelöschte Lagerkunden im Sichtbereich, nach Nummer
public sealed record WmsDeskClientDto(Guid ClientId, int Number, string Abbreviation, string Name);
public sealed record ListWmsDeskItems(Guid ClientId, string? Search, Guid? GroupId, int Page = 1, int PageSize = 50) : IQuery<PagedResult<WmsDeskItemDto>>;
                                                                                          // Page ≥ 1, PageSize 1 bis MaxPageSize
public sealed record GetWmsDeskItem(Guid ItemId) : IQuery<WmsDeskItemDto?>;              // null = kein Kundenartikel (gezogener Bestandsknoten)
public sealed record WmsDeskItemDto(Guid ItemId, Guid ClientId, string Number, string Name, Guid? GroupId, string GroupName,
    bool HasSerialNumbers, bool HasAssetNumber, decimal Stock, decimal Reserved);
public sealed record ListWmsDeskSources(Guid ItemId, string? Search = null, int Take = 200) : IQuery<IReadOnlyList<WmsDeskSourceDto>>;
                                                    // Fächer mit Bestand des Kundenartikels, nach Platzcode; Suche über Platzcode; Take 1 bis MaxTake
public sealed record WmsDeskSourceDto(Guid LocationId, string Code, string Path, decimal Quantity, int SerialCount);
public sealed record ListWmsDeskTargets(string? Search, int Take = 100) : IQuery<IReadOnlyList<WmsDeskTargetDto>>;   // Zielfächer nach WR-94, nach Platzcode; Take 1 bis MaxTake
public sealed record WmsDeskTargetDto(Guid LocationId, string Code, string Path);
public sealed record ListWmsDeskSerials(Guid ItemId, Guid LocationId) : IQuery<IReadOnlyList<WmsDeskSerialDto>>;   // an Lager (1, 2) im Fach, nach Nummer, ≤ 2'000
public sealed record WmsDeskSerialDto(Guid SerialId, string Number, SerialState State, string StateText);
public sealed record CheckWmsDeskSerials(Guid ClientId, Guid ItemId, BookingMode Mode, Guid? SourceLocationId, bool ForTask, bool RegisterNewSerials,
    IReadOnlyList<string> Numbers) : IQuery<IReadOnlyList<WmsDeskSerialCheckDto>>;                         // Vorprüfung im Dialog, ändert nichts;
                                                    // 1 bis MaxSerials Nummern, je höchstens 200 Zeichen; mehr → 400 mit wms.desk.too_many_serials
public sealed record WmsDeskSerialCheckDto(string Number, bool IsKnown, SerialState? State, string? LocationCode, string? Rule, string? Message, bool IsWarning);
public sealed record ListWmsDeskTasks(Guid ClientId, WmsDirection Direction, string? Search, int Page = 1, int PageSize = 50) : IQuery<PagedResult<WmsDeskTaskDto>>;
                                                                                          // Page ≥ 1, PageSize 1 bis MaxPageSize
public sealed record WmsDeskTaskDto(Guid TaskId, long? DossierNumber, int OrderNumber, int TaskNumber, DateOnly DateFrom, string CustomerName,
    int OpenLineCount, string? LockedByName);
public sealed record ProposeWmsDeskLines(Guid TaskId, WmsDirection Direction) : IQuery<IReadOnlyList<WmsDeskLineProposalDto>>;
                                                    // höchstens MaxTaskLines offene Zeilen; hat die Etappe mehr → wms.desk.task_too_large (WR-93)
public sealed record WmsDeskLineProposalDto(Guid LineId, Guid ItemId, string ItemNumber, string ItemName, bool HasSerialNumbers, decimal OpenQuantity,
    Guid? SourceLocationId, string? SourceCode);                                                           // Quelle nur, wenn genau ein Fach Bestand hat

// W/Application/Wms/DeskBookings/BookStockWmsItemGuard.cs – WR-98; vorgeschalteter Schritt, keine Datei von LB geändert
public sealed class BookStockWmsItemGuard(IWmsItemReader wmsItems, ICurrentUser currentUser)
    : IPipelineBehavior<BookStock, Result<StockBookingResult>>;
    // ohne warehouse.stock.edit oder ohne Kundenartikel in den Zeilen: next(); sonst Result.Ok(new StockBookingResult(BookingId, 0,
    // Issues je betroffene Zeile mit warehouse.booking.wms_item, [], true, [])) – nichts gebucht. OrderSynced = true wie jede
    // Ablehnung von LB (StockBookingService.cs:167-168): es gibt nichts nachzumelden (Nachbesserung 08.12.2026).
// W/Application/Wms/DeskBookings/BookInventoryWmsItemGuard.cs – VW-5 (8.0), WR-23; vorgeschalteter Schritt, keine Datei von LN geändert
public sealed class BookInventoryWmsItemGuard(IWmsItemReader wmsItems)
    : IPipelineBehavior<BookInventoryCorrections, Result<StockBookingResult>>;
    // Korrekturen mit CorrectedQuantity != null, deren ItemId ein Kundenartikel mit Seriennummern ist: Result.Ok(new StockBookingResult(
    // Guid.Empty, 0, Issues je betroffene Korrektur mit warehouse.inventory.wms_serial_item und LineNumber = Stelle in Corrections ab 1,
    // [], true, [])) – nichts verbucht, der Lauf bleibt im Status 2 (Form wie InventoryCommands.cs:539). Sonst next().
// W/Application/Wms/DeskBookings/WmsDeskRuleNames.cs: die Regelnamen wms.desk.*, warehouse.booking.wms_item und
//   warehouse.inventory.wms_serial_item (4.12)
```

| Route `api/v1/warehouse/wms/desk-bookings…` | Befehl / Abfrage | Recht |
|---|---|---|
| `POST` | `BookWmsDesk` | `warehouse.stock.edit` und `warehouse.wms.deskbookings.edit` |
| `GET clients` (neu, Nachbesserung 08.12.2026) | `ListWmsDeskClients` | `warehouse.stock.view` und `warehouse.wms.deskbookings.view` |
| `GET items`, `GET items/{itemId}` | `ListWmsDeskItems`, `GetWmsDeskItem` | wie `GET clients` |
| `GET groups?clientId=` (neu, Nachzug W6, A-157) | `ListWmsDeskGroups(Guid ClientId) : IQuery<IReadOnlyList<WmsDeskGroupDto>>` mit `WmsDeskGroupDto(Guid GroupId, string Number, string Name)`; Gruppen des Lagerkunden für die Auswahl «Artikelgruppe», nach Reihenfolge und Name, höchstens `WmsDeskLimits.MaxGroups` (2'000) | wie `GET clients` |
| `GET sources?itemId=&search=&take=`, `GET targets?search=&take=`, `GET serials?itemId=&locationId=`, `POST serials/check` | `ListWmsDeskSources`, `ListWmsDeskTargets`, `ListWmsDeskSerials`, `CheckWmsDeskSerials` | wie `GET clients` |
| `GET tasks?clientId=&direction=&search=`, `GET tasks/{taskId}/lines?direction=` | `ListWmsDeskTasks` (Suche in der Dossier-Nr. mit oder ohne Punkte, Nachzug W6b, A-162), `ProposeWmsDeskLines` | wie `GET clients` |

Zehn Routen (eine `POST` zum Buchen, neun Abfragen); seit Nachzug W6 elf mit `GET groups`. Die Rechte sind die Zeichenketten aus `WmsPermissions` (4.9) und
`WarehousePermissions` von LB; jede Route prüft **beide** Rechte ihrer Zeile.

Regeln der Abfragen: `ListWmsDeskClients` liefert die Lagerkunden für die Zeile «Lagerkunde» der Maske «Lager», damit
sie nicht das Recht der Maske «Lagerkunde» (`warehouse.wms.clients.view`) braucht: aktiv, nicht gelöscht, im Sichtbereich
(`IWmsClientDirectory.GetVisibleClientIdsAsync`, `null` = alle; gelesen über `IWmsClientRepository` von WK), nach Nummer.
`ListWmsDeskItems` zeigt aktive, nicht gelöschte Kundenartikel des Lagerkunden (Suche über Nummer,
Zusatznummern und Name) mit Bestand und reservierter Menge (WR-62). `ListWmsDeskTargets` zeigt die Fächer, die WR-94 als
Ziel zulässt (Art 4, eingelagert, nicht gelöscht, unter einem WMS-Lagerhaus, im Sichtbereich; Suche über Platzcode und
Pfad, `Take` höchstens 200), damit die Maske keine Orte anbietet, die der Server ablehnt. `ListWmsDeskSources` zeigt
höchstens `Take` Fächer mit Bestand nach Platzcode; hat der Kundenartikel mehr, engt die Suche ein. `ListWmsDeskTasks` zeigt Etappen des Lagerkunden mit
Kundenartikel-Zeilen der Richtung im Stand < 25, nicht gelöscht, nach Auftragsnummer absteigend (ohne Datumsfenster,
wie `usp_WARE_GetOrderTaskList`); eine fremde Sperre steht in `LockedByName`. `ProposeWmsDeskLines` liefert je offene Zeile
die offene Menge (Menge − gelieferte Menge), höchstens 200 Zeilen (`wms.desk.task_too_large`). `CheckWmsDeskSerials` wendet dieselben Regeln an wie die Buchung (WR-91,
WR-93, WR-43) und liefert dieselben Regelnamen. Registrierung `AddWmsDeskBookings()` (8.2). Die Schritte
`BookStockWmsItemGuard` und `BookInventoryWmsItemGuard` sind die ersten Pipeline-Schritte für einen einzelnen Befehl im
Code (bisher nur offene Schritte in `Helios.Shared.Application/Extensions/DependencyInjection.cs:41-45`); lehnt der
Koordinator das Muster ab, ist der Rückfall je eine benannte Änderung: an `BookStockHandler`
(`W/Application/Bookings/BookingCommands.cs`: ein Parameter `IWmsItemReader`, dieselbe Prüfung vor `bookings.BookAsync`)
und an `BookInventoryCorrectionsHandler` (`W/Application/Inventory/InventoryCommands.cs:499-510`, VW-5).

**Was von LB wiederverwendet und was erweitert wird**

| Teil von LB (gebaut, W3) | Datei | Handbuchung der Kundenartikel |
|---|---|---|
| `IStockBookingService`, `StockBookingRequest`, `StockBookingLineInput`, `StockBookingResult` | `W/Application/Common/Bookings/StockBookingContracts.cs` | unverändert; gerufen vom Buchungsdienst (WB) mit `StockMovementOrigin.Mask`, `SkipScopeCheck = true` |
| `StockBookingService` (Prüfen, Buchen, Bewegung) | `W/Application/Bookings/StockBookingService.cs` | unverändert |
| `BookingMode`, `BookingIssue`, `BookingLineRules` | `W/Domain/Rules/BookingRules.cs` | `BookingMode` als Typ des Unterreiters in `BookWmsDesk`; Regeln unverändert (wirken im Dienst) |
| `BookingLimits` (`MaxLines = 200`) | `W/Application/Bookings/BookingSupport.cs` | unverändert benutzt |
| `IStockBookingSession.DiscardUnsavedChanges()` (Nachbesserung 08.12.2026) | `W/Application/Bookings/BookingSupport.cs:106-121`; Umsetzung `W/Infrastructure/Bookings/StockBookingSession.cs` | unverändert benutzt: `BookWmsDesk` verwirft damit bei einer Ablehnung Sperre und Zustand 21 (Ablauf 5, Schritt 5d); ~~`AlignSerialStock` (WL) verwirft damit schon angewendete Teile~~ entfällt (C-097, A-148): die Angleichung bucht nicht über den Buchungsdienst, sie läuft alles oder nichts unter `IWmsSerialAlignGuard` (WR-97) |
| `BookInventoryCorrections`, `InventoryCorrectionInput` (LN, W4) | `W/Application/Inventory/InventoryCommands.cs:370-387` | Datei unverändert; Verhalten erweitert durch `BookInventoryWmsItemGuard` (VW-5) |
| `BookStock`, `BookStockHandler` | `W/Application/Bookings/BookingCommands.cs` | Datei unverändert; Verhalten erweitert durch `BookStockWmsItemGuard` (WR-98) |
| `ListItemSources`, `ListIssueTasks`, `ProposeIssueLines`, `ProposeReturnLines` | `W/Application/Bookings/BookingQueries.cs` | unverändert, gelten weiter für Artikel des Moduls Artikel; für Kundenartikel die eigenen Abfragen oben |
| `WarehouseBookingsController` (`api/v1/warehouse/bookings`) | `W/Api/Bookings/WarehouseBookingsController.cs` | unverändert; eigene Route `…/wms/desk-bookings` |
| Reiter «Artikel-Lagerung» | `WEB/warehouse/bookings/ItemStorageTab.tsx`, `bookingsApi.ts`, `BookingDialogs.tsx` | `bookingsApi.ts`, `BookingDialogs.tsx` unverändert; in `ItemStorageTab.tsx` **eine** benannte Ergänzung durch den Koordinator: die optionale Eigenschaft `filterRow?: ReactNode` in `ItemStorageTabProps`, ausgegeben direkt nach der Leiste, damit die Zeile «Lagerkunde» am Platz des Originals steht (unter Unterreitern und Leiste, über der Erfassung; Teil 2 6.5, 8.6, 8.8; Nachbesserung 08.12.2026). OA setzt die Hülle `WmsItemStorageSwitch` darum |

**Pflichttests WH** (`TW/Wms/DeskBookings/`; reine Regeln nach 4.11):

| Datei | Fälle |
|---|---|
| `WmsDeskLineRulesTests`, `WmsDeskBookingPlanTests`, `SerialNumberTextTests` | 4.11 |
| `BookWmsDeskHandlerTests` (Test-Doppel für `IWmsBookingEngine`, `IWmsDeviceOrders`) | ohne `warehouse.stock.edit` bzw. ohne `warehouse.wms.deskbookings.edit` abgelehnt (je einzeln: wer in «Lager» buchen darf, aber das Recht der Kundenartikel nicht hat, bucht nicht – und umgekehrt); Lagerkunde nicht sichtbar; Serienartikel mit 3 Nummern → `Store` mit 3 Zeilen, `Origin = 1`, Zeilennummer und Beschreibung der Maskenzeile; `RegisterNewSerials` → `RegisterMissingSerials`; Mengenartikel → eine Zeile mit Menge; Auslagern → `Dispose`; Umlagern → `Relocate` mit Quelle und Ziel; mit Etappe: Reihenfolge der Aufrufe `GetLockAsync` → `AcceptAsync` → `CompleteAsync(…, false, false, …)` → Haken → Nachmeldung; Nachmeldung nur beim Auslagern, als letzter Aufruf nach allen eigenen Änderungen, nie vor `CompleteAsync` und nie bei `Applied = false`; scheitert sie, gilt die Buchung (Ergebnis `Applied`); **Ablehnung mit Etappe** (`CompleteAsync` liefert `Applied = false` oder scheitert): `IStockBookingSession.DiscardUnsavedChanges()` genau einmal gerufen, Haken und Nachmeldung nie, Antwort mit den Meldungen; von einem anderen Benutzer gesperrt → `wms.task.locked`, `AcceptAsync` nie gerufen; schon vom Buchenden gesperrt → `AcceptAsync` nicht gerufen; Etappe mit 201 offenen Zeilen → `wms.desk.task_too_large`; Etappe eines anderen Lagerkunden; Umlagern mit Etappe; Regel verletzt → Buchungsdienst nie gerufen; Ablehnung des Dienstes → Meldungen mit Zeilennummern der Maske; Wiederholung mit derselben `BookingId` |
| `WmsDeskBookingFlowTests` (echter Buchungsdienst und `StockBookingService`, Datenbank nach dem Muster von `TW/Bookings/`) | Einlagern von 3 Seriennummern: Bestand + 3, Zustand 1 am Fach, drei Journalzeilen, eine Bewegung Art 1 mit Herkunft «Maske» und der Beschreibung; Auslagern von 2: Bestand − 2, Zustand 4, Ort leer; mehr als der Bestand → abgelehnt, nichts geändert; Umlagern von 2: eine Bewegung Art 3 mit beiden Fächern, Zustand 1 am Ziel, keine offene Umlagerung; Seriennummer in anderem Fach, von anderem Artikel, von anderem Lagerkunden, im Zustand 3; unbekannte Nummer ohne und mit Schalter (Journal «erfasst» und «Eingang»); Einlagern aus 4 mit Warnung, aus 7 mit Abschluss der Umlagerung; auf Auftrag auslagern: Zustand 3 mit Zeile, Tracking 30, gelieferte Menge, alle Zeilen der Richtung 25, Sperre frei, Etappe nachgemeldet; überbucht; Artikel nicht auf dem Auftrag; von anderem Benutzer gesperrt; **abgelehnte Buchung auf Auftrag** (Nachbesserung 08.12.2026; eine Seriennummer im Zustand 3 bzw. mehr als der Bestand, Etappe vorher frei, Zeilen 15, Scanliste vorhanden): nach dem Befehl und seiner Speicherung ist die Etappe frei (`LockedByUserId` leer), alle Zeilen der Richtung stehen auf 15, die Scanliste besteht (Haken nicht gerufen), `wms_bookings` hat keine Zeile, Bestand, Seriennummern und Journale sind unverändert, keine Nachmeldung; die **Wiederholung mit derselben `BookingId`** und berichtigten Zeilen bucht und schliesst die Richtung (Zeilen 25, Sperre frei); hielt der Buchende die Sperre schon vorher, bleibt sie nach der Ablehnung bestehen; auf Auftrag einlagern: Zustand 2, Tracking 20; eine fehlerhafte von fünf Zeilen → keine Änderung; Container oder Fach ausserhalb eines WMS-Lagerhauses; Fach ausserhalb des Sichtbereichs; Mengenartikel: Bestand ± Menge, Journalzeile am Artikelcode mit Menge |
| `SerialStockInvariantTests` | nach jeder Folge aus Einlagern, Umlagern, Auslagern ist `ListSerialStockDeviations` leer; eine vorher bestehende Abweichung bleibt in gleicher Höhe; `AlignSerialStock` danach → leer, fehlende Seriennummern neu angelegt, vorhandene unverändert, Bestand und Bewegungen unverändert (WR-95, WR-97; C-097, A-148; umgesetzt als `WmsDeskBookingFlowTests.AlignSerialStock_danach_leert_die_Liste_und_laesst_den_Bestand`, keine eigene Datei `SerialStockInvariantTests`); Inventur: eine Korrektur auf einen Kundenartikel mit Seriennummern ändert den Bestand nicht, die Abweichungsliste ist danach dieselbe (VW-5) |
| `BookInventoryWmsItemGuardTests` (Nachbesserung 08.12.2026; VW-5) | Korrektur auf einen Kundenartikel mit Seriennummern → `Result.Ok` mit `MovementCount = 0`, eine Meldung `warehouse.inventory.wms_serial_item` mit `LineNumber` = Stelle der Korrektur, `OrderSynced = true`; Handler und `IStockBookingService` nie gerufen; Lauf im Status 2, Bestand unverändert; zwei betroffene von fünf Korrekturen → zwei Meldungen, keine der fünf verbucht; dieselben fünf ohne die zwei → verbucht; Zeile eines Kundenartikels mit Seriennummern **ohne** Korrektur (leer) → `next()`; Mengenartikel und Artikel des Moduls Artikel → `next()` |
| `BookStockWmsItemGuardTests` | `BookStock` mit Kundenartikel → Ergebnis mit `warehouse.booking.wms_item` je Zeile und `OrderSynced = true`, `IStockBookingService` nie gerufen; Artikel des Moduls Artikel in ein Fach eines WMS-Lagerhauses → gebucht wie bisher; ohne `warehouse.stock.edit` antwortet der Handler |
| `WmsDeskQueriesTests`, `WmsDeskBookingsControllerTests` | Artikelliste nur aktive Kundenartikel des Lagerkunden; Quellen nur Fächer mit Bestand im Sichtbereich; Ziele nur Fächer unter WMS-Lagerhäusern im Sichtbereich (kein Container, kein Fach eines anderen Lagerhauses); Seriennummern nur Zustand 1, 2 im Fach; Vorprüfung liefert die Regelnamen der Buchung; Etappenliste nur mit offenen Zeilen der Richtung; Vorschlag = offene Menge; Lagerkunden: nur aktive im Sichtbereich, auch ohne `warehouse.wms.clients.view`. **Grenzen (Nachbesserung 08.12.2026):** `PageSize` 0 und 201 → 400, 200 → Antwort; `Page` 0 → 400; `Take` 0 und 201 → 400 (Quellen und Ziele); Vorprüfung mit 0 und mit 2'001 Nummern → 400 (`wms.desk.too_many_serials`), mit 2'000 → Antwort; eine Nummer mit 201 Zeichen → 400; Quellen eines Kundenartikels in 250 Fächern → 200 Zeilen nach Platzcode, mit Suche die übrigen; Vorschlag einer Etappe mit 201 offenen Zeilen → `wms.desk.task_too_large`. **Elf Routen** (seit Nachzug W6 mit `groups`, A-157) mit ihren zwei Rechten: je Route 403 ohne das Recht der Maske «Lager» und 403 ohne `warehouse.wms.deskbookings.view` bzw. `.edit` |

**Vor dem Start braucht WH:** die erweiterten Signaturen von WB (8.6: `Relocate`, `Description`, `RegisterMissingSerials`) und die
Verträge 6.6 von WA, WS, WL (gleiche Welle, als Signatur genügt); VW-5 (LN aus W4 zusammengeführt, `BookInventoryCorrections`
wie in 8.0) und VW-6 (Maske der Rechte `WmsDeskBooking` im Katalog) erledigt; den Entscheid des Koordinators zum
Pipeline-Schritt (gilt für beide Schritte). Die Antworten auf Q-WK-7 und Q-WK-8 braucht WH nicht. Auch WL und OL warten
für die Liste L05 nicht auf Q-WK-7 (c): gebaut sind beide Rechnungen, der Schalter steht nach der Antwort (C-097) ab Stichtag auf «nur am neuen Fach» (WR-81).

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig

| Nr. | Was | Grund |
|---|---|---|
| W-WK-01 | Sieben Trigger `utr_ORDE_*` mit dynamischem SQL ins ERP, `xst_TriggerExecution`, `xst_SystemSettings` | eine Datenbank, ein Auftrag (`WG` 3.2) |
| W-WK-02 | WMS-eigene Monatsdossiers (`tblProject` im WMS) | Helios-Dossier mit `IsWarehouseDossier` (WR-55) |
| W-WK-03 | Löschprotokolle `xst_trtWarehouseDetailDelete`, `…MappingDelete` | Bewegung und Prüfspalten genügen |
| W-WK-04 | Druckauftrag «Smart Device Journal» je Buchung | Beleg auf Abruf (WR-48) |
| W-WK-05 | Seriennummern-Erzeugung im Artikel (ausgeblendet, Prozedur fehlt) | Etikettennummern WR-25 |
| W-WK-06 | «Bild umwandeln» PNG → JPG (fest Lagerkunde 10) | Original wird gespeichert |
| W-WK-07 | `tblItem.intType`, Bestandsspalten des Artikels | ohne Regel bzw. aus `stock_balances` abgeleitet |
| W-WK-08 | Freigaben je Lagerkunde (`tblWarehouseShare`, 3 Zeilen) | von keiner Buchung gelesen |
| W-WK-09 | `ParentStepId` der Stufengruppen als Regel | seit 20.03.2024 unbenutzt (aufbewahrt) |
| W-WK-10 | Portal-Token am Lagerkunden | Teil 4 (Zugangsdaten vorhanden) |
| W-WK-11 | Prozeduren ohne Aufrufer: `usp_WMS_ORDE_GetOrderStepsCostBuilding` und `…Institute` (Schrittkosten je Gebäude bzw. Institut, zuletzt 2024-07-24), `usp_WMS_ORDE_GetOrderStepsCost_Save`, `usp_WMS_WARE_SYST_GetWarehousHistoryPerItem`, die drei `usp_WMS_WARE_GetPalettePerCustomer…_OldWJ`, `usp_ORDE_GetOrderTaskID`, `xsp_SYST_GetContextListWeb` | kein Aufrufer in Masken, Programmen, Excel oder Job (`output/analysis/sp_coverage_XS_WMS_DATA_Welti.json`, `uncoveredNames`) [Beobachtet]; den Verlauf je Artikel liefert `GetSerialNumber` mit Journal; die Auswertungen «Schrittkosten je Gebäude» und «je Institut» werden nicht gebaut (entschieden 08.12.2026, `WG` F-8, Register C-095: Abrechnung wie heute, keine automatische Rechnung); `xsp_WMS_ITEM_CompareItemSerialWithJournal` wird Prüfung in `wms-check` (7.6); an die Stelle von `usp_ITEM_SyncItemQtyWithSerialNo` (ebenfalls ohne Aufrufer) tritt `AlignSerialStock` (WR-97) |
| W-WK-12 | Standorte des Lagerkunden (`tblCompanyDepartmentLocation`, 0 Zeilen) | Tabelle des ERP-Schemas für die Disposition (gelesen von `usp_COMM_GetCompanyDepartmentLocation`, `usp_ORDE_LL_SchedulingDone`), im WMS leer; Teil 2 zeigt keine Liste «Standort» |

### 9.2 Abweichungen und Berichtigungen

| Nr. | Abweichung | Grund |
|---|---|---|
| A-WK-01 | E-1: Kundenartikel eigener Stamm statt Modul Artikel (Gliederung schlug das Modul Artikel vor) | 3.2 |
| A-WK-02 | E-2: eigene Zeilen statt Auftragspositionen mit Kennzeichen (Gliederung) | 3.2 |
| A-WK-03 | Anlage des Auftrags über das Auftrags-Angebot `CreateWarehouseOrder` mit `DossierId` und danach `EnsureDossierOrderLink`, nicht über `AddOrderToDossier` (`V` 2.8 nennt es den einzigen Weg aus der Oberfläche); Grund: Wiederholbarkeit über `RequestId`; der Zustand dazwischen ist nach `V` S-6 lesbar. **Freigabe durch den Koordinator** | WR-56 |
| A-WK-04 | WMS-Bewegungen tragen in `stock_movements` keinen Auftragsbezug (nur im Text und im Seriennummer-Journal) | keine Nachmeldung von LB auf Positionen, die es für Kundenartikel nicht gibt (WR-45) |
| A-WK-05 | Umlagerung als Paar «Auslagerung»/«Einlagerung» mit Umlagerungsvorgang statt zweier Umlagerungszeilen mit je einer Seite | `LE` R-L24 verlangt für Art 3 Quelle und Ziel; Übernahme alter Zeilen 7.3 |
| A-WK-06 | Neu gefasst 08.12.2026 (Q-WK-2: wie bisher zählen; die Zählung aus dem Bestand ist gestrichen). «Paletten» werden wie im Original gezählt, die zwei Zählweisen des Originals tragen aber eigene Namen («Paletten (Seriennummern)», «Paletten (Lagerjournal)»). Verbleibende Unterschiede: (a) ein Mengenartikel zählt als eine Palette, solange er Bestand hat (Original: solange seine Artikelcode-Zeile im Zustand 1 steht); (b) **kein Unterschied mehr (Nachbesserung 08.12.2026):** «Paletten (Lagerjournal)» rechnet eine Umlagerung wie das Original nur am Ziel – ein bekannter Fehler, bewusst noch nicht berichtigt; die Berichtigung «an der Quelle ab, am Ziel zu» ist gebaut und nach der Antwort auf Q-WK-7 (c) ab Stichtag eingeschaltet (C-097; WR-81, Teil 2 FW-25); (c) kein Lauf für gelöschte Lagerkunden (F-WK-27); (d) «Anzahl Lagerorte» wird am Lauf gespeichert; (e) Seriennummern im Zustand 1 **ohne Fach** zählen in der Menge, nie als Palette (Original: so nur bei leerem Fachbezug; steht der Fachbezug auf 0 oder auf einer nicht vorhandenen bzw. fachlosen Bestandszeile, zählt das Original je Artikel und Fachbezug eine Palette). Betroffen sind nur übernommene Altdaten; `wms-check` nennt ihre Zahl je Lagerkunde und Ursache (7.6, WR-83) | WR-80 bis WR-83; Helios führt am Artikelcode keinen Zustand (WR-24); Q-WK-7 |
| A-WK-07 | Bilder und Lieferscheine in `wms_files` (PostgreSQL) statt Objektspeicher, bis `IFileStorage` umgesetzt ist | keine Umsetzung im Code (Befundlage) |
| A-WK-08 | Name des Monatsdossiers mit Jahr («Lager Monatsdossier November 2026») | F-WK-17 |
| A-WK-09 | Etappe erst nach abgeschlossener Auslagerung auf 21 (nicht beim Annehmen) | E-3 |
| A-WK-10 | Bestand von Serienartikeln = Zahl der Seriennummern; Abweichungen werden gemeldet, nicht still angeglichen; gilt seit 08.12.2026 auch für die Handbuchung der Maske «Lager» (A-WK-16) | F-WK-07, F-WK-31 |
| A-WK-11 | Fehlumlagerungen aus offenen Umlagerungsvorgängen statt aus ungerader Zeilenzahl | WR-46 |
| A-WK-12 | Kommentar `Dossier.cs:201` nennt `IsWarehouseDossier` «Jahresdossier»; im Original «XS:Lager Monatsdossier» (`ESQL/…SaveOrder.sql:314`) – WA berichtigt den Kommentar beim Hinzufügen von `MarkAsWarehouseDossier` | Benennung |
| A-WK-13 | Kein Tracking-Stand an Seriennummer und Journal; Tabelle und Übernahme des Tracking-Journals bei Teil 5 | Abgleich mit `wms-tracking-entwurf.md` 3.6, 8.0 |
| A-WK-14 | gestrichen (Entscheid 08.12.2026, Q-WK-5): keine Sperre der Handbuchung; siehe A-WK-16 | – |
| A-WK-15 | Keine eigene HTTP-Schnittstelle für Geräte in Teil 1 (nur Teil 3); die Handbuchung der Maske «Lager» hat die Route `desk-bookings` (WH) | 6.5, 8.9 |
| A-WK-16 | Handbuchung der Kundenartikel **mit Seriennummern**: Bei Artikeln mit Seriennummern ist je Stück die Seriennummer Pflicht; Zustand, Ort und Journal der Seriennummer ändern sich mit dem Bestand in einem Vorgang (Original: nur Bestand und Lagerjournal) | F-WK-31; Entscheid C-095; WR-90 bis WR-96 |
| A-WK-17 | Handbuchung der Kundenartikel nur in Fächer von WMS-Lagerhäusern (keine Container, Liftvans); der Bestand wird nie negativ, eine zu grosse Umlagerung wird abgelehnt statt gekürzt; Valuta immer heute | WR-94, WR-95; `LE` R-L22 |
| A-WK-18 | Auslagern «aus Auftrag» am Desktop schliesst für die Kundenartikel-Zeilen die Auslagerung der Etappe (Stand 25, über die Sperre); die Auftragspositionen der Gruppenarten 1 und 3 setzt nur «Lagerauftrag abschliessen» auf 30 (Original: Position auf 30 und Abschluss der Etappe schon beim Speichern der Auslagerung). Neu: Einlagern «aus Auftrag» auch für Kundenartikel (Zustand 2, Tracking 20) | WR-93, WR-59; E-2, E-3; Teil 2 F-WM-4 |
| A-WK-19 | Eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen» (`warehouse.wms.deskbookings`, ohne Menüeintrag) für die Handbuchung der Kundenartikel, zusätzlich zum Recht der Maske «Lager» (Original: das Maskenrecht «Lager» des Programms XS:Lager, mit eigenen Rollen neben XS:Dispo). Nachbesserung 08.12.2026: an die Stelle des Zusatzrechts `.wmsbook`, das aus «Ändern» der Maske «Lager» gefolgt wäre und nichts getrennt hätte | WR-99, 4.9, VW-6; die Maske «Lager» benutzen auch Mitarbeitende ohne Kontraktlager |
| A-WK-20 (Nachbesserung 08.12.2026) | Die Inventur verbucht keine Korrektur auf einen Kundenartikel mit Seriennummern; sie zeigt die Differenz, berichtigt wird mit der Handbuchung. Mengenartikel verbucht sie wie bisher | VW-5, WR-23, WR-97; die Inventur kennt keine Seriennummern (ob in XS:Lager Inventuren auf Kundenartikel verbucht wurden, ist nicht gelesen) |
| A-WK-21 (Nachbesserung 08.12.2026) | Grenzen der Handbuchung der Kundenartikel: «aus Auftrag» nur für Etappen mit höchstens 200 offenen Zeilen der Richtung (grössere schliesst das Gerät); Listen höchstens 200 Zeilen je Seite bzw. Abruf, Vorprüfung höchstens 2'000 Seriennummern (Original: ohne Grenzen) | WR-90, WR-93, 8.9 (`WmsDeskLimits`); `BookingLimits.MaxLines` von LB |
| A-WK-22 (Nachführung 17.12.2026) | Angleichung am Stichtag richtet die **Seriennummern nach dem Bestand** (Original `usp_ITEM_SyncItemQtyWithSerialNo` und W5: Bestand nach den Seriennummern, ohne Prüfung des Stands und ohne Journal): fehlende entstehen neu aus dem Nummernkreis, überzählige werden nach Vorschau und Auswahl ausgebucht; kein Bestand, keine Bewegung; Vorschau und Ausführung prüfen den Stand, alles oder nichts unter einer Sperre je Mandant | C-097 (Q-WK-8), Register A-148; 3.8, 4.11, 4.12, 7.4, 8.5 |
| A-WK-23 (Nachführung 17.12.2026) | «Verfügbar» der Auftragszeile: Mengenartikel nur unter Lagerhäusern ohne «Reparatur», in jeder Tiefe (Original: feste Kette Fach → Lagerhaus, Bestand in Containern oder Liftvans unter einem Fach fehlt); Seriennummern an allen Orten; minus Reservierung der anderen Zeilen; die Maske «Artikel» zählt weiter alle Orte | Fehler des Originals berichtigt; Register A-157, A-162; WR-62, 6.6 |
| A-WK-24 (Nachführung 17.12.2026) | Portaldaten der Lageraufträge in eigener Tabelle `wms_order_portal_data` (eine Zeile je Auftrag an Etappe 1, nur deren Adressen) statt der Kopie `tblOrder`/`tblOrderAddress`; Kontakt und Kostenstelle im Auftragskopf und in den Portaldaten, Kopfänderungen der Maske über `IOrderWmsHeadSync` (ohne gemeinsame Transaktion); Notiz = Bemerkungen nur bei Portalaufträgen; Status 99 «erledigt» nach dem Abschlussdatum des Dossiers; Übernahme durch `wms-orders`, wiederholbar | Register A-156, A-161, A-163; 3.9, 6.1, 6.4, 6.6, 7.1, 7.5 |

---

## 10. Fragen an den Auftraggeber

| Nr. | Frage | Warum | Vorläufige Annahme bzw. Entscheid |
|---|---|---|---|
| Q-WK-1 (= `WG` F-9) | **Bestandshistorie:** Sollen die 2,5 Mio. Detailzeilen (524 MB) übernommen werden oder nur die 11'268 Tagessummen (Paletten, Menge je Lagerkunde)? | Speicherplatz; Detail nur für Rückfragen zu einem Tag | Nur Summen, dazu je Lauf die «Anzahl Lagerorte» (WR-82); Details bleiben im Altsystem (Schalter `--with-lines` vorhanden) |
| Q-WK-2 (zu `WG` F-8) | **Kennzahl «Paletten»:** Darf Helios ab dem Stichtag einheitlich aus dem Bestand zählen? | Verrechnung; Bruch der Zeitreihe | **Entschieden 08.12.2026 (Register C-095), anders als die Annahme: nein, wie bisher zählen.** Umgesetzt in 2.9, WR-80 bis WR-83 und Teil 2 WR-M83, WR-M85; die neue Zählung ist gestrichen. Offen bleibt Q-WK-7 |
| Q-WK-3 | **Seriennummern-Journal des ERP-Mietmaterials** (3,3 Mio. Zeilen, 782 MB): genügen die Zeilen ab 2020 plus alle Zeilen offener Mietpositionen und die letzte Zeile je Seriennummer? | wie C-089 (Mietverlauf), aber für den Druck «mit Seriennummern» (`ME` R-72) braucht es die offenen Mietzeilen | Ja |
| Q-WK-4 | **Bereich der WMS-Lagerhäuser und der Lagerkunden:** Welchem Bereich (und welcher Sparte) gehören in Helios die sechs WMS-Lagerhäuser (Sichtbereich `LE` R-L05) und die Monatsdossiers der Lagerkunden, für die es noch kein Lagerdossier gibt? | Lagerhäuser brauchen einen Bereich; heute fallen Portalaufträge auf Bereich 301 / Sparte 3 zurück | **Entschieden 08.12.2026 (Register C-095), wie die Annahme:** Bereich 301, Sparte 3; je Lagerkunde änderbar (WR-30, 7.3) |
| Q-WK-5 (= `WG` F-14) | **Handbuchungen im Desktop:** Werden Kundenartikel heute auch in der Desktop-Maske «Lager» von XS:Lager von Hand ein-, um- oder ausgebucht, oder nur am Scanner? | In Helios würde eine Handbuchung der Maske «Lager» (LB) Bestand ohne Seriennummer ändern (WR-23) | **Entschieden 08.12.2026 (Register C-095), anders als die Annahme: auch am Desktop.** Die Sperre ist gestrichen; die Handbuchung führt die Seriennummern mit (2.11, 4.12, Paket WH 8.9; Oberfläche Teil 2). Offen bleibt Q-WK-8 |
| Q-WK-6 (= `WG` F-13) | **WMS-Benutzer ohne ERP-Konto:** Mitarbeitende, die nur in XS:Lager ein Konto haben (184 WMS- gegen 690 ERP-Benutzer), brauchen in Helios ein Konto, um am Scanner zu buchen. Legt der Administrator sie nach dem Bericht von Hand an? | Die Übernahme ordnet nur über Personal-Nr. und Namen zu (7.3) | **Entschieden 08.12.2026 (Register C-095), wie die Annahme:** ja, von Hand nach dem Bericht von `wms-clients`; keine automatische Anlage |
| Q-WK-7 (neu 08.12.2026, zu Q-WK-2) | **Zwei Palettenzahlen:** XS:Lager zählt «Paletten» auf zwei Arten, die für denselben Lagerkunden und Tag verschieden ausfallen (2.9; Beispiel in 4.8: 4 gegen 5). (a) Welche Zahl ist Grundlage der Lagergebühren: «Paletten (Seriennummern)» aus Nachtlauf und Liste «Paletten heute» oder «Paletten (Lagerjournal)» aus der Liste «Anzahl Paletten am Tag»? (b) Ist bekannt und gewollt, dass die erste Zahl Stücke auslässt, die über einen Auftrag eingelagert wurden (Zustand 2), und einen Mengenartikel höchstens als eine Palette zählt? (c) Darf Helios einen Mengenartikel als eine Palette zählen, solange er Bestand hat, und in der zweiten Zahl Umlagerungen des Desktops an beiden Fächern rechnen (heute nur am Ziel: ein umgelagertes Stück zählt am alten und am neuen Fach, bis es am alten Fach abgeht)? | Verrechnung; Helios baut beide Zahlen getrennt nach und kann die Lücken nicht selbst schliessen, ohne «wie bisher» zu verletzen | Beide Zahlen mit eigenem Namen (WR-80, WR-81); (a) offen, Helios zeigt beide; (b) wie bisher; (c) Mengenartikel: ja (A-WK-06 a); Umlagerungen: **Antwort 15.12.2026 (C-097): ein umgelagertes Stück zählt nur am neuen Fach**, ab Stichtag für alle Lagerkunden (`JournalPalletsRelocationAtBothBins` = `true`; WR-81). Der Bau von L05 wartet nicht auf die Antwort |
| Q-WK-8 (neu 08.12.2026, zu Q-WK-5) | **Abweichungen aus den bisherigen Handbuchungen:** Die Desktop-Maske von XS:Lager ändert den Bestand, ohne Seriennummern zu ändern (F-WK-31). Nach der Übernahme stimmen Bestand und Seriennummern überall dort nicht überein, wo am Desktop gebucht wurde. Wer klärt die Abweichungsliste (je Kundenartikel und Fach: Bestand gegen Zahl der Seriennummern) vor dem Stichtag, und gilt im Zweifel der Bestand oder die Seriennummer? | Ohne Bereinigung startet Helios mit Differenzen; die Handbuchung lehnt Abgänge ab, wenn der Bestand kleiner ist als die Zahl der Seriennummern (WR-95) | **Entschieden 15.12.2026 (Register C-097): im Zweifel gilt der Bestand.** Der Probelauf `wms-check` liefert die Liste; der Fachbereich klärt sie vor dem Stichtag (in XS:Lager am Scanner) oder danach mit der Handbuchung; am Stichtag richtet der Administrator den Rest mit `AlignSerialStock` **nach dem Bestand** aus (Vorschau, dann die bestätigte Auswahl; Befehl `wms-align`): fehlende Seriennummern neu, überzählige ausgebucht (WR-97). Umgesetzt in WMS-Welle W6 (Nachzug Kern) |

**Annahmen, bei der Abnahme zu bestätigen:** Masse am Fach in Zentimetern (Generator 80/120/180); «Länge/Breite/Höhe»
der Kundenartikel ohne Umrechnung; Feiertage beeinflussen die Geräteliste nicht (wie Original); «IET» ist die einzige
Auftragsgruppe ohne Datumsgrenze; Lagerauftrag abschliessen setzt wie heute auch nie ausgelagerte Positionen der
Gruppenarten 1 und 3 auf 30; WMS-Aufträge ohne ERP-Gegenstück werden mit `--create-missing` im Monatsdossier angelegt;
FIFO und Charge bleiben reine Kennzeichen. Zur Handbuchung (4.12): Auslagern ohne Auftrag setzt die Seriennummer auf
«entsorgt» (4) wie die freie Auslagerung am Gerät; neue Seriennummern lassen sich beim Einlagern am Desktop in einem
Schritt erfassen; die Handbuchung der Kundenartikel verlangt neben dem Recht der Maske «Lager» das Recht der eigenen Maske
«Lager: Kundenartikel buchen» (`warehouse.wms.deskbookings`; wer es erhält, zeigt der Bericht `xslager-desk-rights`); eine
Buchung «aus Auftrag» schliesst die Richtung der Etappe für die Kundenartikel-Zeilen ab, eine abgelehnte lässt die Etappe
unverändert; die Inventur verbucht Kundenartikel mit Seriennummern nicht (VW-5); Seriennummern ohne Fach zählen nicht als
Palette (A-WK-06 e).

**Nicht gelesen oder offen:** Inhalte der Datenbanken (nur Schema und Zeilenzahlen); Typliste 1087 und 1675 des WMS
(kommt mit dem Export); die übrigen `usp_WEBAPI_*` und `usp_WMS_ITEM_*` (Teile 2 und 4); `…SaveRelocateIn.sql` und
`…SaveRelocateOut.sql` nur auszugsweise; `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`,
`output/sys/**/applications.json` nicht geöffnet. Für die Nachführung vom 08.12.2026 gelesen: `WCTX/Warehouse` (Aufgaben,
Befehle und Reiter «Artikel-Lagerung»), `BLW/clsWarehouse.cs`, `usp_WARE_SaveMoveItem`, `usp_WARE_GetOrderTaskList`,
`usp_WARE_GetWarehouseStorageInfo`, `usp_WARE_CloseOrderTask` und die sechs Paletten-Prozeduren ganz;
`usp_WARE_SaveSimpleStorage` (Kopf, Zeilen 1 bis 100 und Suche) und `usp_WARE_SaveSimpleRemoval` (Zeilen 1 bis 150 und
Suche) auszugsweise; `usp_WARE_GetWarehouseMoveInStorageInfo` nur die Filterzeilen. Daten wurden keine gelesen: wie oft
am Desktop gebucht wurde und wie gross die Abweichungen sind, zeigt erst der Probelauf (7.6). Für die Nachbesserung vom
08.12.2026 am Code gelesen: `MenuCatalog.cs`, `AccessSupport.cs`, `UnitOfWorkBehavior.cs`, `StockBookingService.cs`,
`BookingSupport.cs`, `StockBookingSession.cs`, `InventoryCommands.cs`, `ItemStorageTab.tsx`; am Original erneut
`usp_WMS_WARE_SaveInventoryHistory` und `usp_WMS_WARE_GetPalettePerCustomer` (Zählung der Gruppen) sowie
`WCTX/Warehouse:1304-1363` (Platz von «Mandant Filter»). Wie viele Seriennummern im Zustand 1 ohne Fach stehen, zeigt
erst der Probelauf.
