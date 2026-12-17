# Entwurf Teil 2 «WMS-Masken und Auswertungen» (Desktop-Funktionen von XS:Lager in Helios) – Bauplan

Stand: 17.12.2026 (gebauter Stand W6 nachgeführt, unten; davor 08.12.2026 mit C-095 und 26.11.2026). Teil 2 der Gliederung
`wms-gliederung.md` (`GL` 4.3) für den Bereich `Wms` des Moduls
`Helios.Modules.Warehouse`. Nur gelesen: Masken-Exporte, Datenbank-Exporte, Berichtsvorlagen, dekompilierter Code,
Analysen und Helios-Code; keine Datenbank, kein Netzwerk, keine Netzlaufwerke. Gebaut wird in den Paketen OX, OD,
OL, OM, OA und OW aus Abschnitt 8.

**Vorrang.** Der Gesamtplan (`GP`) geht vor: Aufbau des Moduls, Eigentum der Tabellen, Ports, Wellen (`GP` 1.2 sieht
den Bereich `Wms` mit `…/Wms/` je Schicht, `I/Warehouse/Wms/`, `WEB/warehouse/wms/` und Rechten `warehouse.wms…`
vor, `GP:81-84`). Danach die Gliederung. Verbindlich sind die Entscheide C-079 (das WMS wird vor der Einführung in
Helios gebaut, XS:Lager läuft bis zum Stichtag unverändert, keine Übergangsbrücke), C-080 (gescannt wird im WMS) und
C-081 (Kundenlager ganz übernehmen) (`Reg.:231-233`). **Teil 1** (`wms-kern-entwurf.md`, gleichzeitig entworfen)
besitzt Datenmodell, Regeln und Befehle des Bereichs. Wo dieser Entwurf eine Abfrage oder einen Befehl von Teil 1
voraussetzt (6.1), gelten Name, Route und Signatur aus Teil 1; die Pakete dieses Entwurfs passen sich an und nennen
die Abweichung im Bericht.

**Abgleich mit Teil 1 und den Teilen 3 bis 5 (26.11.2026, verbindlich).** `wms-kern-entwurf.md` (`WK`) liegt jetzt vor; es
gelten seine Namen und die Verträge `WK` 6.6. Folgen für diesen Teil: Kundenartikel sind ein eigener Stamm `wms_items`
(`WK` E-1), Kundenartikel-Positionen eigene Zeilen `wms_order_lines` (`WK` E-2), Sparten heissen `wms_client_branches`,
Sperre und Bearbeitungsstand liegen in `wms_tasks` (`WK` E-3); P-WL1 und P-WD2 entfallen (`IWmsTaskDirectory`,
`IWmsTaskDocumentStore` von Teil 1); die Portal-Felder des Lagerkunden (Bestätigungs-E-Mail, -Text, «alle Preise im
Webshop») zeigt der Bereich «Portal» von Teil 4 (B-9), Teil 1 und 2 führen sie nicht; «Standort (Ort)» ist `OrderGroup` von
Teil 1; die Liste «Standort» entfällt (W-WM-12); OD bietet Teil 4 `IWmsOrderConfirmationDocument` (6.4); «Paletten» zählen
wie in Teil 1 (Zählweise und Wellen: Stand der Nachführung unten). Regeln dieses Teils heissen **WR-M** (vorher WR-, gleiche
Nummern), damit sie sich nicht mit WR- (Teil 1), WR-S, WR-P und WR-T überschneiden.

**Nachführung 08.12.2026 (Entscheide des Auftraggebers, Register C-095; verbindlich, geht dem Abgleich vom 26.11. vor).**
(1) **Handbuchung der Kundenartikel** (`GL` F-14 = `WK` Q-WK-5, anders als die Annahme): Kundenartikel der
WMS-Lagerhäuser werden auch am Desktop in der Maske «Lager» von Hand ein-, um- und ausgebucht; die Maske sperrt keine
WMS-Lagerhäuser. Teil 2 baut dafür im Reiter «Artikel-Lagerung» die Erfassung mit Lagerkunde und Seriennummern
(Original 2.8; Aufbau 2.12; Regeln 4.8 WR-M75 bis WR-M79; Ablauf 5.8; Verträge 6.1; Einsatzstelle 6.5; Dateien 8.6;
Paket OA). Regeln der Buchung, Befehl und Abfragen liefert Teil 1 (`WK` 4.12, 8.9; Paket WH).
(2) **Paletten** (`WK` Q-WK-2, anders als die Annahme): gezählt wird wie bisher. Das Original zählt an verschiedenen
Stellen verschieden (`WK` 2.9); Helios führt beide Zahlen getrennt mit eigenem Namen: **«Paletten (Seriennummern)»**
(Nachtlauf, L03, L04) und **«Paletten (Lagerjournal)»** (L05). Die einheitliche Zählweise der Annahme und die Spalte
«belegte Fächer» sind gestrichen (2.10; 4.9 WR-M82 bis WR-M85 mit Beispiel; FW-16, FW-25; 7.3; `WK` WR-80 bis WR-83).
Der Unterschied der beiden Zahlen ist Frage `WK` Q-WK-7 (10).
(3) **Übrige Antworten der Gruppe A, soweit sie Teil 2 betreffen** (alle wie die Annahme): F-4 – Etiketten als PDF,
kein Direktdruck (WR-M64; F-WM-1 ist damit bis auf die Masse der Etiketten beantwortet, 10); F-8 – keine automatische
Rechnung: die Abrechnungsliste L01 und die Palettenlisten bleiben Listen, «Schrittkosten je Gebäude» und «je Institut»
werden nicht gebaut (`WK` W-WK-11); F-1 – das Portal-Konto des Lagerkunden legt Teil 4 an (WR-M09 unverändert);
F-13 – Konten der WMS-Benutzer legt der Administrator von Hand an, der Bericht `xslager-desk-rights` (7.4) dient der
Vergabe der Rechte; Q-WK-4 – Bereich 301 und Sparte 3 sind in der Maske «Lagerkunde» die Vorgabe des betreuenden
Bereichs, je Lagerkunde änderbar (`WK` WR-30). F-2, F-3, F-5 und F-11 ändern an Teil 2 nichts.
(4) **Wellen** (`GL` 7.6): Die Lager-Welle W4 läuft ohne WMS-Pakete. OX baut in **W5** zusammen mit Teil 1; OD, OL, OM,
OA und OW bauen in **W6**. Wo dieser Entwurf an anderer Stelle noch «W4» für OX oder «W5» für die übrigen Pakete
nennt, ist W5 bzw. W6 gemeint.

**Nachbesserung 08.12.2026 (nach der Nachprüfung der Nachführung).** (a) **Recht:** statt des Zusatzrechts `.wmsbook`
an der Maske «Lager» die eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen»
(`warehouse.wms.deskbookings`, ohne Menüeintrag; 3.5, WR-M75, WR-M79, WR-M97, 8.6, 8.8, P-01, A-WM-19); die Lagerkunden
der Zeile kommen aus `ListWmsDeskClients` (6.1). (b) **Platz der Zeile «Lagerkunde»:** wie im Original unter
Unterreitern und Leiste, über der Erfassung (2.8, 2.12, 6.5, 8.6, 8.8); dafür eine benannte Ergänzung in
`ItemStorageTab.tsx` von LB, die der Koordinator einträgt. (c) **Weggelassen, jetzt im Verzeichnis:** «Mietartikel
Rücknahme» und «Menge (Rücknahme)» bei Kundenartikeln (W-WM-13). (d) **Paletten:** L05 rechnet Umlagerungen bis zur
Antwort auf `WK` Q-WK-7 (c) wie das Original (WR-M85, FW-25, 7.3, A-WM-17; überholt durch C-097, Nachführung 17.12.2026); Seriennummern ohne Fach zählen nicht als
Palette (WR-M83). (e) Grenzen der Abfragen und zehn Routen nach `WK` 8.9 (6.1, 8.6; heute elf, A-157).

**Nachführung 17.12.2026 (gebauter Stand der WMS-Welle W6 und ihrer Nachzüge; Register A-148 bis A-163, D-035; geht
den Absätzen oben vor).** Wo der Bau vom Entwurf abweicht, gilt der Code. Nachgeführt sind: (1) **Lagerplatz-Etikette**
wie die Vorlage – Platzcode mit Pfeilen oben, Code 128 darunter (WR-M62, 2.9, 4.12; A-149). (2) **Titel des
Lieferscheins WMS** aus der Maske «Rüstschein», im Portal «Auftragsbestätigung» in der Einzahl (WR-M51). (3) Das
**Artikelnummer-Etikett entfällt** (C-097, D-035; die Route seiner Daten A-157): WR-M19, WR-M61, FW-02, A-WM-11, 3.4,
5.2, 6.4, 8.1, 8.3, 8.5, 10. (4) **«Paletten (Lagerjournal)»** zählt ein umgelagertes Stück ab dem Stichtag nur am
neuen Fach (C-097 Q-WK-7 (c), FW-25 berichtigt): WR-M85, FW-25, 7.3, 8.9, A-WM-17. (5) **Nachzüge:** «Verfügbar» und
Dauer der Kundenartikel-Zeile vom Server (WR-M42; A-157, A-162); Kontakt und Kostenstelle im Auftragskopf (WR-M48;
A-161); Dossierauswahl der Schnellerfassung nach Kunde und Sparte (WR-M31, 5.5; A-158); Gruppen und Suche nach
Dossiernummer in der Handbuchung (WR-M76, WR-M78, 6.1, 8.9; A-157, A-162); Frist des Excel-Exports der
Lager-Auswertungen (WR-M80, 3.4; A-158, A-162); Versionsmarke der Barcode-Regeln in der Maske «Handscanner» von Teil 3
(1.2; A-160). (6) **Menübereich «WMS»** (C-097 F-WM-7; A-150): 3.5, F-WM-7. (7) **Keine Maske «Hersteller»** (C-097
F-WM-9, D-035): 3.5, WR-M23, F-WM-9. (8) Vom **Menü «WMS» der Maske «Lager»** bleibt nur der Knopf
«Lagerplatz-Etiketten»; WMS-Angaben, Fächer generieren und Fächer löschen entfallen in der Oberfläche; «Auftrag
schliessen» nur im Dialog «aus Auftrag übernehmen» (A-152, D-035): WR-M70 bis WR-M74. (9) **Keine Spalte «Seriennummern
der Position»** (D-035): WR-M45. Zu (6) bis (9) nachgeführt sind auch Kurzfassung, 1.1, 1.2, 2.12, 4.3, 5.3, 5.6,
5.7, 6.1, 8.1, 8.5, 8.6, A-WM-01, A-WM-06 und A-WM-12; die Abschnitte 2.1 bis 2.11 beschreiben weiter das Original.

Ziel des Auftraggebers: alles in einem System. Helios ersetzt am Stichtag XS:Dispo **und** XS:Lager; die Daten
beider Datenbanken gehen in die eine PostgreSQL-Datenbank von Helios. Für diesen Teil heisst das: Die Masken des
WMS werden Masken im Menü von Helios, die 16 Excel-Mappen werden Listen in Helios, und nichts liest mehr eine
zweite Datenbank.

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen;
[Unbekannt] = aus dem Material nicht entscheidbar; «Annahme» = nach den Grundsätzen entschieden, bei der Abnahme zu
bestätigen; «neu» = im Original nicht vorhanden. Vermutete Fehler des Originals sind aus Code und Masken gelesen,
nicht an Daten geprüft. **Zugangsdaten:** Die Maske «Mandant» zeigt ein Token des Lagerkunden, ihre Steuerung legt
über die Web-API ein Master-Konto an und bildet dessen Passwort aus Stammfeldern (Zugangsdaten vorhanden); weder
Werte noch Bildungsregel werden hier wiedergegeben.

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `WSQL/`, `ESQL/` | `output/db/XS_WMS_DATA_Welti/sql/`, `output/db/XS_ERP_V250_Welti/sql/` (`procedures/`, `tables/`) |
| `WCTX/<Maske>` | `output/sys/XS_WMS_SYS_Welti/contexts/<Maske>.resolved.xml` |
| `WIDX`, `WCMD` | `output/sys/XS_WMS_SYS_Welti/context_index.json`, `…/commands.json` |
| `INV` | `output/inventory/XS_WMS_DATA_Welti.json` (Feld `table_row_counts`) |
| `XLS` | `output/analysis/excel_connections.json` |
| `RPT/` | `output/x/reports/Reports_Welti/` (Berichtsvorlagen List & Label im Textformat) |
| `BLW/`, `CTW/`, `RPW/` | `decompiled_x/XSWMS/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/`, `decompiled_x/XSWMS/XS2.Controller/XS2/Controller/Forms/`, `decompiled_x/XSWMS/XS2.App.ReportingCS/XS2/App/ReportingCS/` |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `H/` | `helios-erp-v2/` |
| `W/`, `O/`, `I/`, `IMP/`, `WEB/` | wie `GP` (Schichten des Moduls Lager, des Auftrags, `src/Helios.Api/Integration/`, `tools/Helios.LegacyImport/`, `web/src/features/`) |
| `TW/`, `TO/`, `TI/`, `TSP/` | `tests/Helios.Modules.Warehouse.Tests/`, `tests/Helios.Modules.Order.Tests/`, `tests/Helios.Api.Tests/Integration/`, `tests/Helios.Shared.Printing.Tests/` |
| `SH/`, `SP/` | `H/src/Helios.Shared/Helios.Shared.Application/`, `H/src/Helios.Shared/Helios.Shared.Printing/` |
| `MC`, `MJ` | `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/MenuCatalog.cs`, `…/menu.json` |
| `EXT`, `PG` | `H/web/src/features/order/orders/extensions.ts`, `H/web/src/features/order/orders/tasks/PositionGrid.tsx` |
| `GP`, `GL`, `LE`, `KE`, `ME`, `MS`, `Reg.` | `H/docs/geschaeft/warehouse-gesamtplan.md`, `wms-gliederung.md`, `lager-entwurf.md`, `kundenlager-entwurf.md`, `mietkonto-entwurf.md`, `materialschein-entwurf.md`, `H/docs/abweichungen-vom-original.md` |

Inhalt: Kurzfassung · 1 Zweck und Abgrenzung · 2 Aufbau des Originals · 3 Datenmodell · 4 Regeln · 5 Abläufe ·
6 Schnittstellen · 7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## Kurzfassung

- **Umfang.** Sechs Masken (Lagerkunde, Kundenartikel, Kundenartikel-Gruppe, -Kategorie, Artikel-Preismodell,
  Auftrag Schnellerfassung; ~~Hersteller~~ entfällt, D-035), der WMS-Teil der gebauten Maske «Auftrag» (Unterreiter
  «Möbel», Lieferschein WMS; ~~Seriennummern je Position~~ entfällt, D-035), der WMS-Zusatz der Maske «Lager»
  (Lagerplatz-Etiketten, Lagerauftrag abschliessen im Dialog «aus Auftrag übernehmen»; ~~WMS-Angaben, Fächer generieren
  und löschen~~ entfallen in der Oberfläche, A-152, D-035; und – entschieden am 08.12.2026 – die **Handbuchung der
  Kundenartikel mit Seriennummern** im Reiter «Artikel-Lagerung»), fünf Druckvorlagen und eine Maske
  «Lager-Auswertungen» mit den 16 Excel-Mappen als Listen mit Excel-Export. Teil 2 legt **keine Fachtabelle** an (3.1).
- **Handbuchung** [Beobachtet]: Die Maske «Lager» von XS:Lager bucht Kundenartikel nur als Menge; Zustand und Ort der
  Seriennummern ändert sie nicht (`WK` 2.11, F-WK-31). In Helios bucht der Reiter «Artikel-Lagerung» nach der Wahl eines
  Lagerkunden über den Buchungsdienst von Teil 1: Seriennummern, Journal und Bestand in einem Vorgang (4.8, 5.8).
- **Paletten** zählt das Original auf zwei Arten; Helios zeigt beide mit eigenem Namen, «Paletten (Seriennummern)» und
  «Paletten (Lagerjournal)» (4.9).
- **Viel im Original ist halb fertig** [Beobachtet]: Das Seriennummer-Etikett druckt den Inhalt einer leeren
  Hilfstabelle (`WSQL/procedures/usp_ITEM_LL_GetItemSerialNoLabel.sql:28`; `INV`: `xst_tmpSerialNo` 0 Zeilen); das
  Artikelnummer-Etikett fehlt im Auswahldialog und hat den Lagerkunden 8 fest (`RPW/dlgItemSelectPrintlist.cs:57-69`;
  `BLW/clsWMS.cs:153`); «neue Seriennummer» ist unsichtbar und ruft eine Prozedur, die in keiner der beiden
  Datenbanken existiert (`WCTX/Item:740`, `:250`); der Lagerkunden-Filter der Gruppen und Kategorien wirkt nicht;
  Kürzel, Masse und Paletten der Lagerorte sind in **keiner** Maske pflegbar, Fachgenerator und Fachlöschung haben
  keinen Aufrufer (2.8).
- **Feldmissbrauch in «Mandant»** [Beobachtet]: «alle Preise im Webshop anzeigen» steht in `intPriceID`, die
  «E-Mail für Bestätigung» in `strOtherPagesTray`, und «Auftragsgruppe» ist in Wahrheit der **Ort**, nach dem die
  Scanner-Auftragsliste filtert (`WCTX/CompanyDepartment:259`, `:262`; `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:28-29`, `:83`).
- **Lieferschein WMS** ist zugleich das Bestätigungs-PDF des Portals (der Titel wechselt) und trägt Kopf und Fuss des
  Lagerkunden (`BLW/clsWMSApiAccount.cs:1102-1119`; `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423-425`):
  eine Fabrik für Teil 2 und Teil 4 (6.4).
- **Excel-Listen** zählen meist Seriennummer-Buchungen, nicht Mengen, und hängen teils an der Bestandshistorie
  (`GL` F-9); Helios rechnet sie aus Bewegungen und Seriennummern-Journal und liest für L04 die Tagessummen der
  Historie, damit sie auch ohne die 2,5 Mio. Detailzeilen stimmen (4.9).
- **Feste Nummern** [Beobachtet]: Lagerkunden 4, 5, 6, 8, 10 und Benutzer 1, 220, 221, 252, 461 stehen im Code; in
  Helios gibt es keine.
- **Zulieferung Shared:** Helios hat weder Strichcode- noch Bildbaustein im Druck noch einen Excel-Schreiber
  (`SH/Printing/PrintBlocks.cs:38-82`; `H/docs/druck/druckgrundlage.md:171`); Paket OX baut sie ohne neue Abhängigkeit
  (QRCoder ist eingebunden, `.xlsx` über `System.IO.Compression`).
- **Pakete:** OX (W5), OD, OL, OM, OA, OW (W6; `GL` 7.6). **Fragen:** neun eigene, davon F-WM-1 am 08.12.2026 bis auf die
  Masse der Etiketten beantwortet; die wichtigsten offenen zu Mengenartikeln in den Listen, zum Abschluss des
  Lagerauftrags und zu den Rechten der WMS-Rollen, dazu `WK` Q-WK-7 (welche Palettenzahl gilt) und Q-WK-8 (10).

---

## 1. Zweck und Abgrenzung

### 1.1 Zweck

Innendienst und Lagerleitung arbeiten heute im Desktop-Programm XS:Lager (`XSWMS.exe`) und in 16 Excel-Mappen, die
direkt auf die WMS-Datenbank zugreifen (`GL` 1.2). Teil 2 baut dafür in Helios die **Oberfläche**, den **Druck** und
die **Listen**. Am Stichtag öffnen die Benutzer dieselben Funktionen im Menü von Helios; XS:Lager und die Mappen laufen
bis dahin unverändert gegen die alte Datenbank (C-079); eine Übergangsoberfläche gibt es nicht.

| Maske / Funktion | Zweck in einem Satz |
|---|---|
| «Lagerkunde» (aus «Mandant») | Stammdaten des Lagerkunden: Nummer, Kürzel, Kunde, Texte für Dokumente und Bestätigungen, Sparten und Standorte, Portal-Zugang (Anzeige) |
| «Kundenartikel» (aus dem WMS-«Artikel») | Artikel des Lagerkunden mit Zusatzangaben, Bildern, Seriennummern, Suche nach Seriennummer, Etiketten und Infoblatt |
| «Kundenartikel-Gruppe», «Kundenartikel-Kategorie», ~~«Hersteller»~~ (entfällt, D-035) | Ordnungsbegriffe je Lagerkunde |
| «Artikel-Preismodell» | Preise je Kategorie × Distanz × Prozessschritt und Zuordnung der Schritte zu den Auftragstypen |
| «Auftrag Schnellerfassung» | Lagerauftrag in einem Schritt anlegen und das Dossier öffnen |
| Maske «Auftrag», WMS-Teil | Kundenartikel-Positionen («Möbel») mit Raum und Auftragstyp, Seriennummern je Position, Lieferschein WMS drucken und ablegen |
| Maske «Lager», WMS-Zusatz | ~~Kürzel, Masse, Paletten je Regal pflegen, Fächer generieren und löschen~~ (entfällt, D-035), Lagerplatz-Etiketten, Lagerauftrag abschliessen (A-152); Kundenartikel eines Lagerkunden mit Seriennummern von Hand ein-, um- und auslagern (Reiter «Artikel-Lagerung», 08.12.2026) |
| «Lager-Auswertungen» (neu als Maske) | die 16 Excel-Mappen als Listen mit Anzeige und Excel-Export |

### 1.2 Abgrenzung

| Gegenstand | gehört | Teil 2 liefert |
|---|---|---|
| Datenmodell, Regeln, Befehle und Abfragen der WMS-Stammdaten, Seriennummern, Lageraufträge, Preise, Historie | Teil 1 | Oberfläche gegen deren Routen (6.1); Anforderungen an die Felder (3.3) |
| Maske «Lager» (Baum, Struktur, Buchungen, Drucklisten, Inventur) | `LE` (LS, LB, LD, LN) | ~~das Menü «WMS»~~ den Knopf «Lagerplatz-Etiketten» (A-152), den Knopf «Auftrag schliessen» und – neu 08.12.2026 – die Erfassung der Handbuchung für Kundenartikel als eigene Komponente an drei Einsatzstellen (6.5; `LE` 6.7, `LE:590-595`); die Buchung von Artikeln des Moduls Artikel bleibt unverändert bei LB; kein Paket von Teil 2 ändert eine Datei von LB oder LS (die Einsatzstellen setzt der Koordinator) |
| Regeln, Befehl und Abfragen der Handbuchung der Kundenartikel (`BookWmsDesk`, Auswahllisten, Vorprüfung, Schutz vor `BookStock`) | Teil 1 (`WK` 4.12, 8.9; Paket WH) | Felder, Dialoge und Ablauf der Maske (2.12, 4.8, 5.8) |
| Materialschein-Masken, Rüst- und Lieferschein des ERP | `MS` | den Lieferschein WMS (`MS:73-74`) |
| Portal-Konto, Token, «Zugriffsberechtigung Web» | Teil 4 | in «Lagerkunde» nur die Anzeige des Zugangs und einen Knopf, der den Befehl von Teil 4 ruft |
| Scanner-Oberfläche, Barcode-Regeln (Maske «Handscanner» im Menübereich «WMS», Schlüssel `WmsScannerSetup`; Nachführung 17.12.2026: die Barcode-Regeln tragen eine Versionsmarke, Ändern und Löschen mit veralteter oder fehlender Marke gibt 409 `wms.scanner.barcode_rule_changed` «Die Regel wurde inzwischen geändert. Bitte neu laden.»; die Maske lädt die Liste neu und sperrt Ändern und Löschen, bis sie neu geladen ist; A-160) | Teil 3 | die Etiketten, die der Scanner liest (Symbologien nach `A27` 6.1) |
| Sendungsverfolgung, Excel «Tracking» (`WSQL/procedures/Esp_EXCEL_Tracking.sql`) | Teil 5 | – (die Mappe gehört nicht zu den 16 im Ordner `XS_Lager`) |
| Kundengüter, Mietkonto | `KE`, `ME` | nichts; keine gemeinsamen Daten (`KE` 3.2 Punkt 4; `GL` 4.7) |
| nicht gebaut | – | «Materialschein verbuchen» (`WCTX/Dispo:174`), Tablet/Push der Disposition, Inkasso- und Transport-Altstände (`GL` 2.1), «PNG zu Jpg», Transfer eines WMS-Auftrags (`A25` 5.7), die Dossier-Listen «Transferliste» und «offene Akonto» (ERP-Listen, `BLW/clsProject.cs:229-245`) |
| Fine Art | – | ausser Umfang (Entscheid 11.11.2026) |

---

## 2. Aufbau des Originals

### 2.1 Einstieg (Hauptmenü des WMS)

`WCTX/Dispo:110-191` [Beobachtet]: Stammdaten → «Mandant» (`:112`, an der Stelle, wo das ERP «Bereich» hat);
Stammdaten → Artikel → «Artikel», «Artikelgruppe», «Artikelkategorie», «Artikelpreise», «Artikel-Preismodell»
(`:137-142`); Geschäft → «Auftrag Schnellerfassung» direkt nach «Offerte» (`:153`), «Auftrag», «Lager» (`:168`),
«Materialschein verbuchen» (`:174`); Extra → «Zugriffsberechtigung Web» (`:186`). Eine Maske für **Hersteller gibt
es nicht**: Hersteller schreiben nur das Portal und ein Excel-Import (`WSQL/tables/tblItemManufacturer.sql:4-5`).

Die Masken «Mandant», «Artikel», «Artikelgruppe», «Artikelkategorie», «Auftrag», «Lager» tragen im WMS dieselben
Kontext-Kennungen wie im ERP (`WIDX`: `CompanyDepartment` `3ec316d8-…`, `Item` `fae290f0-…` usw.; `MJ`
`CompanyDepartment`, `Item`); nur «Artikel-Preismodell» (`d8781172-5413-48c1-bf45-b5a907555470`) und «Auftrag
Schnellerfassung» (`6654c00a-6acb-4e35-89a6-0efe0989cdaa`) gibt es nur im WMS [Beobachtet]. Folge für Helios: Die
WMS-Masken brauchen eigene Masken-Schlüssel und – ausser diesen zwei – neue Kennungen, weil der Katalog jede Kennung
nur einmal erlaubt (`MC:109`) (3.5).

Benutzer sind im WMS einem Lagerkunden zugeordnet (`tblUserCompany.intCompDepID`, 182 Zeilen, `INV`;
`WSQL/tables/tblUserCompany.sql`); dieser Wert (`%COMPANYDEPARTMENT%`) ist Vorgabe in mehreren Masken und fest im
Druck des Seriennummer-Etiketts (`BLW/clsWMS.cs:69-77`) [Beobachtet].

### 2.2 «Mandant» (`WCTX/CompanyDepartment`, Fenster 1040 × 840, `:116`; Stand 2024-09-23)

Aufbau [Beobachtet]: links 40 % das Formular «Mandant» (`:191-192`), rechts oben «Mandantenliste» (`:267-272`),
rechts unten übereinander «Sparte» (`:275-305`) und «Standort» (`:306-336`).

| Teil | Inhalt | Tabelle, Prozedur | Fundstelle |
|---|---|---|---|
| Werkzeugleiste | Neu (Menü mit «Abteilung», «Branche», «Branche» – der dritte Eintrag legt einen Standort an), Speichern, Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen; Menü Bearbeiten mit Aktualisieren, Löschen | Speichern als Methode `SaveCompanyDepartment` → `usp_COMM_SaveCompanyDepartment` | `:153-157`, `:180-189`; `:82-91`; `BLW/clsCompany.cs:25`, `:87` |
| Formular | Name; Nr./Abk. (Pflichtmarke, Nummer ganzzahlig ≥ 0); Kunde (Liste der aktiven Kunden über die Verbindung `ERP`, Anzeige Name und Kundennummer); E-mail; «alle Preise im Webshop anzeigen» (gebunden an `intPriceID`); «Token» (nur lesen) mit Knopf «Erstellen»; Mandantenname (`strText4`); Auftragsgruppe (`strText5`); Dokumentenkopf Adresse (`strText1`); Dokument AGB (`strText2`); Dokument Fusszeile (`strText3`); E-Mail für Bestätigung (gebunden an `strOtherPagesTray`); Text für E-Mail Bestätigung (`strText6`, RTF). Unsichtbar: Verzeichnisse für Dokumentvorlagen, Schacht erste Seite | `tblCompanyDepartment` (11) | `:230-264`; Kunde `:65`, `:100`, `:122`; Token `:237-239` (Zugangsdaten vorhanden); unsichtbar `:240-245`, `:256-257` |
| Mandantenliste | Name 200, Abk. 60, Nummer 80; Löschen einer Zeile speichert sofort | – | `:268-272` |
| Sparte | Name, Nummer, Bemerkungen; Leiste Neu, Blättern, Position/Anzahl, Suchfeld «Finde Nächstes» | `tblCompanyDepartmentBranch` (12) | `:276-305` |
| Standort | Name, Abk., Nummer, Bemerkungen; dieselbe Leiste | `tblCompanyDepartmentLocation` (**0**) | `:306-336`; `WSQL/tables/tblCompanyDepartmentLocation.sql:2` |

Wo die Felder sonst wirken [Beobachtet]:

| Feld | Wirkung | Fundstelle |
|---|---|---|
| `intDepNumber` | Präfix der Seriennummern (8 Stellen) und Zähler `ITEMSERIAL_<Nr>`; Rollenname im Portal | `WSQL/procedures/usp_ITEM_MakeItemSerialNo.sql:34`, `:42`; `GL` 1.1 |
| `strText5` «Auftragsgruppe» | Ort des Lagerkunden: die Scanner-Auftragsliste zeigt nur Aufträge, deren Lagerkunde denselben Ort hat wie das Feld `strOccupation` («Beruf») des Benutzers; Sonderwert `IET`; ebenso das Dashboard | `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:28-29`, `:46`, `:83`; `WSQL/procedures/usp_DASH_InitDashboard.sql:65` |
| `intPriceID` | `1` = im Portal alle Preise anzeigen | `WSQL/procedures/usp_WEBAPI_ITEM_GetItem.sql:131`, `:729` |
| `strOtherPagesTray` | Empfänger der Bestätigungs-Mail des Portals | `WSQL/procedures/usp_WEBAPI_ORDE_GetCompDepEmail.sql:24-27` |
| `strText1`, `strText3` | Kopf und Fuss des Lieferscheins WMS (in der Sprache des Kunden) | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423`, `:425` |
| `strToken`, Knopf «Erstellen» | legt über die Web-API das Master-Konto des Lagerkunden an und speichert dessen Token | `CTW/xsCompanyDepartmentManager.cs:74-195` (Zugangsdaten vorhanden) |

### 2.3 «Artikel» des WMS (`WCTX/Item`, Fenster 1120 × 840; Stand 2024-05-13)

| Teil | Inhalt | Tabelle, Prozedur | Fundstelle |
|---|---|---|---|
| Werkzeugleiste | Neu, Speichern, Drucken (Strg+P), Rückgängig…, «Filter setzen» (F4), «Filter zurücksetzen» (Umschalt+F4) | – | `:431`, `:447-448`, `:454-469` |
| Zeile «Mandant Filter» | Auswahl Lagerkunde; jede Änderung lädt Gruppen, Kategorien, Artikel und Bilder dieses Lagerkunden | `usp_ITEM_GetItemGroup`, `…GetItemCategory`, `…GetItem`, `…GetItemPicture` | `:481-482`; `:174-208` |
| Reiter «Allgemein», links «Artikel» | Bezeichnung, Artikelnr., 1. bis 4. Artikelnr., Hersteller (Liste **aller** Hersteller), Gruppe, Kategorie (des Lagerkunden), «mit Serien-Nr. Ja/Nein», Beschreibung, Aktiv, Mandant (Pflichtmarke; nur Administratoren änderbar), «mit Asset-Nr.»; unsichtbar: überschreibbar, Lieferant, Modell, Mitarbeiter Funktion, Fahrzeugtyp | `tblItem` (3'453) | `:486-550`; Hersteller ohne Lagerkunde `:65-69`; Sperre `:58` |
| rechts oben «weitere Angaben» | Farbe, Material, Besitzer, Preis (Einstandspreis), «FIFO Artikel», «Artikel mit Chargen-Nr.» | `tblItem` (WMS-Spalten) | `:564-592` |
| rechts oben Mengen | Mengeneinheit (Liste 1072), Volumen (m³), Gesamtmenge*, Mindestmenge, Kundenmenge*, Reservierte Menge*, Lagermenge*, Menge auf Palette, Menge in Box, Länge, Breite, Höhe (* gesperrt); unsichtbar: Lagerbox, «drucken auf Materialschein (leer)» | – | `:594-646`; Liste `:113-120` |
| unten «Bilder» | Bildstreifen, darunter «Bildbeschreibung» (Beschreibung, Dateiname, Datentyp) und das grosse Bild | `tblItemPicture` (2'267, 1'227 MB) | `:652-708`; `WSQL/tables/tblItemPicture.sql:2` |
| Reiter «Artikel Seriennummern» | links die Artikel (Artikelnr., Bezeichnung; Auswahl lädt ihre Seriennummern), rechts Gruppe «Seriennummer» (Anzahl 1–1000, «Hinzufügen») – **unsichtbar** –, Knopf «Serien-Nr. Abfragen», Tabelle Seriennummer, Status, Bemerkung; eine gelöschte Zeile wird gespeichert | `usp_ITEM_GetItemSerialNo`; `usp_ITEM_NewItemSerialNo` (fehlt in beiden Datenbanken) | `:710-760`; `:156-163`; `:250` |
| Reiter «Liste» | Bezeichnung, Artikelnr., Artikelgruppe, 1. Buchungskonto, «drucken auf Materialschein (leer)», überschreibbar, mit Serien-Nr., Mitarbeiter Funktion, Fahrzeugtyp | – | `:765-776` |
| Dialog «Daten filtern» | «nur aktive Artikel»; Ok, Zurücksetzen, Abbrechen | – | `:293-335`; `:140-152` |
| Dialog Seriennummer suchen | Seriennummer, «Suchen»; Treffer Artikelnr., Bezeichnung, Seriennummer, Status, Bemerkung, Datum | `usp_ITEM_GetItemSerialNo` mit `@strSerialNo` | `:340-385`; `:166-172` |
| Drucken | Dialog «Artikel Liste wählen» mit **drei** Einträgen: «Artikelinfoblatt», «Serien-Nr. Etiketten», «PNG zu Jpg»; das Artikelnummer-Etikett (Fall 2) ist programmiert, aber nicht wählbar | Methode `PrintItemLists` | `:221-235`; `RPW/dlgItemSelectPrintlist.cs:57-69`; `BLW/clsWMS.cs:28-52` |

Die Suche nach Seriennummer vergleicht genau (`=`), über **alle** Lagerkunden; die Bemerkung ist bei Status 3 «Auftrag:
‹Nr›, Kunde: ‹Name›», sonst der Lagerort; Status 0 heisst «noch nicht an Lager»
(`WSQL/procedures/usp_ITEM_GetItemSerialNo.sql:35-45`, `:59`) [Beobachtet]. Den Kundennamen liest sie aus
`tblCustomer`, das im WMS leer ist (`INV`: 0 Zeilen) – der Name bleibt leer [Abgeleitet]. Die Zustandstexte der
Listen: 0 «erfasst», 1 und 2 «eingelagert», 3 «bei Kunde», 4 «Entsorgt», 7 «Umlagerung»
(`WSQL/procedures/usp_WMS_ITEM_GetItemSerialList.sql:29-34`).

### 2.4 «Artikelgruppe», «Artikelkategorie», Hersteller

| Maske | Felder (Formular und Tabelle) | Besonderheit | Fundstelle |
|---|---|---|---|
| «Artikelgruppe» (600 × 480) | Typ (Liste 1078), Nr., Sortierung, Bestellbar, Zubehör, Lagermiete, Beschreibung, Mandant (nur Administratoren) | Die Zeile «Mandant Filter» löst die Aktion `Request` aus, die es in der Maske nicht gibt; die Liste zeigt die Gruppen **aller** Lagerkunden (Abfrage ohne Lagerkunde); eine neue Gruppe erhält den Lagerkunden des Filters | `WCTX/ItemGroup:89`, `:165-166`, `:188-209`; `:15`, `:32`, `:46-60` |
| «Artikelkategorie» (600 × 480) | Nr., Beschreibung, Mandant | wie Gruppe | `WCTX/ItemCategory:80`, `:154-155`, `:172-181` |
| Hersteller (keine Maske) | Firma, Name, Adresse 1 und 2, Ort, Kanton, PLZ, Land, Telefon, Fax, E-Mail, Web, Lagerkunde | geschrieben nur von Portal und Import | `WSQL/tables/tblItemManufacturer.sql:4-21` |

Mengen: 156 Gruppen, 61 Kategorien, 74 Hersteller (`INV`). Die Gruppenart 1 bezeichnet im WMS die Kundenartikel
(`GL` 3.1); das Kennzeichen «Zubehör» nehmen die Paletten- und Bewegungslisten aus (`IGR.IsAccessories = 0`,
z. B. `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:60`).

### 2.5 «Artikel-Preismodell» (`WCTX/ItemPriceModel`, nur WMS; Stand 2024-06-07)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Kopf | «Mandant Filter»; «Preismodell» (Auswahl); Knöpfe «Neues Preismodell», «Neuer Schritt», «Neue Distanz» | `WCTX/ItemPriceModel:263-287` |
| Raster 1 «Preise» | Spalten Kategorie × Distanz, Zeilen Prozessschritt, Wert Preis; Doppelklick auf eine Distanz: ändern (Beschreibung, Km von, Km bis) oder löschen; auf einen Schritt: umbenennen oder löschen | `CTW/xsItemPriceModel.cs:244-272`, `:432-560`; `CTW/NewDistanceDialog.cs:34-91` |
| Raster 2 «Schritte je Auftragstyp» | für die gewählte Zelle (Kategorie, Distanz): je Auftragstyp, welche Schritte gelten (Häkchen) | `CTW/xsItemPriceModel.cs:273-300`, `:358-380` |
| Raster 3 «Summe» | je Auftragstyp Σ Preis × Häkchen | `CTW/xsItemPriceModel.cs:301-325`, `:381` |
| Befehle | `usp_ITEM_GetPivotData`, `…GetPivotDataGroup`, `…GetItemPriceModel`, `…AddPriceModel`, `…EditItemPriceModelSteps`, `…EditItemPriceModelDistance`, `…SaveItemPriceModelDetail`, `…SaveItemPriceModelGroup` | `WCTX/ItemPriceModel:144-155` |

Tabellen (`INV`; Spalten `WSQL/tables/tblItemPriceModel*.sql`): Modell 4 (Beschreibung, Lagerkunde), Schritte 29
(Modell, Auftragstyp, Beschreibung), Zuordnung 20 (Schritt, Auftragstyp), Distanzen 5 (Beschreibung, Km von, Km bis,
«im Web zeigen»), Preise 32 (Modell, Kategorie, Distanz, Schritt, Preis).

### 2.6 «Auftrag Schnellerfassung» (`WCTX/OrderAdd`, nur WMS, Fenster 600 × 480, `:128`; Stand 2022-08-30)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Block «XS:Dispo» | Bereich/Sparte* (aus dem ERP), Kunde* (aktive ERP-Kunden; Wahl lädt die Dossiers), Dossier* (aktive Dossiers nach Datum zu Bereich, Sparte, Kunde), Checkliste* | `:238-247`; Befehle auf `ERP` `:114-118`; `:84-96` |
| Block «XS:Lager» | Mandant/Sparte* (Wahl lädt die WMS-Dossiers), Dossier, Checkliste* | `:248-255`; `:97-109` |
| Knopf «Auftrag erstellen» | speichert und öffnet die Maske «Dossier» mit dem WMS-Dossier | `:256`; `CTW/xsOrderAddManager.cs:75-98` |

Ablauf [Beobachtet] (`BLW/clsWMS.cs:382-530`): (1) im ERP `usp_WMS_ORDE_CreateOrder` – neuer Auftrag im gewählten
Dossier, Etappe aus der Checkliste, Sachbearbeiter fest nach Lagerkunde (8 → 252, 6 → 461, sonst 220), «extern» 220,
Kundenberater 221 (`ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:45-49`); (2) das Ergebnis als XML an
`usp_WMS_ORDE_CreateOrder` im WMS – Monatsdossier je Lagerkunde und Sparte, verglichen wird **nur der Monat**, Name
«XS:Lager Monatsdossier ‹Monat›», Benutzer 220/221 fest; Auftrag mit Verweis auf das ERP, Etappe Status 15, nicht in
der Disposition, «bereit» (`WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:63-107`, `:116-126`); (3) jeder Fehler wird
verschluckt (`BLW/clsWMS.cs:527-529`); zwei Datenbanken, keine gemeinsame Transaktion (`GL` 3.2 Weg 2).

### 2.7 «Auftrag» – WMS-Teil (`WCTX/Order`; Stand 2024-05-07)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Unterreiter der Etappe «Details/Adressen» | «Dienstleistung», «**Möbel**», «Miete» (das ERP hat an zweiter Stelle «Verkauf» und dazu Gebühren, Pauschalen) | `WCTX/Order:1877-1935`; `output/sys/XS_SYS_V250_Welti/contexts/Order.resolved.xml:2035-2096` |
| Artikel der Unterreiter | «Möbel»: WMS-Artikel (Gruppenart 1) des Lagerkunden; «Dienstleistung» und «Miete»: Artikel des ERP über die Verbindung `ERP` | `WCTX/Order:712-746`, `:1034` |
| Spalten «Möbel» | Artikel (400), Menge, Verfügbar (gesperrt), Preis, Rabatt (unsichtbar), Gesamt, Liefermenge (gesperrt), **Raum**, **Auftragstyp** (Liste 1087; im WMS 1 = Auslagern, 2 = Einlagern, 6 = «LN») | `WCTX/Order:1893-1906`, `:500-505`; `A27` 3 (Tabelle «Auftragstyp», `APP/Enums/OrderType.cs:5-6`) |
| Seriennummern | **keine** Anzeige in der Maske; die Seriennummer hängt über `intOrderDID` an der Position (Bestand und Journal) | `WSQL/tables/tblItemSerialNo.sql:13`; `WSQL/procedures/usp_WMS_ITEM_GetItemSerialJournalExcel.sql:49-51` |
| Drucken «Lieferschein WMS» | Arbeitspapier `MaterialscheinWMS.lst`: Etappe wählen; Daten `usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS` mit `@IsDelivery = 0`; Druckdialog; PDF «Lieferschein-‹Auftragsnr›.pdf» in den Temp-Ordner; Ablage im **ERP** an der Referenz-Etappe (Tabelle 64, Benutzer 1, Firma 1 fest), nur wenn eine Referenz besteht; **kein** Statusvermerk | `BLW/clsOrder.cs:1790-1898`, `:1798-1800`, `:1870`, `:1895`, `:1941-1970` (`:1955-1964`) |

Die Positionen der Gruppenart 1 spiegelt der Trigger nicht ins ERP (`WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82`);
fakturiert werden sie dort nie [Abgeleitet, `GL` 3.2 Folge 2].

### 2.8 «Lager» – WMS-Zusätze (`WCTX/Warehouse`; Stand 2024-05-07)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| «Auftrag schliessen» | Knopf im Dialog «aus Auftrag übernehmen» (Etappenliste); setzt in der angekreuzten Etappe alle Positionen der Gruppenarten 1 und 3 mit Status < 30 auf 30; ohne Rückfrage; dieselbe Aufgabe hängt auch am Speichern einer Auslagerung (Aufgaben-Kennung `ItemStorage.SaveItemRemove`) | `WCTX/Warehouse:735`, `:518-526`, `:366`, `:592`; `WSQL/procedures/usp_WARE_CloseOrderTask.sql:29-39` |
| Reiter «Artikel-Lagerung» (Handbuchung; nachgelesen 08.12.2026) | Unterreiter «Artikel einlagern / Korrekturen», «Artikel auslagern», «Artikel umlagern»; Leiste Buchungsart (Anzeige), «Einzelner Artikel hinzufügen», «aus Auftrag übernehmen», «Zurücksetzen», «Mietartikel Rücknahme»; Erfassung Bestellung (Anzeige), Artikelgruppe, Artikel\*, Menge\*, Quelle\*, Ziel\*, Beschreibung\*; Liste Artikel, Bestellung, Quelle, Ziel, Menge, Menge (Rücknahme), Beschreibung mit «Einträge entfernen»; der Knopf «Aktion» bucht die Liste; kein Valutafeld | `WCTX/Warehouse:1304-1360`; Einzelheiten `WK` 2.11 |
| «Mandant Filter» | Auswahl des Lagerkunden **im** Reiter «Artikel-Lagerung»: unter den Unterreitern (Zeile 0 des Rasters) und der Leiste (Zeile 1), in Zeile 3 direkt über «Bestellung» (Zeile 4), also über der Erfassung (nachgelesen in der Nachbesserung 08.12.2026); ein Wechsel lädt nur die Artikelliste dieses Lagerkunden, der Speicherweg ist für alle Artikel derselbe | `WCTX/Warehouse:1304-1308` (Unterreiter), `:1309-1317` (Leiste mit «Mietartikel Rücknahme»), `:1318` («Bestellung»), `:1354` (Spalte «Menge (Rücknahme)»), `:1362-1363` («Mandant Filter»), Aufgabe `:527-536` |
| Handbuchung und Seriennummern | **kein** Feld, keine Spalte und kein Dialog für Seriennummern; die drei Buchungsprozeduren ändern Bestand, Lagerjournal und (auf Auftrag) die Position, nie `tblItemSerialNo`; der Bestand darf beim Auslagern negativ werden | `WK` 2.11 (Suche nach «serial» ohne Treffer; `WSQL/procedures/usp_WARE_SaveSimpleRemoval.sql:77-80`), `WK` F-WK-31 |
| Kürzel, Masse, Paletten | in **keiner** Maske: `WCTX/Warehouse` bindet weder `strAbbr` noch `intQtyPalette`; Länge/Breite/Höhe nur bei Container und Liftvan | `WCTX/Warehouse:1221-1252`; Spalten `GL` 2.2 |
| Fächer generieren | `usp_WMS_WARE_GenerateWarehouseBin`: Fächer 01–59 × Ebenen 00 und 10, Name und Kürzel «NN-EE», Masse 80/120/180 fest, vorhandene Namen übersprungen; **ohne Aufrufer** | `WSQL/procedures/usp_WMS_WARE_GenerateWarehouseBin.sql:30-37`, `:97`, `:111`; Kopf `:9-11` |
| Fächer im Regal löschen | `usp_WMS_WARE_DeleteWarehouseBinInRack`: löscht Fächer, Zuordnungen und Freigaben hart, ohne Bestandsprüfung; **ohne Aufrufer** | `WSQL/procedures/usp_WMS_WARE_DeleteWarehouseBinInRack.sql:44-46`; Kopf `:9-11` |
| Paletten je Regal | gelesen nur von `usp_WMS_SD_WARE_GetWarehouseFloorRackBin` (Gruppierung der Fächer in Blöcke), ohne Aufrufer | `WSQL/procedures/usp_WMS_SD_WARE_GetWarehouseFloorRackBin.sql:59-61` |
| Druck «Lagerfach Etiketten» | Auswahl 6 im Druckdialog des Lagers; Ort wählen; Daten `usp_WMS_WARE_GetWarehouseBinName`: Platzcode «Kürzel Lager-Geschoss-Regal-Fach», Ebene = zwei Zeichen nach dem «-» im Fachkürzel; Vorlage `LagerortEtikettenWMS.lbl` | `RPW/dlgWarehouseSelectPrintlist_2.cs:94-95`; `BLW/clsWarehouse.cs:3374`, `:4133-4200`; `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-40` |

### 2.9 Druckvorlagen

| Vorlage | Aufruf | Daten | Inhalt | Format | Fundstelle |
|---|---|---|---|---|---|
| `MaterialscheinWMS.lst` | Auftrag → Drucken; Portal (Reservations-, Änderungs-, Auftragsbestätigung) | `usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS` | Kopf des Lagerkunden; Dossier-Nr. («Referenz / eigene»), Auftrag «‹Nr›-M‹Etappe›»; Titel «Lieferschein», wenn die Etappe in der Disposition erscheint, sonst Titel des Aufrufers; «Sachbearbeiter/Tel.:», «Auftraggeber:», «Bestellung:» (Auftragstitel); Adressen «Ladeadresse» (Art 1) bzw. «Lieferadresse»; «Wunschdatum:» («schnellstmöglich» bei heute) mit Hinweis; «Zeitrahmen:»; «Bemerkung:»; «Instruktionen:»; Tabelle Typ · Artikel · Bezeichnung · Menge, darunter «Raum:»; Unterschriften Absender · Firma · Empfänger mit «Datum - Unterschrift»; Bemerkungszeile; «Ausstelldatum», «Kontakt», «Telefon»; Legende «L = Lieferung, LN = Lieferung Neumobiliar, R = Rücknahme, E = Entsorgung, S = Service, T = Transport»; Fuss des Lagerkunden | A4 hoch | `RPT/MaterialscheinWMS.lst:176-8250`, `:8330-8331`; Daten `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423-425`, `:571`, `:736-757`; Portal `BLW/clsWMSApiAccount.cs:1102-1119` |
| `ArtikelSerienNr.lbl` | Artikel → Drucken → «Serien-Nr. Etiketten» | `usp_ITEM_LL_GetItemSerialNoLabel`: **alle Zeilen** von `xst_tmpSerialNo` (0 Zeilen; ein auskommentierter Block zeigt, dass sie von Hand gefüllt wurde) | Seriennummer | Vorlage liegt nicht vor [Unbekannt] | `BLW/clsWMS.cs:55-125`; `WSQL/procedures/usp_ITEM_LL_GetItemSerialNoLabel.sql:26-42` |
| `ArtikelNr.lbl` | nicht wählbar (Fall 2) | `usp_ITEM_LL_GetItemNoLabel` mit Lagerkunde **8 fest**: alle Artikel des Lagerkunden | Artikelnummer (Bezeichnung, Farbe, Material auskommentiert) | Vorlage liegt nicht vor | `BLW/clsWMS.cs:130-205`, `:153`; `WSQL/procedures/usp_ITEM_LL_GetItemNoLabel.sql:27-41` |
| `LagerortEtikettenWMS.lbl` | Lager → Drucken → «Lagerfach Etiketten» | `usp_WMS_WARE_GetWarehouseBinName` | oben der Platzcode als Text mit einem Pfeilbild links und rechts je nach Ebene «00» oder nicht, darunter Code 128 des Platzcodes (169 × 31 mm) (berichtigt 17.12.2026: vorher hier umgekehrt) | Etikett 200 × 65 mm, eines je Blatt | `RPT/LagerortEtikettenWMS.lbl:107-110` (Code 128 unten), `:165-168` (Text oben), `:149`, `:224`, `:240-375`, `:488-499` |
| `ArtikelInfoblatt.lbl` | Artikel → Drucken → «Artikelinfoblatt»; Dialog Artikelgruppe, Artikel, «Serien-Nr. Ja / Nein» | `usp_ITEM_LL_GetItemInfo` | PDF417 der Artikelnummer, Artikelnummer, Lagerkunde, Bezeichnung, «L / B / H», Farbe, Material, erstes Bild | A4 | `RPT/ArtikelInfoblatt.lbl:149-1068`, `:1274-1275`; `BLW/clsWMS.cs:207-318`; `RPW/dlgItemInfo.cs:100-279`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:33-68` |

### 2.10 Die 16 Excel-Mappen (`XLS:146-241`, Ordner `XS_Lager`)

Alle Mappen rufen je eine Prozedur der WMS-Datenbank mit dem Lagerkunden als ersten Parameter. «SN-Journal» =
`tblItemSerialNoJournal`, Bewegungsart 1 Einlagern, 2 Auslagern, 3 Umlagern [Beobachtet in den Prozeduren].

| Nr. | Mappe | Prozedur | Parameter | Spalten | Grundlage im Original | Fundstelle |
|---|---|---|---|---|---|---|
| L01 | Abrechnungsliste | `usp_WMS_ORDE_GetOrderStepsCost` | Lagerkunde, von, bis | Auftrag, Titel, Gebäude, je Prozessschritt eine Spalte (Menge), Datum, Betrag | Etappen im Zeitraum mit «in Disposition» = 1; Menge = grösser von bestellt und geliefert; Preis aus dem Preismodell (Kategorie, Distanz **1 fest**, Schritte des Auftragstyps) | `WSQL/procedures/usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:76-90`, `:100-160`, `:225-299` |
| L02 | Anzahl-Paletten-Detail | `usp_WMS_WARE_GetPalettePerCustomer` (`nein`) | Lagerkunde | Artikelnummer, Artikelbezeichnung, Lagerort, Menge | Seriennummern Status **1 und 2**, nur Artikel «mit Seriennummern», ohne Zubehör; je Artikel und Bestandszeile unter dem Fach eine Zeile mit der Zahl der Seriennummern | `…GetPalettePerCustomer.sql:47-65` (`:60`, `:62`, `:63`, `:64`) |
| L03 | Anzahl-Paletten-Total | dieselbe (`ja`) | Lagerkunde | Anzahl Paletten | Seriennummern Status **1**, ohne Zubehör, **ohne** Filter «mit Seriennummern»; «Anzahl Paletten» = Zahl der Gruppen Artikel × Bestandszeile unter dem Fach (dieselbe Zählweise wie der Nachtlauf, `usp_WMS_WARE_SaveInventoryHistory.sql:54-84`) | `…GetPalettePerCustomer.sql:71-95` (`:87`, `:88`, `:91-94`) |
| L04 | Anzahl-Paletten-Lagerort-Total-Datum | `usp_WMS_WARE_GetPalettePerCustomerLocationDateTotal` | Lagerkunde, Datum | Anzahl Lagerorte, Anzahl Paletten pro Artikel, Anzahl Artikel | Bestandshistorie des Tages: «Anzahl Paletten pro Artikel» und «Anzahl Artikel» sind die Summen des Nachtlaufs (`decTotalPalette`, `decTotalQty`), «Anzahl Lagerorte» die Zahl der verschiedenen Platzpfade in den Detailzeilen des Laufs | `…LocationDateTotal.sql:29-34`, `:38-43` |
| L05 | Anzahl-Paletten-Total-Datum | `usp_WMS_WARE_GetPalettePerCustomerDateTotal` | Lagerkunde, Datum | Anzahl Paletten | **Lagerjournal** (nicht Seriennummern) bis Datum, ohne Zubehör: Art 1 + am Zielfach, Art 2 − am Herkunftsfach, Art 3 + am Zielfach, wenn eines gesetzt ist, sonst − am Herkunftsfach; «Anzahl Paletten» = Zahl der Artikel-Fach-Salden > 0 an Fächern (Typ 4); Zustände spielen keine Rolle, Mengenartikel zählen je Fach | `…DateTotal.sql:27-53` (`:29-39`, `:48`, `:49`), `:55-63` (`:60`, `:63`) |
| L06 | Artikel-Anzahl | `usp_WMS_WARE_GetPalettePerCustomerDate` | Lagerkunde, Datum | Artikelnummer, Artikelbezeichnung, Menge | SN-Journal bis Datum: Zugänge (Status 1, 2) minus Abgänge (Status 3, 4) je Artikel «mit Seriennummern»; keine Palettenzahl | `…PalettePerCustomerDate.sql:46-66`, `:76-96`, `:106-133` |
| L07 | Artikel-Auslagerungen | `usp_WMS_ITEM_GetItemMoveOut` | Lagerkunde, von, bis | Artikelnummer, Artikelbezeichnung, Menge | SN-Journal Art 2, Status 3 und 4 | `…GetItemMoveOut.sql:81-102` |
| L08 | Artikel-Einlagerungen | `usp_WMS_ITEM_GetItemMoveIn` | Lagerkunde, von, bis | wie L07 | SN-Journal Art 1, Status 1 und 2 | `…GetItemMoveIn.sql:63-104` |
| L09 | Artikel-Entsorgung | `usp_WMS_ITEM_GetItemMoveOutRemoval` | Lagerkunde, von, bis | wie L07 | SN-Journal Art 2, Status 4 | `…GetItemMoveOutRemoval.sql:81-102` |
| L10 | Artikel-FalscheUmbuchungen | `usp_WMS_WARE_GetWrongRelocation` | Lagerkunde | Journalzeilen (Seriennummer, Artikel, Position, Ort, Art, Status, Bemerkung, Benutzer, Datum) | Seriennummern mit **ungerader** Zahl Umlagerungsbuchungen (Ausgang ohne Eingang) | `…GetWrongRelocation.sql:26-60` |
| L11 | Artikel-Lagerumschlag | `usp_WMS_ITEM_GetInventoryTurnover` | Lagerkunde, von, bis | Artikelnummer, Artikelbezeichnung, Lagerbestand, Auslagerungen, Lagerumschlag (%) | Umschlag = Auslagerungen ÷ Lagerbestand × 100; Bestand vor dem 3.4.2023 aus dem SN-Journal, danach aus der Historie des Vortags | `…GetInventoryTurnover.sql:28`, `:102-127` |
| L12 | Artikel-Serien-Nr-Auslagerung | `usp_WMS_ITEM_GetItemSerialJournalExcel` | Lagerkunde, von, bis, Auftrags-Nr. | Dossier-Nr, Auftrag-Nr, Bezeichnung (Etappe), Datum, Artikel, Artikel-Nr, Serien-Nr, Asset-Nr | SN-Journal Art 2 mit Position, Etappendatum im Zeitraum | `…GetItemSerialJournalExcel.sql:31-56` |
| L13 | Artikel-Serien-Nr-Status | `usp_WMS_ITEM_GetItemSerialExcel` | Lagerkunde, Auftrags-Nr., Anzeige (1 alle, 2 mit Auftrag, 3 ohne) | Artikel, Artikel-Nr, «Sierien-Nr», Asset-Nr, Status, Auftrag, Bezeichnung, Datum | letzte Ein-/Auslagerung je Seriennummer | `…GetItemSerialExcel.sql:31-69` |
| L14 | Artikel-Serien-Nr | `usp_WMS_ITEM_GetItemSerialList` | Lagerkunde | Artikelnummer, Artikelbezeichnung, Serien-Nr., Status, Menge | alle Seriennummern (Menge 1) und dazu Mengenartikel aus dem Bestand (Status «eingelagert») | `…GetItemSerialList.sql:24-68` |
| L15 | Lagerplatz-Information | `usp_WMS_WARE_GetBinInfoAll` | Lagerkunde (leer: Lagerkunden **6 und 8**; mit «alle»: alle), immer ohne **4 und 5** | ID, Lagerort, «Artikle-Nr», Serien-Nr., Bezeichnung, Mandant, «b/l/h», Farbe, Material | Seriennummern Status 1 und 2 mit Fach | `…GetBinInfoAll.sql:26-80` |
| L16 | Reservierte-Artikel | `usp_WMS_ORDE_GetItemReserved` | Lagerkunde | Auftrags-Nr., Auftragstitel, Artikel-Nr., Artikel, Reservierte Menge, Raum, Auftragstyp | Positionen Auftragstyp 1 mit Menge > 0 und Liefermenge = 0 | `…GetItemReserved.sql:24-42` |

**«Paletten» im Original: zwei Zählweisen** [Beobachtet, nachgelesen 08.12.2026; Tabelle mit allen Zeilen in `WK` 2.9].
Nachtlauf, L03 und L04 zählen aus den **Seriennummern** im Zustand 1 (Gruppen Artikel × Fach); L05 zählt aus dem
**Lagerjournal** (Salden je Artikel und Fach). Für denselben Lagerkunden und Tag sind die Zahlen verschieden: Die erste
lässt Stücke im Zustand 2 aus und zählt einen Mengenartikel höchstens einmal; die zweite kennt keine Zustände, zählt
Mengenartikel je Fach und sieht auch die Handbuchungen am Desktop, die keine Seriennummer ändern (2.8). L02 ist das
Detail zu L03 nur dem Namen nach: es zeigt die Zustände 1 und 2 und nur Artikel «mit Seriennummern» (FW-16). Helios
übernimmt beide Zählweisen mit eigenem Namen (4.9, Beispiel dort).

### 2.11 Datenfluss im Original und in Helios

```
Original                                                  Helios
--------                                                  ------
XSWMS.exe ──Verbindung Data──► XS_WMS_DATA_Welti           Oberfläche WEB/warehouse/wms/* ──► Routen api/v1/warehouse/wms/*
    │  └─Verbindung ERP──────► XS_ERP_V250_Welti (lesen)       │   Masken: Befehle und Abfragen von Teil 1 (6.1)
    │                                                          │   Druck:  OD  (Fabriken, PDF, Ablage an der Etappe)
    └─ Schnellerfassung: zuerst ERP, dann WMS                  │   Listen: OL  (Abfragen, Excel über OX)
Trigger WMS ──► ERP (Aufträge, Etappen, Positionen)        eine Datenbank: warehouse.* (Teil 1, LE), orders.*, items.*
Excel XS_Lager\*.xlsx ──direkt──► 15 Prozeduren            Listen in der Maske «Lager-Auswertungen» + Excel-Export
List & Label (.lst/.lbl) ──► Drucker / PDF / ERP-Ablage    PDF aus PrintDocument (Druckgrundlage), Ablage V-12
```

### 2.12 Aufbau im Nachbau (Anordnung wie im Original, neues Aussehen)

Bausteine aus `H/web/src/components/ui/` (`Screen`, `Split`, `SidePane`, `MainPane`, `Toolbar`, `TabBar`/`TabButton`,
`Table singleLine`, `Dialog`, `Picker`, `Pager`, `Form`, `Badge`; `LE` 8.5). Rechnung bei 1280 × 760 nach
`_auftrag-bau.md` «Oberfläche: kompakt». Der zuletzt gewählte Lagerkunde wird je Benutzer im Browser gemerkt
(Ersatz für `%COMPANYDEPARTMENT%`, Annahme).

**Lagerkunde** (Fenster des Originals 1040 × 840):

```
┌ Werkzeugleiste: Neu ▾ (Lagerkunde · Sparte · Standort) · Speichern · Aktualisieren · Löschen ────────────────────┐
│ «Lagerkunde» (Formular, 40 %)            │ «Lagerkundenliste» Name · Abk. w-16 · Nummer w-20 (geblättert)     │
│ Name                                     ├───────────────────────────────────────────────────────────────────┤
│ Nr. w-24 · Abk. w-24                     │ «Sparte»   Name · Nummer w-20 · Bemerkungen   (Leiste Neu, Suche) │
│ Kunde [Picker, Nr. und Name]             ├───────────────────────────────────────────────────────────────────┤
│ E-Mail · Bereich/Sparte (betreuend, neu) │ (Liste «Standort» entfällt, W-WM-12)                              │
│ Lagerkundenname · Standort (Ort)         │                                                                   │
│ Dokumentenkopf · AGB · Fusszeile (formatiert, je 3 Zeilen hoch, aufklappbar)                                 │
│ Zuständige des Monatsdossiers · Auftrags-Checkliste · Vorgabe-Distanz (Teil 1, neu)                          │
│ Bereich «Portal» (Teil 4, B-9): E-Mail und Text der Bestätigung · [x] alle Preise · Konten                   │
└──────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

**Kundenartikel** (1120 × 840): Kopfzeile «Lagerkunde» (Auswahl `w-72`) unter der Werkzeugleiste (Neu, Speichern,
Drucken ▾, Filter, Filter zurücksetzen, «Seriennummer suchen» F3); `TabBar` «Allgemein», «Artikel Seriennummern»,
«Liste». «Allgemein»: links 40 % «Artikel», rechts oben «weitere Angaben» und «Mengen» nebeneinander (je rund
370 px, Zahlenfelder `w-24`), rechts unten «Bilder» (Streifen mit Vorschaubildern 96 px, darunter Beschreibung links
und Bild rechts). «Artikel Seriennummern»: links Artikelliste 40 %, rechts Leiste («Etiketten drucken», «Seriennummer
suchen»), Tabelle Seriennummer `w-44` · Status `w-32` · Asset-Nr. `w-32` · gedruckt `w-14` · Bemerkung (Rest).
«Liste»: Tabelle wie Original, geblättert.

**Gruppe, Kategorie** (600 × 480): Leiste, Zeile «Lagerkunde», Formular, darunter die Tabelle. ~~Hersteller (neu) mit
den Spalten Firma, Name, Ort, Telefon, E-Mail, Web.~~ Entfällt (C-097 F-WM-9, D-035).

**Artikel-Preismodell:** Kopfzeile Lagerkunde · Preismodell · drei Knöpfe; darunter drei Raster übereinander
(Preise 50 %, Schritte je Auftragstyp 30 %, Summe 20 %); die Preiszellen sind Zahlenfelder `w-20`; Spalten über
Kategorie × Distanz blättern waagrecht im Rahmen.

**Auftrag Schnellerfassung** (600 × 480): zwei Blöcke wie im Original, «XS:Dispo» heisst «Auftrag», «XS:Lager» heisst
«Lager»; Knopf «Auftrag erstellen» rechts unten.

**Auftrag, Unterreiter «Möbel»:** Kopfzeile «Lagerkunde: ‹Name› (‹Nr.›) · Scanner: ‹Bearbeitungsstand› (‹Bearbeiter›)»;
Tabelle Artikel (Rest) · Menge `w-20` · Verfügbar `w-20` · Preis `w-24` · Gesamt `w-24` · Liefermenge `w-20` ·
Raum `w-28` · Auftragstyp `w-32` · Serien-Nr. `w-16` (zusammen rund 740 px, «Artikel» mindestens 200 px). ~~Rechts
eine Spalte «Seriennummern der Position» (280 px)~~ – entfällt (D-035, WR-M45).

**Lager, Knopf «Lagerplatz-Etiketten»** (Nachführung 17.12.2026, A-152, D-035): ~~ein Menüknopf «WMS» mit «WMS-Angaben…»,
«Fächer generieren…», «Fächer im Regal löschen…», «Lagerauftrag abschliessen…»~~; es bleibt der Knopf
«Lagerplatz-Etiketten» nach «Drucken»; «Auftrag schliessen» steht im Dialog «aus Auftrag übernehmen» (WR-M70, WR-M74).

**Lager, Reiter «Artikel-Lagerung» mit Lagerkunde** (Handbuchung der Kundenartikel; Nachführung 08.12.2026). Der Reiter
bleibt an seinem Platz und behält Unterreiter, Leiste, Erfassung in drei Zeilen, Liste und den Buchungsknopf rechts
unten, wie LB ihn gebaut hat (`WEB/warehouse/bookings/ItemStorageTab.tsx:57-61`). **Im** Reiter steht – nur mit dem
Recht `warehouse.wms.deskbookings.view` (3.5) – die Zeile «Lagerkunde» am Platz des Originals: unter Unterreitern und
Leiste, über der Erfassung (im Original «Mandant Filter» direkt über «Bestellung», 2.8; Nachbesserung 08.12.2026 –
vorher über den Unterreitern gezeichnet, was gegen «nichts wandert» verstiess). Ohne Lagerkunde erscheint der Reiter von
LB wie gebaut mit dieser einen Zeile mehr; mit Lagerkunde die Erfassung für dessen Kundenartikel:

```
┌ Unterreiter: Artikel einlagern / Korrekturen · Artikel auslagern · Artikel umlagern ───────────────────────────────────┐
│ Leiste:  ‹Buchungsart› · Einzelner Artikel hinzufügen · aus Auftrag übernehmen (nicht «umlagern») · Zurücksetzen       │
│          Valuta: heute (nur Text) · [ ] neue Seriennummern erfassen (nur «einlagern» ohne Auftrag)                     │
├ Lagerkunde [Auswahl w-72: «– (Artikel)» · Lagerkunden im Sichtbereich] (Zeile nur mit warehouse.wms.deskbookings.view) ┤
│ Zeile 1: Bestellung (Anzeige) · Artikelgruppe · Artikel*                                                               │
│ Zeile 2: Menge* w-24 · [Seriennummern… (n)] · Quelle* · Ziel*                                                          │
│ Zeile 3: Beschreibung*                                                                                                 │
├ Leiste der Liste: Einträge entfernen · «‹n› Zeilen, ‹m› markiert · ‹s› Seriennummern»                                  │
│ Liste:   [x] · Artikel · Bestellung w-32 · Quelle · Ziel · Menge w-24 · Seriennr. w-24 · Beschreibung · gültig w-8     │
│          Meldungen des Servers unter der Zeile; Seriennummern der Zeile im Dialog                                      │
└───────────────────────────────────────────────────── [Artikel einlagern | Artikel auslagern | Artikel umlagern] ──────┘
```

Unterschiede zum Reiter von LB, sonst gleiche Felder, Breiten, Reihenfolge und Bedienung (Zeilen markieren; Quelle
bzw. Ziel aus der Erfassung gilt auch für die markierten Zeilen, Quelle nur bei gleichem Artikel; ein auf «Ziel»
gezogenes Fach setzt das Ziel; ein auf die Liste gezogener Bestand legt beim Aus- und Umlagern eine Zeile an;
`ItemStorageTab.tsx:328-380`, `:687-774`): (a) kein Valutafeld (Valuta ist immer heute, `WK` WR-92); (b) kein Schalter
«Mietartikel Rücknahme» und in der Liste keine Spalte «Menge (Rücknahme)» (Kundenartikel haben kein Mietkonto; W-WM-13); (c) der Knopf «Seriennummern…» neben «Menge» und der
Schalter «neue Seriennummern erfassen»; (d) in der Liste nach «Menge» die Spalte «Seriennr.»: ein Knopf mit der
Anzahl, der den Dialog der Zeile öffnet («wählen», solange keine gewählt ist; «–» bei Mengenartikeln); «Menge» ist
nur bei Mengenartikeln in der Zeile änderbar; (e) Artikelgruppe und Artikel zeigen nur die Gruppen und die aktiven
Kundenartikel des Lagerkunden; (f) Quelle bietet die Fächer mit Bestand des Artikels, Ziel die Fächer unter
WMS-Lagerhäusern an (keine Container, keine Liftvans). Reicht die Breite nicht, blättert die Liste waagrecht in ihrem
Rahmen; nichts überlappt.

Dialog «Seriennummern» (zur Zeile der Erfassung; 560 × 520):

| Unterreiter | Inhalt |
|---|---|
| einlagern | mehrzeiliges Eingabefeld, eine Nummer je Zeile (Tastatur, Einfügen aus der Zwischenablage oder ein Handscanner als Tastatur; getrennt wird auch an Tabulator, Strichpunkt und Komma); Zähler «‹n› Nummern»; Knopf «Prüfen»; darunter die Prüfliste Nummer · Zustand · Fach · Meldung (Fehler rot, Warnung gelb); «Übernehmen» |
| auslagern, umlagern | erst nach Wahl von Artikel und Quelle: Liste der Seriennummern des Artikels an der Quelle (Nummer · Zustand) mit Häkchen, «alle» und «keine»; darüber ein Suchfeld, in das auch gescannt werden kann (eine vollständige Nummer mit Eingabetaste hakt ihre Zeile an; liegt sie nicht an der Quelle, erscheint die Meldung des Servers); Zähler «‹n› von ‹m› gewählt»; «Übernehmen» |
| Mengenartikel | der Knopf ist gesperrt mit dem Hinweis «Mengenartikel: ohne Seriennummern»; die Menge wird getippt |

Dialog «aus Auftrag übernehmen» (720 × 520): Suchfeld; Tabelle Dossier · Auftrag-Etappe («‹Nr›-M‹n›») · Datum · Kunde ·
offene Zeilen · «in Bearbeitung von»; es erscheinen nur Etappen des gewählten Lagerkunden mit offenen
Kundenartikel-Zeilen der Richtung (auslagern: Lieferung; einlagern: Rücknahme); «Übernehmen» legt je offene Zeile eine
Zeile in die Liste.

**Lager-Auswertungen** (neu): links die Liste der 16 Auswertungen (Nr. und Titel wie die Mappen, `w-72`), rechts
die Filterzeile der gewählten Auswertung (nur ihre Felder), Knöpfe «Anzeigen» und «Excel», darunter die Tabelle
(geblättert, 100 Zeilen je Seite, Summenzeile wo die Mappe eine hat) und die Hinweise der Auswertung.

---

## 3. Datenmodell für Helios

### 3.1 Grundsatz und Eigentum

Teil 2 legt **keine Tabelle** an und schreibt keine Tabelle direkt. Alle Daten gehören Teil 1 (Tabellen
`warehouse.wms_*` und die WMS-Spalten von `storage_locations`, `GL` 3.3), dem Lagerkern (`GP` 2.1: `storage_locations`,
`stock_balances`, `stock_movements`) oder den gebauten Modulen (Auftrag, Artikel, Kunde, Dossier). Teil 2 besitzt:

- die Abfragen für Druck und Listen (nur lesen) und deren Lesespeicher im Ordner `W/Infrastructure/Wms/Reports/`,
- die Dokumentfabriken (Lieferschein WMS, Etiketten, Infoblatt) und die Excel-Ausgabe,
- die Oberfläche unter `WEB/warehouse/wms/` ausser `scanner/` (Teil 3) und den Einsatzstellen in Auftrag und Lager,
- die Einstellungen `Helios:Warehouse:Wms:Desk` (3.4).

Schreibende Wirkungen aus Teil 2 gehen ausschliesslich über Befehle von Teil 1 (6.1): Druckkennzeichen der
Seriennummern, Lagerauftrag abschliessen, Fächer generieren und löschen, Handbuchung der Kundenartikel (`BookWmsDesk`). Die einzige Ablage, die Teil 2 selbst
anstösst, ist das PDF des Lieferscheins in der Dokumentablage (Port P-WD2, 6.2).

### 3.2 Gelesene Daten

| Quelle | Eigentümer | wofür | Zugriff |
|---|---|---|---|
| `warehouse.wms_clients`, `wms_client_branches` (`WK` 3.3) | Teil 1 | alle Masken (Filter), Kopf/Fuss des Lieferscheins, Listen | Leser von Teil 1 (6.1) |
| Kundenartikel = `warehouse.wms_items`, `wms_item_pictures`, `wms_files` | Teil 1 (`WK` E-1) | Etiketten, Infoblatt, Listen | `IWmsItemCatalog` (`WK` 6.6); Namen auch über `IWarehouseItemCatalog` mit dem Dekorator von Teil 1 (`WK` 6.3) |
| `wms_item_groups`, `wms_item_categories`, `wms_manufacturers` | Teil 1 | Listen (Zubehör), Infoblatt-Filter | `IWmsItemCatalog` |
| `warehouse.serial_numbers`, `serial_number_journal` | Teil 1 (`GL` E-5) | Seriennummer-Etiketten, Listen L02, L03, L06–L15, Reiter «Möbel» | Lesespeicher OL (EF über `WarehouseDbContext`, nur lesen) |
| `storage_locations` (mit Kürzel, Massen, Paletten je Regal) | LK + Spalten von Teil 1 | Lagerplatz-Etiketten, Spalte «Lagerort» | `IWarehouseTreeReader`, `LocationTree` (`LE` 8.3) |
| `stock_balances`, `stock_movements` | LK | Listen L06, L11, L14 (Bestand, Stichtag); L05 «Paletten (Lagerjournal)» | `IStockRepository`, `IStockJournalReader` (`LE` 8.3) bzw. Lesespeicher OL; L05 über `IWmsStockHistoryReader.CountJournalPalletsAsync` (`WK` 6.6) |
| Kundenartikel-Positionen `wms_order_lines` (`WK` E-2) | Teil 1 | «Möbel», Lieferschein, L01, L16 | `IWmsTaskDirectory`, `IWmsDeliveryNoteData` (`WK` 6.6) |
| `warehouse.wms_tasks` (Sperre, Bearbeitungsstand) | Teil 1 (`WK` E-3) | Kopfzeile «Möbel» | `IWmsTaskDirectory` |
| `warehouse.wms_price_models` und Teile | Teil 1 | L01 | Preisregel von Teil 1 |
| `warehouse.wms_stock_history_*` | Teil 1 | L04 (Lauf des Stichtags), L03 («Paletten (Seriennummern)» heute), Abgleich in `xslager-desk-check` (7.3) | `IWmsStockHistoryReader` (`WK` 6.6) |
| Auftrag, Etappe, Adressen, Zuständige | Auftrag | Lieferschein, L01, L12, L13, L16 | Port P-WD1 (6.2); Etappen der Listen über `IWmsTaskDirectory` (`WK` 6.6, ersetzt P-WL1) |
| Kunde, Bereich, Benutzer, Dossier | Kunde, Stammdaten, Dossier | Namen in Listen und Druck | `IWarehouseNames` (`GP` 3.1) |
| Drucklayout (Seite, Logo) | Dokumente | alle PDF | `IWarehousePrintLayoutSource` (`GP` 3.1) |

### 3.3 Felder, die die Masken brauchen (Abgleich mit Teil 1)

Die Spalte «Helios» ist der Vorschlag für die Datensätze von Teil 1; massgebend sind die Namen in
`wms-kern-entwurf.md`. «neu» = im Original nicht vorhanden. Abgleich 26.11.2026: Lagerkunde nach `WK` 3.3 und 8.3
(`WmsClientData`), Kundenartikel nach `WK` 3.4 (`WmsItemData`), Lagerort nach `WK` 3.7, Kundenartikel-Zeile nach `WK` 3.9
 und `WmsTaskLineView` (`WK` 6.6); abweichende Zeilen unten sind berichtigt.

**Lagerkunde** (`tblCompanyDepartment`, `…Branch`, `…Location`):

| Helios | Alt | Bemerkung |
|---|---|---|
| `Number` (int ≥ 0) | `intDepNumber` | Pflicht; Präfix der Seriennummern, Portal-Rolle |
| `Abbreviation` (50) | `strAbbr` | Pflicht |
| `Name` (255) | `strName` | Pflicht |
| `CustomerId` | `intCustomerID` | Kunde des Moduls Kunde |
| `Email` (255) | `strEMail` | |
| – (Teil 4) | `intPriceID` = 1 | Kennzeichen «alle Preise im Webshop» führt Teil 4 (`wms_portal_client_settings.show_item_prices`), gezeigt im Bereich «Portal» (B-9; FW-09) |
| `DisplayName` | `intText4_tx_key` «Mandantenname» | Text |
| `OrderGroup` (`WK` 3.3) | `intText5_tx_key` «Auftragsgruppe» | Beschriftung neu «Standort (Ort)»; Filter der Scanner-Auftragsliste (WR-M04) |
| `DocumentHeader`, `Terms`, `DocumentFooter` | `intText1_tx_key`, `…2…`, `…3…` | formatierter Text; Sprachen wie das Textsystem von Teil 1 |
| – (Teil 4) | `strOtherPagesTray` | Empfänger der Portal-Bestätigung (FW-09): `confirmation_recipients` von Teil 4, Bereich «Portal» |
| – (Teil 4) | `intText6_tx_key` (RTF) | `confirmation_text` von Teil 4 (Übernahme `portal-settings`), Bereich «Portal» |
| `DepartmentId`, `BranchId`, `ResponsibleUserId`, `ConsultantUserId`, `SalesUserId`, `OrderChecklistId`, `DefaultDistanceId` (neu, `WK` 3.3) | – | betreuender Bereich mit Sparte, Zuständige des Monatsdossiers, Auftrags-Checkliste, Vorgabe-Distanz; Drucklayout und Sichtbereich; Pflicht nach `WK` WR-01 |
| `Branches[]` `(Id, Number, Abbreviation, Name, Notes)` (`WK` `WmsClientBranch`) | `tblCompanyDepartmentBranch` (12) | Beschriftung «Sparte» wie im Original |
| – | `tblCompanyDepartmentLocation` (0) | entfällt (W-WM-12): Tabelle des ERP-Schemas für die Disposition, im WMS leer; Teil 1 hat keinen Datensatz |
| Portal: `HasMasterAccount`, `MasterAccountEmail`, `State` | `strToken` (Zugangsdaten vorhanden) | Teil 4 liefert nur den Zustand, nie ein Token |

**Kundenartikel** (`wms_items` mit Bildern, `WK` 3.4; die Verweise auf `ItemDefinition.cs` nennen nur die Herkunft der Felder):

| Helios | Alt | Bemerkung |
|---|---|---|
| `ClientId` | `tblItem.intCompDepID` | Pflicht |
| `Name`, `Number`, `Number1`–`Number4`, `Description` | `strItemDescr` (Text 1), `strItemNo`, `strItemNo1`–`4`, `strItemText` | Artikel (`H/src/Modules/Helios.Modules.Item/Helios.Modules.Item.Domain/Items/ItemDefinition.cs:164-204`) |
| `GroupId`, `CategoryId`, `UnitNumber`, `Volume`, `MinQuantity`, `QuantityOnPallet`, `PurchasePrice`, `HasSerialNumbers`, `IsActive` | `intItemGrpID`, `intItemCatID`, `intUnit`, `decVolume`, `decQtyMin`, `decQtyOnPalette`, `decPurchasePrice`, `IsSerialNo`, `IsActive` | Artikel (`ItemDefinition.cs:207-279`) |
| `ManufacturerId` | `intManufacturerID` | Hersteller des Lagerkunden (Artikel führt Hersteller nur als Text, `ItemDefinition.cs:222`) |
| `HasAssetNumber`, `IsFifo`, `IsLot`, `Color`, `Material`, `Owner`, `QuantityPerBox`, `LengthCm`, `WidthCm`, `HeightCm` | `IsAsset`, `IsFIFOItem`, `IsLotItem`, `strColor`, `strMaterial`, `strOwner`, `decQtyInBox`, `decLength`, `decWidth`, `decHeight` | Profil; Masseinheit [Unbekannt], Annahme cm (Generator setzt 80/120/180 für Fächer, `WSQL/procedures/usp_WMS_WARE_GenerateWarehouseBin.sql:35-37`) |
| `TotalQuantity`, `QuantityAtCustomer`, `ReservedQuantity`, `StockQuantity` | `decQtyTotal`, `decQtyAtCustomer`, `decQtyReserved`, `decQtyOnStock` | berechnet, nur lesen |
| `Pictures[]` `(Id, FileName, ContentType, Description, Sort, Size)` | `tblItemPicture` | Inhalt über eigene Route; erstes Bild = Vorschaubild (WR-M14) |
| Seriennummer `(Id, SerialNumber, AssetNumber, Status, StatusText, Remark, IsPrinted, LocationPath, OrderNumber)` | `tblItemSerialNo`, letzte Journalzeile | nur lesen (WR-M15) |

**Gruppe** `(Id, ClientId, TypeNumber, Number, Sort, IsOrderable, IsAccessory, IsWarehouseRent, Name)`;
**Kategorie** `(Id, ClientId, Number, Name)`; **Hersteller** `(Id, ClientId, Company, Name, Address1, Address2,
PostalCode, City, State, CountryId, Phone, Fax, Email, Web)` – je wie `WCTX/ItemGroup:188-209`,
`WCTX/ItemCategory:172-181`, `WSQL/tables/tblItemManufacturer.sql:4-21`.

**Preismodell** `PriceModel(Id, ClientId, Name)`, `Step(Id, ModelId, OrderType, Name)`, `Distance(Id, ClientId, Name,
KmFrom, KmTo, IsShownInPortal)`, `StepAssignment(StepId, OrderType)`, `Price(ModelId, CategoryId, DistanceId, StepId,
Amount)` (Spalten `WSQL/tables/tblItemPriceModel*.sql`).

**Lagerort** (Spalten von Teil 1 an `storage_locations`, `WK` 3.7): `abbreviation` (je Ebene Lager, Geschoss, Regal,
Fach), `bin_length_cm`, `bin_width_cm`, `bin_height_cm` (Fach), `pallet_capacity` (Regal), `is_wms_warehouse` am
Lagerhaus (Kennzeichen «WMS-Lagerhaus»).

**Kundenartikel-Position** (Reiter «Möbel»): `(LineId, TaskId, ItemId, ItemNumber, ItemName, Quantity,
AvailableQuantity, UnitPrice, Amount, DeliveredQuantity, Room, OrderType, Status, SerialCount, Version)`; Seriennummer
je Position `(LineId, SerialNumberId, SerialNumber, AssetNumber, Status, BookedAt)`.

### 3.4 Einstellungen `Helios:Warehouse:Wms:Desk` (in `src/Helios.Api/appsettings.json`, Koordinator)

| Schlüssel | Vorgabe | Herkunft |
|---|---|---|
| `Labels:Serial:WidthMm`, `HeightMm` | 100, 50 | Annahme (Vorlage fehlt; PDF entschieden 08.12.2026, die Masse bei der Abnahme bestätigen, F-WM-1) |
| `Labels:Item:WidthMm`, `HeightMm` | – | entfällt mit dem Artikelnummer-Etikett (C-097, D-035) |
| `Labels:Bin:WidthMm`, `HeightMm` | 200, 65 | `RPT/LagerortEtikettenWMS.lbl:495-496` |
| `Labels:MaxPerPrint` | 2'000 | Annahme (WR-M65) |
| `Reports:MaxExportRows` | 100'000 | Annahme (grösste Liste L14/L15 rund 38'000 Zeilen, `INV`) |
| `Reports:PageSize` | 100 | Annahme |
| `Reports:ExportCommandTimeoutSeconds` (Nachführung 17.12.2026) | 600 (zulässig 30–3'600) | Frist der SQL-Befehle des Excel-Exports der Lager-Auswertungen; die Seite behält die Frist des Hosts (A-162). Die Oberfläche wartet bei Seite und Export 10 min statt 30 s (A-158); der vorgeschaltete Server (IIS) muss 10 min zulassen (Betrieb) |
| `DeliveryNote:StoreAtTaskByDefault` | `true` | wie Original (WR-M57) |

### 3.5 Masken, Schlüssel und Rechte

Rechte entstehen aus dem Präfix der Maske mit `.view`, `.edit`, `.delete` und den Zusatzrechten (`MC:131-173`,
`:90-96`). Ein Recht ohne Maske lässt sich in der «Zugriffsberechtigung» nicht vergeben; darum hängen die WMS-Zusätze
der Maske «Lager» als Zusatzrechte an deren Maske `Warehouse` (Präfix `warehouse.stock`, `GP` 4.7). Ein Zusatzrecht
folgt aber immer aus einem Schalter derselben Maske («Ändern» oder «Löschen», `MC:93-101`, `:164-170`) und trennt
deshalb keine Benutzergruppen innerhalb der Maske. Wo es diese Trennung braucht – bei der Handbuchung der Kundenartikel
–, steht ein eigener Schlüssel **ohne Menüeintrag** im Katalog (`WmsDeskBooking`; Muster `WmsScanner`, Teil 3 8.8;
Nachbesserung 08.12.2026). Masken ohne Menüplatz zeigt die «Zugriffsberechtigung» am Schluss ihrer Liste
(`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Access/AccessSupport.cs:88-106`).

| Schlüssel | Titel | Menüplatz (`MJ`) | `legacyContextId` | Präfix | Zusatzrechte |
|---|---|---|---|---|---|
| `WmsClient` | Lagerkunde | ~~Stammdaten, nach «Bereich»~~ WMS (Hauptmenü zwischen «Geschäft» und «Extra», A-150), erster Eintrag | neu (Kontext «Mandant» hat die Kennung von «Bereich») | `warehouse.wms.clients` | – |
| `WmsItem` | Kundenartikel | ~~Stammdaten → Artikel, nach «Artikelpreise»~~ WMS → Artikel (A-150) | neu | `warehouse.wms.items` | – |
| `WmsItemGroup` | Kundenartikel-Gruppe | WMS → Artikel, danach | neu | `warehouse.wms.itemgroups` | – |
| `WmsItemCategory` | Kundenartikel-Kategorie | WMS → Artikel, danach | neu | `warehouse.wms.itemcategories` | – |
| ~~`WmsManufacturer`~~ | ~~Hersteller~~ | entfällt (C-097 F-WM-9, D-035): keine Maske; das Recht `warehouse.wms.manufacturers` bleibt für Teil 1 | neu (keine Maske im Original) | `warehouse.wms.manufacturers` | – |
| `ItemPriceModel` | Artikel-Preismodell | WMS → Artikel, danach (A-150; im Original nach «Artikelpreise», `WCTX/Dispo:142`) | `d8781172-5413-48c1-bf45-b5a907555470` | `warehouse.wms.pricemodels` | – |
| `OrderAdd` | Auftrag Schnellerfassung | WMS, nach «Artikel» (A-150; im Original nach «Offerte», `WCTX/Dispo:153`) | `6654c00a-6acb-4e35-89a6-0efe0989cdaa` | `warehouse.wms.quickorders` | – |
| `WmsReports` | Lager-Auswertungen | WMS, nach «Auftrag Schnellerfassung» (A-150); danach «Zugriffsberechtigung Web» (Teil 4) und «Handscanner» (Teil 3) | neu | `warehouse.wms.reports` | – |
| `Warehouse` (besteht, `LE`) | Lager | – | – | `warehouse.stock` | `.wmsbins` (Ändern: WMS-Angaben, Fächer generieren), `.wmsbinsdelete` (Löschen: Fächer löschen) – beide nur noch für die Server-Routen von Teil 1, ohne Oberfläche (D-035); `.wmsclosetask` (Ändern: «Auftrag schliessen» im Dialog «aus Auftrag übernehmen», A-152). Das am 08.12.2026 vorgesehene Zusatzrecht `.wmsbook` ist gestrichen (Nachbesserung: es folgte aus «Ändern» und trennte nichts); an seiner Stelle die Zeile darunter |
| `WmsDeskBooking` (Nachbesserung 08.12.2026) | Lager: Kundenartikel buchen | **kein Menüeintrag** (nur Rechte) | neu | `warehouse.wms.deskbookings` | – («Anzeigen»: Zeile «Lagerkunde», Auswahllisten und Vorprüfung im Reiter «Artikel-Lagerung»; «Ändern»: buchen; je zusätzlich zum Recht der Maske «Lager»; `WK` 4.9, WR-99, VW-6) |
| `Order` (besteht) | Auftrag | – | – | `order.orders` | Reiter «Möbel» mit `.edit`, Lieferschein WMS mit `.view` |

Neue Kennungen erzeugt der Koordinator einmal fest (keine Laufzeit-GUID). Die Konstanten der Präfixe für die
Masken legt Teil 1 an (die Befehle prüfen sie); die Rechte für Druck und Listen legen OD und OL in ihren Ordnern an
(8.3, 8.4).

### 3.6 Was aus Lager, Kundenlager und Mietkonto wiederverwendet wird

| Baustein | aus | Verwendung in Teil 2 |
|---|---|---|
| `IWarehouseNames`, `IWarehouseItemCatalog`, `IWarehousePrintLayoutSource` (`GP` 3.1) | LK | Namen, Artikeltexte, Seitenformat und Logo der PDF |
| `IWarehouseTreeReader`, `LocationTree`, Pfad (`LE` 8.3) | LK | Platzcode und Lagerort-Pfad in Etiketten und Listen |
| `WarehouseAccess.GetScopeAsync` (`GP` G-W09) | LK | Sichtbereich der Lagerorte in Etiketten und Listen |
| `SearchLocationOptions` (`LE` 6.5) | LS | Ortsauswahl «Lagerplatz-Etiketten» |
| `WarehousePage.tsx`, `WarehouseNodeRef`, `WarehouseDrop` (`LE` 8.5) | LS | Einsatzstelle des Menüs «WMS» und der Hülle um den Reiter «Artikel-Lagerung» (6.5) |
| Dialog «aus Auftrag übernehmen» (`LE` 8.4 «L3», `ListIssueTasks`) | LB | Einsatzstelle «Auftrag schliessen» |
| Reiter «Artikel-Lagerung»: `ItemStorageTab`, `ItemStorageTabProps` (`WEB/warehouse/bookings/ItemStorageTab.tsx:63-70`, `:193`) | LB | eingebettet in die Hülle `WmsItemStorageSwitch` (8.6); einzige Ergänzung, eingetragen vom Koordinator: die optionale Eigenschaft `filterRow` für die Zeile «Lagerkunde» (6.5, 8.8; Nachbesserung 08.12.2026). Ohne Lagerkunde erscheint er wie gebaut, mit dieser Zeile unter der Leiste |
| aus `WEB/warehouse/bookings/bookingsApi.ts` nur gelesen: `BookingMode` (`:8`), `bookingModeTitles` (`:14`), `maxBookingLines` (`:21`), `descriptionMaxLength` (`:39`), `parseQuantity` (`:202`), `defaultDescription` (`:211`) | LB | Unterreiter, Titel des Buchungsknopfs, Grenzen und vorbelegte Beschreibung der Handbuchung der Kundenartikel sind dieselben wie bei LB |
| nicht wiederverwendet: die Zielauswahl von LB (`bookingsApi.targets`, Arten [4, 5, 6], `bookingsApi.ts:187-188`) und die Artikelauswahl des Moduls Artikel (`:176-185`) | LB | die Handbuchung der Kundenartikel liest Ziele, Quellen und Artikel über die Abfragen von Teil 1 (`ListWmsDeskTargets`, `ListWmsDeskSources`, `ListWmsDeskItems`; 6.1), damit nur Fächer unter WMS-Lagerhäusern und nur Kundenartikel des Lagerkunden erscheinen |
| `WarehouseListKind.BinLabels` (`LE` 8.4 «L6») | LD | bleibt für Fächer ohne WMS-Kürzel; WMS-Fächer drucken die Etikette dieses Entwurfs (A-WM-09) |
| Kundenlager, Mietkonto | `KE`, `ME` | nichts (keine gemeinsamen Daten) |

---

## 4. Regeln

Prüfen tut der Server (`_auftrag-bau.md` Regel 7). Regeln, die Daten ändern, setzt Teil 1 in seinen Befehlen um;
sie stehen hier, weil die Maske sie zeigen und vorab prüfen muss (Meldung am Feld). Vermutete Fehler des Originals
mit Berichtigung in 4.11.

### 4.1 Lagerkunde

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M01 | Nummer Pflicht, ganzzahlig > 0 (`WK` WR-01), je Mandant von Helios eindeutig (neu: das Original prüft nicht, die Nummer ist aber Seriennummer-Präfix und Portal-Rolle); Abk. und Name Pflicht | Pflichtmarke `WCTX/CompanyDepartment:232`, Prüfer `:233`; `WSQL/procedures/usp_ITEM_MakeItemSerialNo.sql:34`, `:42` |
| WR-M02 | Kunde aus den aktiven Kunden; ein bestehender Verweis auf einen inaktiven Kunden bleibt sichtbar (gekennzeichnet) | `WCTX/CompanyDepartment:65`; Annahme |
| WR-M03 | «alle Preise im Webshop anzeigen» ist ein Kennzeichen des Lagerkunden; Wirkung im Portal (Teil 4); gepflegt im Bereich «Portal» von Teil 4 (B-9, Abgleich 26.11.2026) | `WSQL/procedures/usp_WEBAPI_ITEM_GetItem.sql:131`, `:729` |
| WR-M04 | «Standort (Ort)» (alt «Auftragsgruppe») ist der Ort, den die Scanner-Auftragsliste mit dem Ort des Benutzers vergleicht; die Maske zeigt den Hinweis «wirkt auf die Auftragsliste der Scanner»; die Regel selbst gehört Teil 1/3 | `WSQL/procedures/usp_WMS_SD_ORDE_GetOrderList.sql:28-29`, `:46`, `:83` |
| WR-M05 | E-Mail und «E-Mail für Bestätigung»: gültige Adressen (mehrere mit «;» getrennt, Annahme); der Text der Bestätigung ist formatierter Text (`docs/druck/formatierte-texte.md`) | `WSQL/procedures/usp_WEBAPI_ORDE_GetCompDepEmail.sql:24-27` |
| WR-M06 | Dokumentenkopf und Fusszeile gehen in Kopf und Fuss des Lieferscheins WMS (WR-M55); AGB wird gepflegt; der Lieferschein WMS liest sie nicht (nur Text 1 und 3); wer sie sonst liest, klärt Teil 4 (Portal) [Unbekannt] | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:423-425` |
| WR-M07 | Sparte: Name Pflicht, Nummer ganzzahlig > 0, je Lagerkunde eindeutig (`WK` WR-03); die Liste «Standort» entfällt (W-WM-12) | `WCTX/CompanyDepartment:285-287`, `:315-318` |
| WR-M08 | Löschen eines Lagerkunden, einer Sparte oder eines Standorts nur ohne Verweise (Kundenartikel, Aufträge, Bestände, Portalkonten); sonst Meldung mit Anzahl (Teil 1) | FW-10 |
| WR-M09 | Kein Token in der Maske; «Portal-Konto anlegen» ruft den Befehl von Teil 4 und ist nur sichtbar, wenn Teil 4 ihn anbietet (`capabilities`) | `CTW/xsCompanyDepartmentManager.cs:101-195` (Zugangsdaten vorhanden); `GL` 4.5 |

### 4.2 Kundenartikel

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M10 | Lagerkunde Pflicht; vorbelegt mit dem Lagerkunden der Kopfzeile; **nach dem Anlegen nicht änderbar** (Auftraggeber 15.12.2026, A-139; Kern WR-10): die Maske zeigt das Feld nur an und meldet beim Versuch `wms.item.client_change_not_allowed`; einen falsch zugeordneten Artikel löschen und neu anlegen. Original: nur mit dem Recht Administrator und nur ohne Bestand und Seriennummern änderbar | `WCTX/Item:14`, `:58`, `:548-549` |
| WR-M11 | Gruppe, Kategorie und Hersteller nur desselben Lagerkunden (das Original zeigt alle Hersteller, FW-08) | `WCTX/Item:174-191`, `:65-69` |
| WR-M12 | Gesamtmenge, Kundenmenge, Reservierte Menge und Lagermenge sind berechnet und gesperrt | `WCTX/Item:616-631` (Felder mit `enabled="false"`) |
| WR-M13 | Volumen 0–10'000, übrige Mengen und Masse ≥ 0 mit zwei Stellen | Prüfer `Number.Min0.Max10000`, `Number.Min0` (`WCTX/Item:619`, `:621-641`) |
| WR-M14 | Bilder: JPEG, PNG, GIF, BMP (`WK` WR-16), höchstens 10 MB je Bild (Annahme; heute rund 0,5 MB im Mittel, 1'227 MB / 2'267); das erste Bild der Reihenfolge ist das Vorschaubild für Infoblatt, Scanner und Portal; Reihenfolge änderbar (neu) | `WSQL/tables/tblItemPicture.sql:2`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:51` |
| WR-M15 | Reiter «Artikel Seriennummern» nur lesen: keine neue Seriennummer und kein Löschen in dieser Maske (Seriennummern entstehen beim Erfassen am Scanner, Teil 1/3, oder beim Einlagern in der Maske «Lager» mit dem Schalter «neue Seriennummern erfassen», WR-M77; Zustand und Ort ändert nur eine Buchung) | `WCTX/Item:740`, `:757`; FW-04, FW-05 |
| WR-M16 | «Seriennummer suchen»: ganze Nummer oder Anfang (mindestens 4 Zeichen, neu), über die Lagerkunden im Sichtbereich; Treffer Artikelnr., Bezeichnung, Seriennummer, Status, Bemerkung (bei «bei Kunde» Auftrag und Kunde, sonst Lagerort), Datum; Doppelklick öffnet den Artikel im Reiter «Artikel Seriennummern» | `WSQL/procedures/usp_ITEM_GetItemSerialNo.sql:35-45`, `:59`; `WCTX/Item:374-379` |
| WR-M17 | Zustandstexte einheitlich aus Teil 1: 0 «erfasst», 1 und 2 «eingelagert», 3 «bei Kunde», 4 «entsorgt», 7 «Umlagerung» (5 und 6 nach Teil 1) | `WSQL/procedures/usp_WMS_ITEM_GetItemSerialList.sql:29-34`; `GL` 4.2 |
| WR-M18 | Filter «nur aktive Artikel» wie Original; Vorgabe aus | `WCTX/Item:140-152`, `:293-335` |
| WR-M19 | Drucken bietet: «Artikelinfoblatt», «Seriennummer-Etiketten» (die zwei Einträge, die XS:Lager anbietet und nutzt); «Artikelnummer-Etiketten» entfällt (C-097, D-035; FW-02, WR-M61), der Reiter «Liste» hat deshalb keine Markierung; «PNG zu Jpg» entfällt | `RPW/dlgItemSelectPrintlist.cs:57-69`; W-WM-02; `WEB/warehouse/wms/items/ItemPrintMenu.tsx` |

### 4.3 Gruppe, Kategorie, Hersteller

(Hersteller als Maske entfällt, C-097 F-WM-9, D-035; WR-M11 gilt für die Auswahl im Kundenartikel.)

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M20 | Je Lagerkunde: die Liste zeigt nur die Einträge des gewählten Lagerkunden (berichtigt, FW-07); ein neuer Eintrag erhält ihn | `WCTX/ItemGroup:15`, `:165-166`; `WCTX/ItemCategory:154-155` |
| WR-M21 | Gruppe: Typ Pflicht (Liste 1078), Beschreibung Pflicht, Sortierung ganzzahlig; Kennzeichen Bestellbar, Zubehör, Lagermiete; «Zubehör» nimmt die Artikel aus den Paletten- und Bewegungslisten | `WCTX/ItemGroup:188-198`; `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:60` |
| WR-M22 | Kategorie: Nr. und Beschreibung; die Kategorie ist Achse des Preismodells | `WCTX/ItemCategory:172-175`; `WSQL/tables/tblItemPriceModelDetail.sql` |
| WR-M23 | ~~Hersteller (neu als Maske): Firma oder Name Pflicht, Land aus der Länderliste, E-Mail und Web geprüft~~ – **entfällt** (C-097 F-WM-9, D-035; Nachführung 17.12.2026): keine Maske «Hersteller»; wie im Original pflegt sie das Kundenportal (Teil 4 WR-P35), die Entität bleibt in Teil 1 | `WSQL/tables/tblItemManufacturer.sql:4-21` |
| WR-M24 | Löschen nur unbenutzt (Teil 1); Lagerkunde des Eintrags nur mit Recht Administrator änderbar | `WCTX/ItemGroup:32`; `WCTX/ItemCategory:32` |

### 4.4 Artikel-Preismodell

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M25 | Preismodell je Lagerkunde; Name Pflicht | `WSQL/tables/tblItemPriceModel.sql`; `CTW/xsItemPriceModel.cs:95-115` |
| WR-M26 | Prozessschritt je Modell mit Auftragstyp (Liste 1087) und Name; umbenennen und löschen (mit Rückfrage, löscht die Preise des Schritts, Teil 1) | `CTW/xsItemPriceModel.cs:145-170`, `:509` |
| WR-M27 | Distanz: Name, Km von ≤ Km bis, ≥ 0 (`WK` WR-70); Überschneidungen nur als Hinweis (neu, Annahme); «im Portal zeigen» | `CTW/NewDistanceDialog.cs:34-91`; `WSQL/tables/tblItemPriceModelDistance.sql` |
| WR-M28 | Preis je Kategorie × Distanz × Schritt ≥ 0, zwei Stellen; leere Zelle = kein Preis | `WSQL/tables/tblItemPriceModelDetail.sql` |
| WR-M29 | Zuordnung «Schritte je Auftragstyp» je Zelle; Summe je Auftragstyp = Σ (Preis × zugeordnet), nur Anzeige | `CTW/xsItemPriceModel.cs:358-381` |

### 4.5 Auftrag Schnellerfassung

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M30 | Pflicht: Bereich/Sparte, Kunde, Dossier, Checkliste, Lagerkunde; Sparte des Lagerkunden, wenn der Lagerkunde Sparten hat | Pflichtmarken `WCTX/OrderAdd:238`, `:241`, `:243`, `:245`, `:249`, `:254` |
| WR-M31 | Kunde = Kunde des Lagerkunden (nur Anzeige, A-152); Dossiers: offene Dossiers des Kunden in Bereich und Sparte (wie `@IsActiveByDate = 1`). Nachführung 17.12.2026 (A-158): die Auswahl lädt schon mit der Wahl des Lagerkunden, ohne Suchtext, über `GET project/dossiers/options` mit `customerId` (Kunden-Id, nicht der Name) und `branchId` (Dossiers ohne Sparte bleiben wählbar); eine Seite von 50 nach Nummer absteigend; gibt es mehr, steht darunter «Weitere Treffer – Suche eingrenzen.», ein Suchtext grenzt ein. Beim Anlegen prüft der Server, dass ein gewähltes Dossier zum Kunden des Lagerkunden gehört: Regel `wms.order.dossier_not_of_customer` «Das Dossier gehört nicht zum Kunden des Lagerkunden.» (Original: nur der Filter der Maske, ohne Grenze) | `WCTX/OrderAdd:84-96`; `ESQL/procedures/usp_PROJ_GetProjectList.sql:251-255`; `WEB/warehouse/wms/orders/orderAddApi.ts`; `W/Application/Wms/Orders/WmsOrderService.cs` |
| WR-M32 | Das Original verlangt zusätzlich ein WMS-Dossier (frei; leer = Monatsdossier) und eine WMS-Checkliste. In einer Datenbank gibt es ein Dossier und eine Checkliste je Auftrag: die Felder entfallen (A-WM-04); bietet Teil 1 das Monatsdossier an (`GL` 4.2), darf «Dossier» leer bleiben und die Maske zeigt «leer = Monatsdossier des Lagerkunden» | `WCTX/OrderAdd:248-255`; `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:63-107` |
| WR-M33 | Ein Befehl, eine Speicherung (Teil 1); Fehler werden angezeigt, nichts wird halb angelegt | FW-11 |
| WR-M34 | Sachbearbeiter ist der angemeldete Benutzer, Zuständige aus dem Dossier (Regel des Auftrags); keine festen Benutzer | `ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:45-49` |
| WR-M35 | Nach Erfolg öffnet Helios die Maske «Dossier» mit dem Dossier (wie Original); die Meldung nennt die Auftragsnummer mit Sprung in «Auftrag» (neu) | `CTW/xsOrderAddManager.cs:75-98` |

### 4.6 Auftrag, WMS-Teil

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M40 | Der Unterreiter «Möbel» erscheint nur bei Aufträgen mit WMS-Teil (Lagerauftrag nach Teil 1) und dort an zweiter Stelle nach «Dienstleistung» (Platz von «Verkauf» im ERP) | `WCTX/Order:1881-1906` |
| WR-M41 | Artikel-Auswahl: aktive Kundenartikel des Lagerkunden des Auftrags | `WCTX/Order:712-722` |
| WR-M42 | Spalten wie Original; «Liefermenge» schreibt nur der Buchungsdienst (Teil 1/3). **«Verfügbar»** (Nachführung 17.12.2026, A-157, A-162) liefert der Server je Zeile mit der Etappe (`GET warehouse/wms/tasks/{taskId}`, Feld `available`): Bestand des Kundenartikels minus Reservierung der **anderen** Zeilen (`WK` WR-62: offener Rest der Auslagerungen, Stand < 25; der eigene offene Rest zählt nicht). Bestand bei Mengenartikeln nur unter Lagerhäusern ohne «Reparatur», in jeder Tiefe (bis 5 Vorfahren, also auch in Containern und Liftvans unter einem Fach; ohne Lagerhaus darüber, «nicht im Lager», zählt nichts), bei Artikeln mit Seriennummern an allen Orten; die Maske «Kundenartikel» zeigt weiter den Bestand aller Orte. Fehlt der Wert, zeigt die Zelle «–», nie eine eigene Rechnung. Die **Dauer** der Zeile (vom Portal gesetzt, alt `decHRPeriod`) kommt mit der Zeile und geht beim Ändern unverändert zurück; sie bleibt erhalten | `WCTX/Order:1897`, `:1903`; `GL` 4.2; `WSQL/procedures/usp_ORDE_GetOrderDetail.sql:81`, `WSQL/functions/udf_ITEM_GetItemStockQty.sql:37-52`; `W/Application/Wms/Orders/WmsOrderQueries.cs` (`IWmsAvailableStock`, `WmsLineAvailability`); `WEB/warehouse/wms/orders/wmsOrderRules.ts` (`availableCell`) |
| WR-M43 | Auftragstyp Pflicht (Liste 1087), Vorgabe 1 «Lieferung/Auslagern»; Raum frei (100 Zeichen, Annahme) | `WCTX/Order:1904-1905`, `:500-505` |
| WR-M44 | Bearbeiten nur, wenn die Etappe bearbeitbar ist (Status 15–24, Auftrag R-36) und der Scanner sie nicht in Bearbeitung hat (Teil 1 E-3); sonst nur lesen mit Hinweis «in Bearbeitung durch ‹Benutzer›» | `EXT` (`TaskTabProps.taskStatus`); `GL` 3.2 Folge 1 |
| WR-M45 | ~~«Seriennummern der Position» (neu): die über das Journal mit der Position verbundenen Seriennummern (Ein- und Auslagerung), mit Nummer, Asset-Nr., Status und Zeitpunkt; nur lesen~~ – **entfällt** (C-097, D-035; Nachführung 17.12.2026): keine Spalte und kein Bereich «Seriennummern der Position» im Auftrag; die Seriennummern einer Auslagerung zeigt die Liste L12 | `WSQL/tables/tblItemSerialNo.sql:13`; `WSQL/procedures/usp_WMS_ITEM_GetItemSerialJournalExcel.sql:49-51` |
| WR-M46 | Kundenartikel-Positionen werden nicht fakturiert (Teil 1 E-2); Preis und Gesamt sind Angaben zur Abrechnung des Lagerkunden; die Fusszeile des Reiters zeigt «nicht fakturiert» | `WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82` |
| WR-M47 | «Lieferschein WMS» in der Werkzeugleiste nur bei Aufträgen mit WMS-Teil; Etappe = gewählte Etappe, sonst Auswahl | `BLW/clsOrder.cs:1793` |
| WR-M48 | **Kontakt und Kostenstelle im Auftragskopf** (neu 17.12.2026, A-161): Kontakt und Kostenstelle eines Lagerauftrags stehen wie im Original im Kopf des Auftrags (Kontakt 1, Telefon 1, Mobile, E-Mail, interne Kostenstelle mit 50 Zeichen) und zusätzlich in den Portaldaten (bis 200 Zeichen). Speichert die Maske «Auftrag» einen geänderten Kopf (Titel, Datum, Referenz, Kontakt, Kostenstelle), führt der Server die Portaldaten über einen Port nach (`IOrderWmsHeadSync`, Teil 4 WR-P64): ein in der Maske geändertes Feld gilt auch im Portal (geleert = leer); ein unverändertes Feld, das der Auftrag leer oder gekürzt führt, behält den längeren Portalwert. Ohne gemeinsame Transaktion (das Lager speichert vor dem Auftrag); ein Fehler des Ports bricht das Speichern ab. Die Notiz eines Auftrags aus Maske oder Übernahme bleibt; nur Aufträge aus dem Portal schreiben Notiz = Bemerkungen. Etappe 1 (Datum, Zeit, Adressen) folgt mit W7 | `ESQL/procedures/usp_WMS_ORDE_SaveOrder.sql:405-410`, `:745-749`; `O/Application/Integration/Wms/OrderWmsHeadSync.cs`; `O/Application/Orders/OrderCommands.cs` |

### 4.7 Druck

**Lieferschein WMS** (Reihenfolge der Vorlage `RPT/MaterialscheinWMS.lst`):

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M50 | Inhalt und Reihenfolge wie die Vorlage (2.9): Kopf · Dossier-Nr. · Auftrag «‹Nr›-M‹Etappe›» · Titel · Sachbearbeiter/Tel. · Auftraggeber · Bestellung · Adressen · Wunschdatum mit Hinweis · Zeitrahmen · Bemerkung · Instruktionen · Positionen · Unterschriften · Bemerkungszeile · Ausstelldatum, Kontakt, Telefon · Legende · Fuss | `RPT/MaterialscheinWMS.lst:176-8250` |
| WR-M51 | Titel: «Lieferschein», wenn die Etappe «in Disposition anzeigen» hat; sonst der Titel des Aufrufers (`XS.JobTitle`): aus der Maske «Rüstschein», für Teil 4 «Reservationsbestätigung», «Änderungsbestätigung», «Auftragsbestätigung». Nachführung 17.12.2026: Der Entwurf nannte irrtümlich «Materialschein»; das Original setzt aus der Maske «Rüstscheinschein» und im Portal «Auftragsbestätigungen » (Mehrzahl, Leerzeichen am Ende) – beide Schreibfehler sind berichtigt (A-149) | `RPT/MaterialscheinWMS.lst:496`; `BLW/clsOrder.cs:1874`; `BLW/clsWMSApiAccount.cs:1102-1118` (`:1108`); `W/Application/Wms/Printing/WmsPrintRules.cs` (`DeliveryNoteTitle`) |
| WR-M52 | Positionen: Gruppenarten 1 und 3 ohne Lagermiete, sortiert nach Bezeichnung; Menge = bestellte Menge, 0 bleibt leer; Typ = erster Buchstabe des Typtexts (Liste 1087) gross, Typ 6 = «LN»; «Raum: ‹Raum›» unter der Zeile | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:736-757`, `:745`; `RPT/MaterialscheinWMS.lst:4312-4758` |
| WR-M53 | Adressen: alle Adressen der Etappe; Art 1 «Ladeadresse», sonst «Lieferadresse»; Zeile «PLZ, Ort, Strasse …» nur mit gesetzten Teilen | `…DeliveryNoteWMS.sql:624-634`; `RPT/MaterialscheinWMS.lst:1905`, `:1986` |
| WR-M54 | Wunschdatum: «schnellstmöglich», wenn das Etappendatum heute ist; sonst Datum (bzw. von–bis) als «Wochentag, T. Monat JJ»; darunter der Satz «Achtung, Wunschdatum entspricht nicht zwingend dem Lieferdatum. Bitte Avisierung per Kalendereinladung beachten.» | `…DeliveryNoteWMS.sql:571`; `RPT/MaterialscheinWMS.lst:2640`, `:2762` |
| WR-M55 | Zeitrahmen: «hh:mm h ab Dispo, hh:mm h vor Ort», wenn Depot- und Kundenzeit verschieden sind; sonst «hh:mm h vor Ort»; ohne Zeiten der Zeittext der Etappe (wie `MS` MS-10) | `RPT/MaterialscheinWMS.lst:2965` |
| WR-M56 | Kopf und Fuss: Dokumentenkopf und Fusszeile des Lagerkunden in der Sprache des Kunden (Vorgabe Deutsch); Seitenformat, Logo und Seitenzahlen aus dem Drucklayout des betreuenden Bereichs des Lagerkunden (`IWarehousePrintLayoutSource`); ohne Texte des Lagerkunden gilt Kopf/Fuss des Layouts (Annahme) | `…DeliveryNoteWMS.sql:423-425` |
| WR-M57 | Ablage: PDF «Lieferschein-‹Auftragsnr›-M‹Etappe›.pdf» an der Etappe (Besitzer `order-task`, `H/docs/geschaeft/geschaeftskern-vertrag.md:496-500`), Vorgabe ein, abschaltbar; Benutzer = angemeldeter Benutzer; ohne Dokumentablage in der Ersatz-Ablage von Teil 1 (`wms_task_documents`, `WK` 3.9, über `IWmsTaskDocumentStore`) mit Hinweis «Ersatz-Ablage» (Abgleich 26.11.2026) | `BLW/clsOrder.cs:1870`, `:1955-1964` |
| WR-M58 | Kein Statusvermerk an Etappe oder Positionen (wie Original; der Lieferschein des ERP setzt 22, `MS` V-01, dieser nicht) | `BLW/clsOrder.cs:1790-1898` (kein `UpdateOrderDetail`) |
| WR-M59 | Unterschriftenblock: «Absender» · Firmenname des Drucklayouts · «Empfänger», je mit Linie und «Datum - Unterschrift» | `RPT/MaterialscheinWMS.lst:5931-7421` |

**Etiketten und Infoblatt** (PDF; ein Etikett je Seite im Format aus 3.4, ohne Kopf, Fuss und Seitenzahl):

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M60 | Seriennummer-Etikett: für die gewählten Seriennummern (Reiter «Artikel Seriennummern»: markierte; Knopf «nicht gedruckte» wählt die ohne Druckkennzeichen); QR-Code der Seriennummer (Fehlerkorrektur M), darunter Seriennummer gross, Artikelnr., Bezeichnung (eine Zeile, gekürzt), Kürzel des Lagerkunden; danach Druckkennzeichen setzen (Befehl Teil 1, abschaltbar) | Symbologie `A27` 6.1 (`APP/ViewModels/MoveInViewModel.cs:226`); Kennzeichen `WSQL/tables/tblItemSerialNo.sql:11`; FW-01 |
| WR-M61 | Artikelnummer-Etikett: **entfällt** (C-097, D-035; Nachführung 17.12.2026). Im Original programmiert, aber nicht wählbar (FW-02); nach dem Grundsatz C-097 (nur was XS:Lager nutzt) gibt es weder Druckbefehl noch Route `print/item-labels` noch die Route seiner Daten `serials/item-labels/data` (A-157) noch die Einstellung `Labels:Item` (3.4). Vorher hier: markierte Artikel oder alle des Filters, 1–99 je Artikel, QR-Code der Artikelnummer | `WSQL/procedures/usp_ITEM_LL_GetItemNoLabel.sql:27-36`; FW-02; `W/Application/Wms/Printing/WmsPrintContracts.cs` |
| WR-M62 | Lagerplatz-Etikette (Knopf «Lagerplatz-Etiketten» nach «Drucken» der Maske «Lager», A-152): gewählter Ort und alle Fächer darunter im Sichtbereich, ohne gelöschte, nur Fächer mit vollständigem Platzcode «Kürzel Lager-Geschoss-Regal-Fach» (Platzcode aus `IWmsLocationCodes` von Teil 1); **wie die Vorlage** (Nachführung 17.12.2026, A-149): oben der Platzcode gross mit einem Pfeil links und rechts (Zeichen ↑/↓ statt der Bilder der Vorlage; ↓ bei Ebene «00», sonst ↑ – Annahme zur Richtung, die Bilder liegen nur als Daten vor), darunter Code 128 des Platzcodes (169 × 31 mm, höchstens drei Fünftel der Satzhöhe, damit jede Etikette auf eine Seite passt); sortiert nach Platzcode. Hinweise statt Etikett: Fächer ohne vollständigen Code («Ohne vollständigen Platzcode: ‹Pfad›») und Codes, die sich nicht als Code 128 drucken lassen; ohne ein Fach mit Code Meldung `warehouse.wms.print.no_bins_with_code`. Der Entwurf hatte die Reihenfolge umgekehrt (Code oben, Text darunter) | `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-40`; `RPT/LagerortEtikettenWMS.lbl:107-110`, `:165-168`, `:149`, `:224`, `:240-375`; `W/Application/Wms/Printing/WmsLabelFactory.cs` (`BinLabels`), `WmsPrintHandlers.cs` (`PrintWmsBinLabelsHandler`) |
| WR-M63 | Infoblatt: Filter Lagerkunde (Pflicht), Gruppe, Artikel, «mit Seriennummer» (alle / ja / nein; berichtigt, FW-23); je Artikel eine A4-Seite: QR-Code der Artikelnummer (statt PDF417, A-WM-08), Artikelnummer, Lagerkunde, Bezeichnung, «L / B / H», Farbe, Material, Vorschaubild (sonst leer) | `RPT/ArtikelInfoblatt.lbl:149-1068`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:33-68` |
| WR-M64 | Ausgabe als PDF zum Öffnen oder Speichern; kein Direktdruck auf einen Etikettendrucker (`H/docs/druck/druckgrundlage.md:171`; entschieden 08.12.2026, `GL` F-4: Etiketten als PDF; die Masse sind Einstellungen, 3.4) | – |
| WR-M65 | Höchstens `MaxPerPrint` Etiketten je Druck (Vorgabe 2'000; ein Lager mit 3'393 Fächern wird je Geschoss gedruckt); mehr → Meldung «Bitte Auswahl einschränken» | Annahme |

### 4.8 Lager, WMS-Zusatz

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M70 | ~~Das Menü «WMS» ist aktiv für Knoten unter einem WMS-Lagerhaus (Kennzeichen von Teil 1) und mit den Zusatzrechten aus 3.5;~~ Nachführung 17.12.2026 (A-152, D-035): kein Menü «WMS» in der Maske «Lager»; es bleibt der Knopf «Lagerplatz-Etiketten» nach «Drucken» (WR-M62) mit `warehouse.stock.view`; ob der Ort unter einem WMS-Lagerhaus liegt, prüft der Server | 3.5; `WEB/warehouse/wms/structure/WmsWarehouseMenu.tsx` |
| WR-M71 | **Entfällt in der Oberfläche** (C-097, D-035; Nachführung 17.12.2026: keine Maske, Prozeduren ohne Aufrufer; die Server-Routen von Teil 1 bleiben ohne Oberfläche). Bisher: WMS-Angaben: Kürzel je Ebene (Lager, Geschoss, Regal: ohne «-», weil der Platzcode mit «-» trennt; Fach: «NN-EE» oder frei; je höchstens 50 Zeichen (`WK` 3.7), die zwei Zeichen nach dem ersten «-» sind die Ebene), Länge/Breite/Höhe am Fach ≥ 0, Paletten je Regal ganzzahlig ≥ 0 oder leer (`WK` WR-31); Hinweis, wenn der Platzcode im Lager doppelt vorkäme | `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-40`; Annahme Länge; FW-14 |
| WR-M72 | **Entfällt in der Oberfläche** (C-097, D-035; wie WR-M71). Bisher: Fächer generieren (Regal): Fach-Nr. von–bis (Vorgabe 1–59), Ebene von–bis und Schritt (Vorgabe 0–10, 10), Masse (Vorgabe Länge 120, Breite 80, Höhe 180); Name und Kürzel «NN-EE»; vorhandene Namen werden übersprungen; Vorschau «n neu, m übersprungen» und Rückfrage | `WSQL/procedures/usp_WMS_WARE_GenerateWarehouseBin.sql:30-37`, `:97`, `:111` |
| WR-M73 | **Entfällt in der Oberfläche** (C-097, D-035; wie WR-M71). Bisher: Fächer im Regal löschen: nur Fächer ohne Bestand, Belegung, Seriennummer und Unterknoten (`LE` R-L04); Rückfrage mit Anzahl «n löschen, m behalten (mit Inhalt)»; weiches Löschen wie im Lager | FW-13 |
| WR-M74 | Lagerauftrag abschliessen (Nachführung 17.12.2026, A-152: Knopf «Auftrag schliessen» nur in der Knopfleiste des Dialogs «aus Auftrag übernehmen» wie im Original `WCTX/Warehouse:735`, mit Testlauf, Anzahl und Rückfrage, nur für Etappen eines Lagerauftrags, Zusatzrecht `.wmsclosetask`; kein Eintrag in einem Menü «WMS»): Etappe wählen (Liste wie «aus Auftrag übernehmen»), Rückfrage «n offene Positionen dieser Etappe abschliessen?»; setzt Positionen der Gruppenarten 1 und 3 mit Status < 30 auf 30 (Befehl von Teil 1 über den Auftrag); **nicht** automatisch beim Auslagern (A-WM-07). Davon getrennt: Eine Handbuchung «aus Auftrag» schliesst nur die Richtung der Kundenartikel-Zeilen der Etappe (WR-M78); die Positionen der Gruppenarten 1 und 3 bleiben offen, bis dieser Knopf sie abschliesst | `WSQL/procedures/usp_WARE_CloseOrderTask.sql:29-39`; `WCTX/Warehouse:366`, `:518` |

**Handbuchung der Kundenartikel im Reiter «Artikel-Lagerung»** (Nachführung 08.12.2026; Aufbau 2.12, Ablauf 5.8). Die
Regeln der Buchung selbst – Seriennummer Pflicht oder nicht, Zustände, Bestand je Fach, Lagerauftrag, Journal,
Abgleich – stehen in `WK` 4.12 (WR-90 bis WR-99) und werden vom Server geprüft; hier steht, was die Maske zeigt,
vorbelegt und vorab prüft.

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M75 | **Lagerkunde und Variante.** Die Zeile «Lagerkunde» erscheint nur mit `warehouse.wms.deskbookings.view` (3.5) und steht in beiden Varianten an derselben Stelle: unter Unterreitern und Leiste, über der Erfassung (Platz des Originals, 2.12). Auswahl: «– (Artikel)» und die aktiven Lagerkunden im Sichtbereich des Benutzers aus `ListWmsDeskClients` (`WK` 8.9; das Recht der Maske «Lagerkunde» braucht es dafür nicht); Vorgabe ist der in dieser Maske zuletzt gewählte Eintrag (anfangs «–»; `shared/useLastClient.ts`). Ohne Lagerkunde erscheint der Reiter von LB wie gebaut (Befehl `BookStock`); mit Lagerkunde die Erfassung der Kundenartikel (Befehl `BookWmsDesk`). Jede Variante führt ihren eigenen Unterreiter; beim Umschalten des Lagerkunden erscheint die andere mit dem Unterreiter, den sie zuletzt hatte (A-WM-18). Eine Buchung mischt nie Artikel des Moduls Artikel und Kundenartikel und nie zwei Lagerkunden. Beide Erfassungen bleiben eingehängt: Schaltet der Benutzer um, bleibt die Liste der anderen erhalten. Wechsel von einem Lagerkunden zu einem anderen mit Zeilen in der Liste: Rückfrage, dann leere Liste. Ein auf den Reiter gezogener Bestandsknoten wird geprüft (`GetWmsDeskItem`): Ist er ein Kundenartikel, wird sein Lagerkunde gewählt (nach derselben Rückfrage) und Artikel sowie – beim Aus- und Umlagern – Quelle vorbelegt; ist er keiner und ein Lagerkunde ist gewählt, erscheint ein Hinweis und nichts wird vorbelegt. Ohne `warehouse.wms.deskbookings.view` gibt es weder Zeile noch Prüfung; ein Kundenartikel in der Erfassung von LB wird vom Server abgelehnt (`warehouse.booking.wms_item`) | `WCTX/Warehouse:1304-1318`, `:1362-1363`, `:527-536`; `WK` WR-90, WR-98, WR-99 |
| WR-M76 | **Zeile erfassen.** Pflicht: Artikel, Menge, Quelle (auslagern, umlagern), Ziel (einlagern, umlagern), Beschreibung. Artikel: aktive Kundenartikel des Lagerkunden, wählbar nach Artikelgruppe (die Gruppen des Lagerkunden über `GET warehouse/wms/desk-bookings/groups?clientId=` mit den Rechten der Handbuchung, ohne Recht der Maske «Kundenartikel-Gruppe», nach Reihenfolge und Name, höchstens 2'000; Nachführung 17.12.2026, A-157); die Auswahl zeigt Nummer, Bezeichnung, Bestand, reservierte Menge und das Kennzeichen «SN» für Artikel mit Seriennummern. **Artikel mit Seriennummern:** das Feld «Menge» ist gesperrt und zeigt die Zahl der gewählten Seriennummern; ohne Seriennummern legt «Einzelner Artikel hinzufügen» keine Zeile an (Meldung am Knopf «Seriennummern…»). **Mengenartikel:** Menge > 0 mit höchstens zwei Nachkommastellen; der Knopf «Seriennummern…» ist gesperrt. Quelle: die Fächer mit Bestand des Artikels (Platzcode, Pfad, Menge, Zahl der Seriennummern); gibt es genau eines, ist es vorbelegt. Ziel: Suche über Platzcode oder Pfad in den Fächern der WMS-Lagerhäuser im Sichtbereich; Container und Liftvans erscheinen nicht. Umlagern: Quelle ≠ Ziel. Beschreibung vorbelegt «‹Reiter›: ‹Datum Zeit›, ‹Benutzer›», höchstens 1'000 Zeichen. «Einzelner Artikel hinzufügen» legt die Erfassung als Zeile in die Liste. Je Artikel und Fach (umlagern: je Fachpaar) gibt es eine Zeile: eine zweite Erfassung derselben Kombination ergänzt die vorhandene Zeile (Seriennummern vereinigt, Mengen addiert). Höchstens 200 Zeilen und 2'000 Seriennummern je Buchung (Zähler unter der Liste). Kein Valutafeld (immer heute) | Pflichtfelder `WCTX/Warehouse:1318-1333`; `LE` R-L25; `WK` WR-91, WR-92, WR-94 |
| WR-M77 | **Seriennummern.** Einlagern: Die Maske schneidet Leerzeichen ab, lässt leere Zeilen fallen und markiert doppelte Nummern; Form und Schreibweise prüft der Server (`WK` WR-20). «Prüfen» und «Übernehmen» rufen die Vorprüfung (`CheckWmsDeskSerials`), die je Nummer Zustand, Fach und Meldung liefert; mit einem Fehler lässt sich nicht übernehmen, Warnungen («war entsorgt») bleiben an der Zeile sichtbar. Eine unbekannte Nummer ist ein Fehler, ausser der Schalter «neue Seriennummern erfassen» ist gesetzt: dann der Hinweis «wird neu erfasst» und vor dem Buchen eine Rückfrage mit der Anzahl. Der Schalter gilt für die ganze Buchung, nur im Unterreiter «einlagern» und nie mit Lagerauftrag. Aus- und Umlagern: Zur Wahl stehen nur Seriennummern des Artikels, die an der Quelle an Lager sind (Zustand 1 oder 2); eine gescannte oder getippte Nummer aus einem anderen Fach zeigt die Meldung des Servers («liegt nicht in ‹Quelle›, sondern in ‹Fach›») und wird nicht angehakt. Zustandstexte nach WR-M17. Die Zeile der Liste zeigt die Anzahl, aufgeklappt die Nummern | `WK` WR-91, WR-93, WR-43, 8.9 |
| WR-M78 | **«aus Auftrag übernehmen».** Nur in «auslagern» (Zeilen vom Typ Auslagern) und «einlagern» (Zeilen vom Typ Einlagern), nie in «umlagern»; eine erfasste Liste wird nach Rückfrage geleert. Der Dialog zeigt die Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung (`ListWmsDeskTasks`); sein Suchfeld findet Auftragsnummer, «‹Nr›-M‹n›», Auftraggeber und die Dossiernummer mit oder ohne Punkte (etwa «123.45.67» wie «1234567»; Nachführung 17.12.2026, A-162); eine Etappe, die ein anderer Benutzer am Scanner bearbeitet, ist sichtbar, aber nicht wählbar («in Bearbeitung von ‹Name›»). Übernehmen legt je offene Zeile eine Zeile mit Artikel, offener Menge und Bestellung «‹Nr›-M‹n›» an (`ProposeWmsDeskLines`; eine Etappe mit mehr als 200 offenen Zeilen der Richtung lässt sich nicht übernehmen, der Server meldet `wms.desk.task_too_large`, `WK` WR-93); die Quelle ist vorbelegt, wenn genau ein Fach Bestand hat, das Ziel bleibt leer. Zeilen von Artikeln mit Seriennummern sind unvollständig (gekennzeichnet wie eine fehlende Quelle), bis über den Knopf der Spalte «Seriennr.» die Seriennummern gewählt sind; ihre Menge ist dann die Anzahl. Fehlende Quellen und Ziele setzt der Benutzer wie bei LB über die markierten Zeilen. Mit Etappe bietet die Artikelauswahl nur die Artikel der Etappe an: «Einzelner Artikel hinzufügen» legt damit eine weitere Zeile desselben Artikels für ein anderes Fach an (LB sperrt den Knopf bei Zeilen aus einem Auftrag; hier braucht es ihn, weil die Stücke eines Artikels in mehreren Fächern liegen können). Die Spalte «Bestellung» zeigt je Artikel «‹gewählt› von ‹offen›»; mehr als offen lässt die Maske nicht zu. Zeilen dürfen entfernt oder gekürzt werden. Mit Etappe ist der Schalter «neue Seriennummern erfassen» aus und gesperrt; «Zurücksetzen» löst die Etappe. Vor dem Buchen eine Rückfrage, denn die Buchung **schliesst die Richtung der Etappe für die Kundenartikel ab** (Stand 25 aller Zeilen der Richtung, auch der nicht oder nur teilweise gelieferten; eine Scanliste derselben Etappe und Richtung wird verworfen) | Original: Vorschlag je Position und Abschluss beim Speichern (`WCTX/Warehouse:488-526`; `WK` 2.11); `WK` WR-93, A-WK-18; Frage F-WM-4 |
| WR-M79 | **Buchen und Ergebnis.** Der Knopf rechts unten trägt den Titel des Unterreiters; aktiv mit `warehouse.stock.edit` und `warehouse.wms.deskbookings.edit`, mindestens einer und keiner unvollständigen Zeile. Der Vorgangsschlüssel (`BookingId`) entsteht mit der ersten Zeile und bleibt bis zum Erfolg, damit ein wiederholtes Senden nie doppelt bucht. Alles oder nichts: Lehnt der Server ab, bleibt die Liste stehen; jede Meldung steht unter ihrer Zeile (Zeilennummer = Platz in der Liste), Meldungen ohne Zeile über der Liste. Die Texte kommen vom Server (`WK` 4.12 «Fehlertexte»); die Maske bildet keine eigenen aus Regelnamen. Erfolg: «‹n› Seriennummern, Menge ‹m› gebucht» mit den Warnungen des Servers; Liste leer, neuer Vorgangsschlüssel, Baum und Inhaltsliste neu geladen; Lagerkunde und Unterreiter bleiben. Nachsehen lässt sich jede Buchung an der Seriennummer (Maske «Kundenartikel», Reiter «Artikel Seriennummern») und in den Listen L12 bis L14 | `LE` R-L20, R-L35 (`ItemStorageTab.tsx:59-61`); `WK` WR-40, WR-41, WR-96 |

Meldungen, die die Maske selbst zeigt (alle übrigen liefert der Server, `WK` 4.12):

| Anlass | Text |
|---|---|
| Lagerkunde wechseln mit Zeilen | «Die erfasste Liste von ‹Lagerkunde› wird geleert. Fortfahren?» |
| gezogener Artikel ist kein Kundenartikel | «‹Artikel› ist kein Kundenartikel. Wählen Sie im Feld „Lagerkunde" den Eintrag „–", um ihn zu buchen.» |
| «Einzelner Artikel hinzufügen» ohne Seriennummern | «Artikel ‹Nr› führt Seriennummern: Wählen Sie die Seriennummern.» |
| Buchen mit unvollständigen Zeilen | «Nicht alle Zeilen sind vollständig.» (wie LB; der Knopf bleibt gesperrt) |
| Grenzen | «Eine Buchung hat höchstens 200 Zeilen.» · «Eine Buchung hat höchstens 2'000 Seriennummern.» |
| mehr als offen (mit Etappe) | «‹Artikel›: ‹gewählt› gewählt, offen sind ‹offen›.» |
| Buchen mit «neue Seriennummern erfassen» | «‹n› Seriennummern sind nicht erfasst. Sie werden neu erfasst und eingelagert. Buchen?» |
| Buchen mit Etappe | «Die ‹Auslagerung / Einlagerung› der Etappe ‹Nr›-M‹n› wird damit abgeschlossen. ‹k› Zeilen bleiben ohne oder mit kleinerer Lieferung. Buchen?» |
| Erfolg | «‹n› Seriennummern, Menge ‹m› gebucht.» |

### 4.9 Listen («Lager-Auswertungen»)

Gemeinsam (WR-M80): Lagerkunde Pflicht (ausser L15 mit «alle»); von ≤ bis; Stichtag ≤ heute; Anzeige auf dem Server
geblättert; Excel-Datei mit Blatt «Daten» (Kopfzeilen: Titel, Lagerkunde, Filter, «Stand ‹Datum Zeit›»; dann die
Tabelle mit Spaltenköpfen, Zahlen als Zahl, Datum als Datum) bis `MaxExportRows`, darüber Meldung «Bitte Filter
einschränken»; Dateiname «‹Mappe›_‹Lagerkunde-Nr›_‹JJJJMMTT›.xlsx». Fristen (Nachführung 17.12.2026): Die Oberfläche
wartet bei Seite und Excel-Export 10 min statt der üblichen 30 s (A-158); der Export rechnet auf dem Server mit einer
Frist der SQL-Befehle von 600 s (`Reports:ExportCommandTimeoutSeconds`, 30–3'600, 3.4), die Seite mit der Frist des
Hosts (A-162); die Auftragsangaben aus dem Auftragsmodul (L01, L10, L12, L13, L16) behalten dessen Frist. Spaltenköpfe wie die Mappen, Schreibfehler
berichtigt («Serien-Nr», «Artikel-Nr», FW-20, FW-21). Grundlage in Helios: Seriennummern und Seriennummern-Journal
(Teil 1) für die Seriennummern-Listen, Bestand und Bewegungen (Lagerkern) für die Mengenlisten.

**Paletten (entschieden 08.12.2026, `WK` Q-WK-2: wie bisher zählen).** Die Titel der Listen bleiben wie die Mappen. In
Spaltenköpfen, Hinweisen und im Excel-Export steht nie das blosse Wort «Paletten», sondern der Name der Zählweise:
«Paletten (Seriennummern)» (L03, L04; dieselbe Zahl wie Nachtlauf und Historie) oder «Paletten (Lagerjournal)» (L05)
(`WK` WR-83). OL rechnet keine der beiden Zahlen selbst, sondern ruft die Verträge von Teil 1, damit Liste, Nachtlauf
und Prüflauf nie auseinanderlaufen. Welche Zahl der Auftraggeber verrechnet, ist offen (`WK` Q-WK-7).

| Nr. | Liste | Regel in Helios | Abweichung zum Original |
|---|---|---|---|
| WR-M81 | L01 Abrechnungsliste | Etappen der Aufträge **des Lagerkunden** mit Datum im Zeitraum und «in Disposition anzeigen»; je Kundenartikel-Position: Menge = grösser von bestellt und geliefert; Preis = Preisregel von Teil 1 (Kategorie des Artikels, Distanz aus dem Filter – Vorgabe `DefaultDistanceId` des Lagerkunden, sonst die Distanz mit dem kleinsten «Km von» (`WK` WR-71) –, Schritte des Auftragstyps); eine Spalte je Prozessschritt (Menge), Spalte Betrag = Σ; Gebäude = Name der ersten Lieferadresse (Art 2) | Lagerkunde filtert die Etappen (FW-22); Distanz wählbar (Frage F-WM-3); nur das gewählte Preismodell |
| WR-M82 | L02 Anzahl Paletten – Detail | Seriennummern im Zustand 1 **und** 2 der Kundenartikel mit Seriennummern, ohne Zubehör, je Kundenartikel und Fach eine Zeile: Artikelnummer, Bezeichnung, Lagerort (Pfad), Menge = Zahl der Seriennummern. Hinweis der Liste: «Detail mit den Zuständen „an Lager" und „an Lager über Auftrag"; die Zeilenzahl ist nicht die Zahl der Liste „Anzahl Paletten – Total".» | wie Original (FW-16; `WK` WR-82) |
| WR-M83 | L03 Anzahl Paletten – Total | **«Paletten (Seriennummern)»** auf den heutigen Stand, gezählt wie der Nachtlauf (`WK` WR-80; Vertrag `IWmsStockHistoryReader.CountSerialPalletsNowAsync`): Zahl der Gruppen Kundenartikel × Fach unter den Seriennummern im **Zustand 1**, ohne Zubehör; dazu je Mengenartikel mit Bestand eine Gruppe. Stücke im Zustand 2 zählen nicht; Seriennummern im Zustand 1 ohne Fach (nur Altdaten) zählen nicht als Palette (`WK` WR-80; Nachbesserung 08.12.2026). Eine Spalte «Paletten (Seriennummern)» | wie Original; Mengenartikel über den Bestand statt über die Artikelcode-Zeile; Stücke ohne Fach wie das Original bei leerem Fachbezug (`WK` A-WK-06 a, e) |
| WR-M84 | L04 Paletten je Lagerort am Stichtag | aus dem Lauf der Bestandshistorie des Stichtags (`IWmsStockHistoryReader.ListTotalsAsync`), nichts wird aus Bewegungen nachgerechnet: «Anzahl Lagerorte» (`LocationCount`; Zahl der verschiedenen Fächer in den Detailzeilen des Laufs), «Paletten (Seriennummern)» (`Pallets`; im Original «Anzahl Paletten pro Artikel»), «Anzahl Artikel» (`TotalQuantity`). Gibt es am Stichtag keinen Lauf (heute vor dem Nachtlauf, Tag vor dem ersten Lauf): leere Liste mit dem Hinweis «Für den ‹Datum› gibt es keinen Lauf der Bestandshistorie.» Trägt ein übernommener Lauf keine «Anzahl Lagerorte», bleibt die Zelle leer (`WK` WR-82, Q-WK-1) | wie Original (Historie des Tages); ohne Historien-Detail (`GL` F-9) |
| WR-M85 | L05 Anzahl Paletten am Stichtag | **«Paletten (Lagerjournal)»** am Ende des Stichtags (`WK` WR-81; Vertrag `IWmsStockHistoryReader.CountJournalPalletsAsync`): Zahl der Salden > 0 je Kundenartikel und Fach aus den Bewegungen (`stock_movements`) bis zum Stichtag, ohne Zubehör: Zugang + am Ziel, Abgang − an der Quelle, Umlagerung − an der Quelle **und** + am Ziel: ein umgelagertes Stück zählt nur am neuen Fach (Entscheid C-097 vom 15.12.2026, `WK` Q-WK-7 (c); Einstellung `Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins` = `true` in `appsettings.json` ab dem Stichtag für alle Lagerkunden; die Vorgabe im Code `false` rechnet wie das Original, nur für Vergleiche; `WK` WR-81; Nachführung 17.12.2026). Zustände der Seriennummern spielen keine Rolle; Mengenartikel zählen je Fach. Eine Spalte «Paletten (Lagerjournal)»; Hinweis der Liste: «Zählt das Lagerjournal und weicht von „Paletten (Seriennummern)" ab.» | Umlagerung berichtigt (FW-25, C-097); sonst wie Original |
| WR-M86 | L06 Artikel-Anzahl am Stichtag | Bestand je Artikel am Ende des Stichtags: Seriennummern-Artikel aus dem Seriennummern-Journal, Mengenartikel aus den Bewegungen; Spalte «davon Seriennummern» | Mengenartikel neu dabei (Frage F-WM-2) |
| WR-M87 | L07 Auslagerungen | Abgänge im Zeitraum je Artikel ohne Zubehör: Seriennummern mit Zustand «bei Kunde» oder «entsorgt» und Mengen der Auslagerungen | Mengenartikel neu dabei (F-WM-2); Original nur Seriennummern (FW-18) |
| WR-M88 | L08 Einlagerungen | Zugänge im Zeitraum je Artikel ohne Zubehör (Seriennummern «eingelagert», Mengen der Einlagerungen) | wie WR-M87 |
| WR-M89 | L09 Entsorgung | Abgänge mit Zustand «entsorgt» bzw. Bewegungsart Entsorgung | wie WR-M87 |
| WR-M90 | L10 Falsche Umbuchungen | Seriennummern des Lagerkunden mit offener Umlagerung: ungerade Zahl Umlagerungsbuchungen bzw. Zustand «Umlagerung» (7), mit allen ihren Journalzeilen; Spalten Seriennummer, Artikelnummer, Bezeichnung, Auftrag, Lagerort, Art, Zustand, Bemerkung, Benutzer, Zeitpunkt | Namen statt Ids |
| WR-M91 | L11 Lagerumschlag | Lagerbestand am Tag vor «von» (aus Bewegungen bzw. Seriennummern-Journal), Auslagerungen im Zeitraum, Umschlag = Auslagerungen ÷ Bestand × 100 mit zwei Stellen; Bestand 0 → «–» | Division durch 0 (FW-17); keine Historie |
| WR-M92 | L12 Seriennummern Auslagerung | Auslagerungsbuchungen der Seriennummern mit Position, Etappendatum im Zeitraum, optional Auftragsnummer | wie Original |
| WR-M93 | L13 Seriennummern Status | je Seriennummer die letzte Ein-/Auslagerung; Anzeige alle / mit Auftrag / ohne Auftrag; Auftragsnummer filtert in jeder Anzeige | Filter wirkt immer (FW-21) |
| WR-M94 | L14 Seriennummern | alle Seriennummern (Menge 1) und die Mengenartikel ohne Seriennummer mit Bestand > 0 | wie Original, Zeilen ohne Doppelentfernung (Original `UNION`) |
| WR-M95 | L15 Lagerplatz-Information | Seriennummern im Zustand 1 oder 2 mit Fach; Lagerkunde wählbar oder «alle» | keine festen Lagerkunden 4, 5, 6, 8 (FW-20; Frage F-WM-8) |
| WR-M96 | L16 Reservierte Artikel | offene Kundenartikel-Zeilen vom Typ Auslagern im Bearbeitungsstand < 25: Menge minus Liefermenge > 0, Auftrag und Etappe nicht gelöscht (`WK` WR-62, dieselbe Regel `ReservedQuantity.Of`) | Teil-Lieferungen und gelöschte Aufträge berichtigt (FW-19) |

**Beispiel zu WR-M82 bis WR-M85** (dieselben Daten wie `WK` 4.8). Lagerkunde K am Abend des 30.11., der Nachtlauf ist
gelaufen: Fach `…-01-00` mit Artikel X (3 Seriennummern im Zustand 1, 2 im Zustand 2) und Artikel Y (1 im Zustand 1);
Fach `…-02-00` mit Artikel X (4 im Zustand 1) und Mengenartikel Z (Bestand 250); Fach `…-03-00` mit Artikel W (2 im
Zustand 2) und Artikel V der Gruppe «Zubehör» (6 im Zustand 1).

| Liste | zeigt | weil |
|---|---|---|
| L02 Detail | 4 Zeilen: X in `…-01-00` 5 · Y in `…-01-00` 1 · X in `…-02-00` 4 · W in `…-03-00` 2 | Zustände 1 und 2; ohne Mengenartikel Z und ohne Zubehör V |
| L03 Total | «Paletten (Seriennummern)» **4** | X/`-01`, Y/`-01`, X/`-02` und Z einmal; W fehlt (nur Zustand 2), V ist Zubehör |
| L04 am 30.11. | «Anzahl Lagerorte» **2**, «Paletten (Seriennummern)» **4**, «Anzahl Artikel» **9** | aus dem Lauf: Fächer `-01` und `-02`; 3 + 1 + 4 Seriennummern + 1 für Z |
| L05 am 30.11. | «Paletten (Lagerjournal)» **5** | Salden > 0: X/`-01`, Y/`-01`, X/`-02`, Z/`-02`, W/`-03`; V ist Zubehör |

### 4.10 Rechte und Sichtbereich

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M97 | Jede Maske prüft ihr Präfix (3.5) auf dem Server; Druck aus «Kundenartikel» mit `warehouse.wms.items.view`; Listen mit `warehouse.wms.reports.view`; Lieferschein WMS mit `order.orders.view`; Etiketten der Lagerorte mit `warehouse.stock.view`; Handbuchung der Kundenartikel mit `warehouse.stock.edit` **und** `warehouse.wms.deskbookings.edit` (Lagerkunden, Auswahllisten und Vorprüfung: `warehouse.stock.view` und `warehouse.wms.deskbookings.view`; `WK` WR-99, 8.9; Nachbesserung 08.12.2026: eigene Maske der Rechte statt Zusatzrecht) | `_auftrag-bau.md` Regel 7 |
| WR-M98 | Lagerorte in Etiketten und Listen nur im Sichtbereich (`LE` R-L05, `GP` G-W09) | `GP:170` |
| WR-M99 | Lagerkunden: alle Lagerkunden für Inhaber der Rechte (wie Original, das nicht einschränkt); schränkt Teil 1 über den betreuenden Bereich ein, folgt die Oberfläche | `WCTX/Item:481-482`; Annahme |

### 4.11 Vermutete Fehler des Originals (aus Code und Masken gelesen, nicht an Daten geprüft)

| Nr. | Befund | Beleg | Berichtigung |
|---|---|---|---|
| FW-01 | Seriennummer-Etikett druckt alle Zeilen der Hilfstabelle `xst_tmpSerialNo` (0 Zeilen, kein Schreiber), nicht die gewählten Seriennummern | `WSQL/procedures/usp_ITEM_LL_GetItemSerialNoLabel.sql:26-42`; `INV` | WR-M60 |
| FW-02 | Artikelnummer-Etikett nicht wählbar; Lagerkunde 8 fest; immer alle Artikel | `RPW/dlgItemSelectPrintlist.cs:57-69`; `BLW/clsWMS.cs:153` | entfällt (C-097, D-035): im Betrieb nicht benutzt, Helios baut das Etikett nicht (WR-M61) |
| FW-03 | «PNG zu Jpg» wandelt die Bilder des Lagerkunden 10, Firma 1 fest um | `BLW/clsWMS.cs:320-337` | entfällt; Teil 1 prüft Bilder beim Hochladen (W-WM-02) |
| FW-04 | «Neue Seriennummer»: Gruppe unsichtbar, Prozedur `usp_ITEM_NewItemSerialNo` fehlt in beiden Datenbanken | `WCTX/Item:740`, `:250`; `output/db/*/raw/stored_procedures_list.json` (0 Treffer) | entfällt (WR-M15) |
| FW-05 | Eine Seriennummer lässt sich in der Tabelle löschen (Löschen speichert), ohne Journal und ohne Bestandsprüfung | `WCTX/Item:757` | nur lesen (WR-M15) |
| FW-06 | Suche nach Seriennummer über alle Lagerkunden, nur exakt; Kundenname aus der leeren WMS-Kundentabelle | `WSQL/procedures/usp_ITEM_GetItemSerialNo.sql:38`, `:59`; `INV` (`tblCustomer` 0) | WR-M16; Kunde über `IWarehouseNames` |
| FW-07 | Filter «Mandant» in Gruppe und Kategorie ohne Wirkung (keine Aktion `Request`); Liste aller Lagerkunden | `WCTX/ItemGroup:46-60`, `:165-166`; `WCTX/ItemCategory:154-155` | WR-M20 |
| FW-08 | Hersteller-Liste der Artikelmaske ohne Lagerkunde | `WCTX/Item:65-69` | WR-M11 |
| FW-09 | Feldmissbrauch: Kennzeichen in `intPriceID`, Bestätigungs-E-Mail in `strOtherPagesTray`, Beschriftung «Auftragsgruppe» für den Ort; das Menü «Neu» heisst für Sparte und Standort beide «Branche» | `WCTX/CompanyDepartment:155-157`, `:248-249`, `:258-262` | eigene Felder und Beschriftungen (3.3) |
| FW-10 | Lagerkunde, Sparte, Standort löschen ohne Prüfung der Verweise | `WCTX/CompanyDepartment:51-53`, `:269` | WR-M08 |
| FW-11 | Schnellerfassung: zwei Speicherungen ohne Transaktion, Fehler verschluckt, Monatsdossier ohne Jahr, Benutzer fest | `BLW/clsWMS.cs:497-529`; `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:71`, `:92-93`; `ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:45-49` | WR-M32 bis WR-M34 |
| FW-12 | «Auftrag schliessen» ohne Rückfrage; dieselbe Aufgabe läuft beim Speichern einer Auslagerung mit der zuletzt angekreuzten Etappe [Abgeleitet] | `WCTX/Warehouse:366`, `:518-526`, `:735` | WR-M74 (Positionen nur auf Knopf mit Rückfrage); WR-M78 (Kundenartikel-Zeilen: Abschluss der Richtung mit Rückfrage vor dem Buchen) |
| FW-13 | Fächer löschen: hart, ohne Bestandsprüfung; die Freigaben werden nach den Zuordnungen gelöscht und bleiben stehen; Bestandsknoten unter den Fächern bleiben ohne Eltern | `WSQL/procedures/usp_WMS_WARE_DeleteWarehouseBinInRack.sql:44-46` | WR-M73 |
| FW-14 | Fächer, die in der Maske «Lager» angelegt werden, haben kein Kürzel: der Platzcode wird «L-G-R-» und weder Etikett noch Scanner finden das Fach | `WCTX/Warehouse` (keine Bindung `strAbbr`); `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-38` | WR-M71, Hinweisliste in WR-M62 |
| FW-15 | Lieferschein: Lagerorte je Position werden berechnet und verworfen; zwei Textverknüpfungen mit `TOP 1` vor dem Join bleiben leer; der leere Schein nimmt Lagerkunde 4 fest; Ablage mit Benutzer 1, Firma 1 | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:760-806` («obsolete» `:802`), `:440`, `:442`, `:517-519`; `BLW/clsOrder.cs:1963-1964` | WR-M52, WR-M56, WR-M57; leerer Schein entfällt (W-WM-06) |
| FW-16 | Paletten: zwei Zählweisen ohne eigenen Namen. Nachtlauf, «Total» (L03) und L04 zählen Seriennummern im Zustand 1; L05 zählt Salden des Lagerjournals; «Detail» (L02) zeigt die Zustände 1 und 2 und nur Artikel «mit Seriennummern» und ist deshalb nicht das Detail zu «Total» | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:62-63`, `:87-88`; `…DateTotal.sql:27-63`; `WK` 2.9 | Zählweisen bleiben (entschieden 08.12.2026: wie bisher zählen); beide Zahlen mit eigenem Namen (WR-M83, WR-M85), Hinweis in L02 (WR-M82); Frage `WK` Q-WK-7 |
| FW-17 | Lagerumschlag teilt durch einen Bestand 0; ab 3.4.2023 Bestand aus der Historie des Vortags | `WSQL/procedures/usp_WMS_ITEM_GetInventoryTurnover.sql:102`, `:109`, `:127` | WR-M91 |
| FW-18 | Ein-, Aus- und Entsorgungslisten zählen nur Seriennummern-Artikel; Mengenartikel fehlen | `WSQL/procedures/usp_WMS_ITEM_GetItemMoveIn.sql:84-88`; `…MoveOut.sql:83-87` | WR-M87 bis WR-M89 (Frage F-WM-2) |
| FW-19 | Reservierte Artikel: Aufträge und Etappen jedes Zustands, auch gelöschte Aufträge; Teil-Lieferungen fehlen (`decQtyDelivered = 0`) | `WSQL/procedures/usp_WMS_ORDE_GetItemReserved.sql:36-41` | WR-M96 |
| FW-20 | Lagerplatz-Information: ohne Lagerkunde fest 6 und 8, immer ohne 4 und 5; Spaltenkopf «Artikle-Nr» | `WSQL/procedures/usp_WMS_WARE_GetBinInfoAll.sql:57`, `:64`, `:78` | WR-M95 |
| FW-21 | Seriennummern-Status: Spaltenkopf «Sierien-Nr»; Auftragsnummer filtert nur in Anzeige 2 | `WSQL/procedures/usp_WMS_ITEM_GetItemSerialExcel.sql:39`, `:53-63` | WR-M93 |
| FW-22 | Abrechnungsliste: Distanz fest 1; Etappen aller Lagerkunden; Schritte aller Preismodelle des Lagerkunden; globale Hilfstabellen `##T55`/`##T66` stören gleichzeitige Aufrufe | `WSQL/procedures/usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:76-90`, `:132-136`, `:252`, `:294` | WR-M81 |
| FW-23 | Infoblatt: ohne Häkchen «Serien-Nr.» nur Artikel **ohne** Seriennummer, nie alle | `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:34-35`, `:67` | WR-M63 |
| FW-24 | Paletten je Regal hat keinen Leser ausser einer Scanner-Prozedur ohne Aufrufer | `WSQL/procedures/usp_WMS_SD_WARE_GetWarehouseFloorRackBin.sql:59-61` | Feld bleibt (WR-M71), keine Regel |
| FW-25 | L05 rechnet eine Umlagerung der Desktop-Maske – eine Journalzeile der Art 3 mit Herkunft **und** Ziel – nur als Zugang am Ziel; der Saldo am Herkunftsfach bleibt stehen, und das Fach zählt weiter als Palette | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomerDateTotal.sql:29-39`; `WSQL/procedures/usp_WARE_SaveMoveItem.sql:131-162` | **berichtigt** (Entscheid C-097, `WK` Q-WK-7 (c); Nachführung 17.12.2026): − an der Quelle und + am Ziel, das Stück zählt nur am neuen Fach; Einstellung `JournalPalletsRelocationAtBothBins` = `true` ab dem Stichtag für alle Lagerkunden (WR-M85, `WK` WR-81); der Prüflauf zeigt je Lagerkunde die Rechnung des Originals und die Berichtigung (7.3) |
| FW-26 | Die Handbuchung im Reiter «Artikel-Lagerung» ändert den Bestand eines Kundenartikels, ohne Zustand und Ort einer Seriennummer zu ändern; beim Auslagern darf der Bestand negativ werden. Bestand und Seriennummern laufen auseinander; der Nachtlauf sieht die Buchung nicht, L05 sieht sie (= `WK` F-WK-31) | `WK` 2.11; `WSQL/procedures/usp_WARE_SaveSimpleStorage.sql:18-19`; `WSQL/procedures/usp_WARE_SaveSimpleRemoval.sql:77-80` | WR-M75 bis WR-M79; `WK` 4.12 (Seriennummern, Journal und Bestand in einem Vorgang; nie negativ) |

### 4.12 Reine, getestete Funktionen

In `W/Application/Wms/Printing/WmsPrintRules.cs` (OD) und `W/Application/Wms/Reports/WmsReportRules.cs` (OL), je
mit Tests in `TW/Wms/Printing/` und `TW/Wms/Reports/`:

| Funktion | Regel |
|---|---|
| `WmsPrintRules.DeliveryNoteTitle(WmsDeliveryNoteVariant, bool isShownInScheduling)` | WR-M51 |
| `WmsPrintRules.OrderTypeLetter(int orderType, string orderTypeText)` | WR-M52 |
| `WmsPrintRules.DesiredDate(DateOnly? from, DateOnly? to, DateOnly today, string language)` | WR-M54 |
| `WmsPrintRules.TimeFrame(TimeOnly? depotFrom, TimeOnly? customerFrom, string dateTimeText)` | WR-M55 |
| `WmsPrintRules.TaskReference(int orderNumber, int taskNumber)` → «123456-M1» | WR-M50 |
| `WmsPrintRules.BinCode(…)` – nicht gebaut (Nachführung 17.12.2026): den Platzcode liefert Teil 1 (`IWmsLocationCodes`, ohne vollständigen Code `HasCode = false`) | WR-M62, WR-M71 |
| `WmsPrintRules.BinLevel(string? binAbbreviation)` → zwei Zeichen nach dem ersten «-» | WR-M62 |
| `WmsPrintRules.PointsDown(string? level)` → Pfeil ↓ bei Ebene «00» (neu 17.12.2026) | WR-M62 |
| `WmsReportRules.Turnover(decimal stock, decimal issued)` → `decimal?` | WR-M91 |
| `PalletCount.OfSerials` und `PalletCount.OfJournal` von Teil 1 (`WK` 4.11) – nicht in OL nachgebaut; die Listen rufen `CountSerialPalletsNowAsync` bzw. `CountJournalPalletsAsync` (`WK` 6.6). `WmsReportRules.OccupiedBins` entfällt (Nachführung 08.12.2026) | WR-M83, WR-M85 |
| `WmsReportRules.HasOpenRelocation(int relocationEntries, int status)` | WR-M90 |
| `ReservedQuantity.Of` von Teil 1 (`WK` 4.11) | WR-M96 |

---

## 5. Abläufe

Jede Maske öffnet über das Menü (`_auftrag-bau.md` «Oberfläche»), merkt ungespeicherte Eingaben (`ScreenProps`,
`H/web/src/app/screenProps.ts:40`) und fragt vor dem Schliessen. Speichern sendet die Versionsmarke mit; ein Konflikt
zeigt «von ‹Benutzer› geändert, neu laden?».

### 5.1 Lagerkunde

1. Öffnen: Liste der Lagerkunden laden; die erste (oder zuletzt gewählte) Zeile füllt das Formular und die Listen
   «Sparte» und «Standort».
2. «Neu ▾ Lagerkunde»: leeres Formular, Nummer vorgeschlagen (höchste + 1, Annahme); «Neu ▾ Sparte/Standort»: neue
   Zeile in der Liste unter dem gewählten Lagerkunden.
3. Speichern: ein Befehl von Teil 1 mit Kopf, Sparten und Standorten (wie das Original alles in einem speichert,
   `WCTX/CompanyDepartment:82-91`); Fehler am Feld.
4. Löschen (Zeile oder Lagerkunde): Rückfrage; der Server lehnt mit Verweisen ab (WR-M08).
5. «Portal-Konto anlegen»: nur mit Konto-Befehl von Teil 4; danach zeigt der Kasten Zustand und E-Mail des Kontos.

### 5.2 Kundenartikel

1. Lagerkunde wählen (Kopfzeile) → Gruppen, Kategorien, Hersteller, Artikel des Lagerkunden laden (Reiter «Liste»
   geblättert, «Allgemein» mit dem ersten Artikel).
2. «Neu»: neuer Artikel mit Lagerkunde; Pflicht Bezeichnung, Artikelnr., Gruppe (Annahme wie Artikel des ERP).
3. Bilder: «Bild hinzufügen» (Datei wählen, Beschreibung), Reihenfolge ziehen, löschen mit Rückfrage; Hochladen über
   die Route von Teil 1, Anzeige über die Bild-Route (Vorschau verkleinert durch Teil 1 oder im Browser).
4. Reiter «Artikel Seriennummern»: Artikel wählen → Seriennummern geblättert; markieren → «Etiketten drucken»
   (OD, WR-M60); «nicht gedruckte» markiert alle ohne Druckkennzeichen.
5. «Seriennummer suchen» (F3): Dialog, Treffer, Doppelklick springt zum Artikel (WR-M16).
6. «Drucken ▾»: «Artikelinfoblatt» (Dialog Gruppe, Artikel, mit Seriennummer), «Seriennummer-Etiketten» (wechselt in
   den Reiter «Artikel Seriennummern»). «Artikelnummer-Etiketten» entfällt (WR-M61; C-097, D-035).

### 5.3 Gruppe, Kategorie, Hersteller

(Hersteller entfällt, C-097 F-WM-9, D-035.) Lagerkunde wählen → Liste; Formular über der Liste; Neu, Speichern, Löschen (unbenutzt). Bei Wechsel des
Lagerkunden mit ungespeicherten Eingaben: «Änderungen speichern?».

### 5.4 Artikel-Preismodell

1. Lagerkunde, dann Preismodell wählen → Raster laden (eine Abfrage von Teil 1 mit Kategorien, Distanzen, Schritten,
   Preisen, Zuordnungen).
2. «Neues Preismodell», «Neuer Schritt» (Name, Auftragstyp), «Neue Distanz» (Name, Km von, Km bis): je ein Dialog,
   ein Befehl.
3. Preiszelle ändern → beim Verlassen der Zelle speichern (ein Befehl je Zelle, wie das Original
   `usp_ITEM_SaveItemPriceModelDetail`); Doppelklick auf Kopf eines Schritts bzw. einer Distanz → umbenennen/löschen.
4. Zelle wählen → Raster 2 zeigt die Zuordnung der Schritte je Auftragstyp; Häkchen setzen speichert; Raster 3 rechnet
   neu (WR-M29).

### 5.5 Auftrag Schnellerfassung

Bereich/Sparte → Kunde (Vorgabe aus dem Lagerkunden) → Dossiers des Kunden laden → Dossier, Checkliste; Lagerkunde
(und Sparte) → «Auftrag erstellen» → Befehl von Teil 1 → bei Erfolg Meldung «Auftrag ‹Nr› angelegt» und Öffnen der
Maske «Dossier» mit dem Dossier (`openScreen('Project', { recordId })`); bei Fehler bleibt die Maske gefüllt.
Nachführung 17.12.2026 (A-158): Die Wahl des Lagerkunden setzt Kunde, Bereich und Sparte und lädt sofort die erste
Seite (50) der offenen Dossiers des Kunden in der Sparte, ohne Suchtext; «Weitere Treffer – Suche eingrenzen.» zeigt,
dass es mehr gibt; ein Dossier eines anderen Kunden lehnt der Server mit `wms.order.dossier_not_of_customer` ab (WR-M31).

### 5.6 Auftrag: Möbel, Seriennummern, Lieferschein WMS

1. Der Rahmen des Auftrags fragt beim Öffnen einmal den WMS-Teil des Auftrags ab (Teil 1); ohne WMS-Teil erscheinen
   weder «Möbel» noch «Lieferschein WMS».
2. «Möbel»: Positionen der Etappe laden; «Neu» öffnet die Artikelauswahl (Kundenartikel des Lagerkunden); Menge,
   Preis, Raum, Auftragstyp in der Zeile ändern → Befehl von Teil 1 je Zeile mit Versionsmarke; Löschen mit Rückfrage
   (nur ohne Liefermenge, Teil 1).
3. ~~Zeile wählen → rechte Spalte zeigt ihre Seriennummern (WR-M45).~~ Entfällt (D-035).
4. «Lieferschein WMS» (Werkzeugleiste): Dialog mit Etappe (Vorgabe die gewählte), «an der Etappe ablegen» (Vorgabe
   aus 3.4) → `POST …/print/delivery-notes` → PDF öffnet sich; Hinweis, wenn nicht abgelegt (WR-M57).

### 5.7 Lager: Menü «WMS»

**Nachführung 17.12.2026 (A-152, D-035):** Es gibt kein Menü «WMS»; die Zeilen «WMS-Angaben…», «Fächer generieren…»
und «Fächer im Regal löschen…» entfallen in der Oberfläche, «Lagerplatz-Etiketten» ist ein Knopf nach «Drucken»,
«Lagerauftrag abschliessen…» nur der Knopf «Auftrag schliessen» im Dialog «aus Auftrag übernehmen» (WR-M70 bis WR-M74).

| Eintrag | Ablauf |
|---|---|
| WMS-Angaben… | Dialog zum gewählten Knoten (Lager, Geschoss, Regal: Kürzel; Regal zusätzlich Paletten je Block; Fach: Kürzel, Länge, Breite, Höhe) → Befehl von Teil 1 mit Versionsmarke des Orts → Baum neu laden |
| Fächer generieren… | nur auf einem Regal: Dialog mit Vorgaben (WR-M72) → Vorschau (Abfrage) → Rückfrage → Befehl → Baum neu laden |
| Fächer im Regal löschen… | nur auf einem Regal: Abfrage «n leer, m mit Inhalt» → Rückfrage → Befehl → Baum neu laden |
| Lagerplatz-Etiketten | gewählter Knoten (oder Ortsauswahl) → PDF (WR-M62); Hinweisliste der Fächer ohne Platzcode |
| Lagerauftrag abschliessen… | Dialog mit Etappenliste (Suche nach Auftrag, Dossier, Kunde, Datum; Quelle wie «aus Auftrag übernehmen», `LE` 8.4 `ListIssueTasks`) → Rückfrage mit Anzahl → Befehl von Teil 1; derselbe Knopf «Auftrag schliessen» steht im Dialog «aus Auftrag übernehmen» von LB (Einsatzstelle) |

### 5.8 Lager: Handbuchung der Kundenartikel (Reiter «Artikel-Lagerung»; Nachführung 08.12.2026)

Voraussetzung: `warehouse.stock.view` und `warehouse.wms.deskbookings.view` (Zeile «Lagerkunde», Auswahllisten,
Vorprüfung); zum Buchen `warehouse.stock.edit` und `warehouse.wms.deskbookings.edit` (3.5; Nachbesserung 08.12.2026).
Regeln WR-M75 bis WR-M79; Wirkung der Buchung `WK` 4.12 und `WK` 5 «Ablauf einer Handbuchung».

**A. Einlagern oder Korrektur ohne Auftrag** (ein Stück wurde gefunden, kam ohne Auftrag zurück oder wird neu erfasst)

1. Reiter «Artikel-Lagerung», Lagerkunde wählen → die Erfassung der Kundenartikel erscheint; Unterreiter «Artikel
   einlagern / Korrekturen».
2. Erfassung: Artikelgruppe (frei), Artikel wählen. Artikel mit Seriennummern: «Seriennummern…» öffnet den Dialog;
   Nummern tippen, einfügen oder scannen → «Prüfen» → «Übernehmen»; die Menge steht danach fest. Mengenartikel: Menge
   tippen.
3. Ziel wählen (Suche nach Platzcode); Beschreibung ist vorbelegt und änderbar → «Einzelner Artikel hinzufügen» legt
   die Zeile in die Liste. Weitere Zeilen ebenso; ein auf «Ziel» gezogenes Fach des Baums setzt das Ziel.
4. Sind Nummern dabei, die das System nicht kennt: Schalter «neue Seriennummern erfassen» setzen (sonst lehnt die
   Vorprüfung sie ab).
5. Knopf «Artikel einlagern» → bei neuen Nummern Rückfrage mit der Anzahl → Buchung. Danach: Seriennummern «an Lager»
   am Zielfach, Bestand des Fachs um die Anzahl höher, je Seriennummer eine Journalzeile, eine Lagerbewegung je Artikel
   und Fach.

**B. Auslagern ohne Auftrag** (ein Stück fehlt, ist zerstört oder verlässt das Lager ohne Lagerauftrag)

1. Unterreiter «Artikel auslagern»; Artikel wählen oder den Bestandsknoten aus dem Baum auf den Reiter ziehen (Artikel
   und Quelle sind dann vorbelegt).
2. Quelle wählen (Fächer mit Bestand) → «Seriennummern…»: die Nummern an der Quelle anhaken oder scannen →
   «Übernehmen». Mengenartikel: Menge tippen (höchstens der Bestand des Fachs).
3. «Einzelner Artikel hinzufügen» → Knopf «Artikel auslagern» → Buchung. Danach: Seriennummern «entsorgt» ohne Ort (dieselbe
   Wirkung wie die freie Auslagerung am Scanner), Bestand um die Anzahl tiefer.

**C. Umlagern** (ein Stück liegt im falschen Fach oder wird versetzt)

1. Unterreiter «Artikel umlagern»; Artikel, Quelle, Seriennummern bzw. Menge wie in B; Ziel wie in A.
2. Knopf «Artikel umlagern» → Buchung in einem Schritt. Danach: Seriennummern «an Lager» am Zielfach, eine
   Lagerbewegung mit Quelle und Ziel; es entsteht keine offene Umlagerung (anders als am Scanner mit Ausgang und Eingang).

**D. Auf einen Lagerauftrag buchen** (Auslagern einer Lieferung oder Einlagern einer Rücknahme ohne Scanner)

1. Unterreiter «Artikel auslagern» bzw. «Artikel einlagern / Korrekturen» → «aus Auftrag übernehmen» → Etappe wählen →
   die offenen Kundenartikel-Zeilen stehen in der Liste.
2. Je Zeile über den Knopf der Spalte «Seriennr.» die Seriennummern wählen (auslagern: an der Quelle; einlagern: tippen
   oder scannen); fehlende Quellen und Ziele über die markierten Zeilen setzen. Liegen die Stücke in mehreren Fächern,
   in der Erfassung denselben Artikel mit dem anderen Fach wählen und mit «Einzelner Artikel hinzufügen» eine weitere
   Zeile anlegen. Zeilen, die nicht geliefert werden, markieren und entfernen.
3. Knopf des Unterreiters → Rückfrage «… wird damit abgeschlossen …» → Buchung. Danach: Seriennummern «bei Kunde» bzw.
   «an Lager über Auftrag» mit Verweis auf die Zeile, Liefermenge der Zeilen erhöht, alle Kundenartikel-Zeilen der
   Richtung «abgeschlossen», die Etappe im Auftrag beim Auslagern nachgemeldet. Die Positionen der Gruppenarten 1 und 3
   bleiben offen bis «Lagerauftrag abschliessen» (5.7).

**E. Wenn der Server ablehnt:** Nichts ist gebucht. Die Liste bleibt stehen, die Meldungen stehen unter ihren Zeilen;
der Benutzer berichtigt und drückt den Knopf erneut (derselbe Vorgangsschlüssel). Typische Fälle: Seriennummer liegt
inzwischen in einem anderen Fach oder ist «bei Kunde»; Bestand des Fachs kleiner als die Zahl der Seriennummern
(Altabweichung, `WK` WR-95: zuerst klären, `WK` Q-WK-8); Etappe inzwischen am Scanner in Bearbeitung. Bei einer
Buchung «aus Auftrag» bleibt auch die Etappe, wie sie war: nicht gesperrt, Zeilen offen, eine Scanliste am Gerät
unberührt; nach der Berichtigung bucht derselbe Knopf mit demselben Vorgangsschlüssel (`WK` 5 «Ablauf einer
Handbuchung», Schritt 5d; Nachbesserung 08.12.2026).

**F. Artikel des Moduls Artikel:** Lagerkunde «–» wählen; der Reiter von LB erscheint mit seiner eigenen Liste
(unverändert, mit Valuta und «Mietartikel Rücknahme»).

### 5.9 Lager-Auswertungen

Auswertung wählen → Filterzeile zeigt nur deren Felder (Definitionen vom Server, `ListWmsReports`) → «Anzeigen» lädt
die erste Seite → Blättern → «Excel» lädt die ganze Liste als Datei (`ExportWmsReport`). Die letzte Auswahl je
Auswertung wird im Browser gemerkt (Annahme).

---

## 6. Schnittstellen

Muster nach `_auftrag-bau.md` («Muster für Ports», `H/docs/geschaeft/_auftrag-bau.md:284-307`) und `GP` 3: zuerst
`bool IsAvailable { get; }`, `CancellationToken` zuletzt, eine Datei je Port mit Datensätzen und `Unavailable…`,
Fehler `IntegrationErrors.Unavailable("<kurzname>")`, Adapter `internal sealed class …Adapter(ISender sender)`, Listen
über 200 Ids aufgeteilt. Zwischen Teil 1 und Teil 2 (derselbe Bereich `Wms`) gibt es **keine Ports**: Teil 2 liest
über die Leser-Schnittstellen von Teil 1 und ändert nur über dessen Befehle (`GP` 1.1 «Folge»).

### 6.1 Was Teil 2 von Teil 1 erwartet (Abgleich; Namen und Signaturen gelten aus `wms-kern-entwurf.md`)

| Zweck | erwartet (Vorschlag) | Art | benutzt von |
|---|---|---|---|
| Lagerkunden | `SearchWmsClients(string? Search, int Page, int PageSize)`, `GetWmsClient(Guid Id)`, `SaveWmsClient(…)` mit Sparten und Standorten, `DeleteWmsClient(Guid Id, uint Version)`; Leser `IWmsClientReader.GetManyAsync(ids)` mit Name, Nummer, Kürzel, Texten, Bereich | Abfrage, Befehl, Leser | OM; OD (Kopf/Fuss), OL (Namen) |
| Kundenartikel | `SearchWmsItems(Guid ClientId, bool ActiveOnly, string? Search, int Page, int PageSize)`, `GetWmsItem(Guid ItemId)`, `SaveWmsItem(…)`, `DeleteWmsItem(…)`; Bilder `ListWmsItemPictures`, `AddWmsItemPicture`, `UpdateWmsItemPicture`, `RemoveWmsItemPicture`, `GET …/pictures/{id}/content`; Leser mit Profil und erstem Bild als Bytes | wie oben | OM; OD (Infoblatt, Etiketten) |
| Ordnungsbegriffe | je Lagerkunde: Gruppen, Kategorien, Hersteller (Liste, Speichern, Löschen) | wie oben | OM; OL (Zubehör) |
| Seriennummern | `ListWmsItemSerials(Guid ItemId, int Page, int PageSize)`, `FindWmsSerials(string SerialNumberPrefix, int Take)`, `MarkWmsSerialsPrinted(IReadOnlyList<Guid> Ids)`; Leser für Etiketten (Id, Nummer, Artikel, Lagerkunde) | Abfrage, Befehl, Leser | OM, OA; OD |
| Preismodell | `GetWmsPriceModel(Guid ClientId, Guid ModelId)` (Raster), Befehle für Modell, Schritt, Distanz, Preis, Zuordnung; Preisregel `IWmsPriceCalculator.StepCosts(…)` für L01 | Abfrage, Befehl, Rechnung | OM; OL |
| Schnellerfassung | `CreateWmsQuickOrder(Guid DepartmentId, Guid? BranchId, Guid CustomerId, Guid? DossierId, Guid ChecklistId, Guid ClientId, Guid? ClientSiteId) : ICommand<WmsQuickOrderResult(Guid OrderId, int OrderNumber, Guid DossierId)>` | Befehl | OA |
| WMS-Teil des Auftrags | `GetWmsOrderPart(Guid OrderId)` (Lagerkunde, Sparte, Bearbeitungsstand je Etappe); Kundenartikel-Positionen `ListWmsTaskLines(Guid TaskId)`, `AddWmsTaskLine`, `UpdateWmsTaskLine`, `RemoveWmsTaskLine`; `ListWmsLineSerials(Guid TaskId)` | Abfrage, Befehl, Leser | OA; OD (Positionen des Lieferscheins), OL (L01, L16) |
| Lagerorte (WMS-Spalten; Server-Routen ohne Oberfläche, D-035) | `SetWmsLocationAttributes(Guid LocationId, uint Version, string? Abbreviation, decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, int? PalletSlotsPerBlock)`; `PreviewWmsBinGeneration(…)`, `GenerateWmsBins(Guid RackId, int BinFrom, int BinTo, int LevelFrom, int LevelTo, int LevelStep, decimal LengthCm, decimal WidthCm, decimal HeightCm)`; `PreviewWmsBinDeletion(Guid RackId)`, `DeleteWmsBinsInRack(Guid RackId)`; Kennzeichen «WMS-Lager» im Lesemodell des Baums | Befehl, Abfrage | OA; OD (Platzcode) |
| Lagerauftrag abschliessen | `CloseWmsOrderTask(Guid TaskId) : ICommand<int>` (Anzahl abgeschlossener Positionen) und `PreviewWmsOrderTaskClose(Guid TaskId) : IQuery<int>` | Befehl, Abfrage | OA |
| Historie und Paletten | Leser `IWmsStockHistoryReader`: Totale je Lagerkunde und Tag mit «Anzahl Lagerorte»; «Paletten (Seriennummern)» auf den heutigen Stand; «Paletten (Lagerjournal)» zum Datum (Nachführung 08.12.2026) | Leser | OL (L03, L04, L05, `xslager-desk-check`) |
| Handbuchung der Kundenartikel (Nachführung 08.12.2026) | Befehl `BookWmsDesk`; Abfragen `ListWmsDeskClients` (Nachbesserung 08.12.2026), `ListWmsDeskItems`, `GetWmsDeskItem`, `ListWmsDeskSources`, `ListWmsDeskTargets`, `ListWmsDeskSerials`, `CheckWmsDeskSerials`, `ListWmsDeskTasks`, `ProposeWmsDeskLines`; Routen `api/v1/warehouse/wms/desk-bookings…` – kein Vorschlag von Teil 2: Namen, Signaturen, Routen und Rechte stehen in `WK` 8.9 (Paket WH) | Befehl, Abfragen | OA |
| Zustandstexte | `WmsSerialStates.Text(int status, string language)`, Liste 1087 (Auftragstyp) | Regel | alle |
| Rechte | Konstanten der Präfixe aus 3.5 | Konstanten | alle |

Fehlt Teil 1 eine Abfrage, nennt das Paket sie im Bericht; es legt sie **nicht** selbst in einem Ordner von Teil 1 an
(`_auftrag-bau.md` Regel 1).

**Abgleich 26.11.2026 (verbindlich):**

| erwartet | gilt (`WK`) |
|---|---|
| `SearchWmsClients`, `GetWmsClient`, `SaveWmsClient` mit Sparten und Standorten, `DeleteWmsClient`, `IWmsClientReader` | Befehle `WK` 8.4 (`SaveWmsClient`, `SaveWmsClientBranch`, …; keine Standorte); Leser `IWmsClientDirectory` mit `GetPaperFactsAsync` (`WK` 6.6) |
| Kundenartikel und Bilder (`ListWmsItemPictures`, `AddWmsItemPicture`, `UpdateWmsItemPicture`, `RemoveWmsItemPicture`) | `WK` 8.4 `SearchWmsItems`, `GetWmsItem`, `SaveWmsItem`, `UploadWmsItemPicture`, `GetWmsItemPictureContent`, `DeleteWmsItemPicture`; Leser `IWmsItemCatalog`; Beschreibung und Reihenfolge eines vorhandenen Bildes: fehlt die Methode beim Bau, nennt OM sie im Bericht |
| Ordnungsbegriffe | `WK` 8.4 (Gruppen, Kategorien, Hersteller je Lagerkunde) |
| `ListWmsItemSerials`, `FindWmsSerials`, `MarkWmsSerialsPrinted`, Leser für Etiketten | `WK` 8.5 `SearchSerialNumbers`, `GetSerialNumber`, `MarkSerialsPrinted`; in OD der Vertrag `IWmsSerialReader` (`ListLabelsAsync`, `MarkPrintedAsync`) |
| `GetWmsPriceModel(ClientId, ModelId)`, Befehle je Modell, Schritt, Distanz, Preis, Zuordnung; `IWmsPriceCalculator.StepCosts` | `WK` 8.4 `GetWmsPriceModel(ClientId)`, `SaveWmsPriceModel` (ein Modell je Lagerkunde, `WK` WR-70; eine Zelle = Speichern des Modells mit Versionsmarke); `IWmsPriceCalculator.StepCostsAsync` |
| `CreateWmsQuickOrder(…)` | `WK` 8.7 `CreateWmsOrder(RequestId, ClientId, ClientBranchId, DossierId, ChecklistId, Order, Lines, Source = QuickEntry)`; Bereich, Sparte und Kunde der Maske filtern nur die Dossierauswahl (Bereich, Sparte, Kunde folgen aus dem Dossier, ohne Dossier das Monatsdossier nach `WK` WR-55); `RequestId` erzeugt die Maske einmal je Formular |
| `GetWmsOrderPart`, `ListWmsTaskLines`, `AddWmsTaskLine`, `UpdateWmsTaskLine`, `RemoveWmsTaskLine`, `ListWmsLineSerials` | `WK` 8.7 `GetWmsTask(TaskId)` (mit Seriennummern je Zeile), `SaveWmsOrderLines(TaskId, Changes)`; Leser `IWmsTaskDirectory`, `IWmsSerialReader.ListByLinesAsync` |
| `SetWmsLocationAttributes`, `PreviewWmsBinGeneration`, `GenerateWmsBins`, `PreviewWmsBinDeletion`, `DeleteWmsBinsInRack`, Kennzeichen «WMS-Lager» | `WK` 8.5 `SetLocationWmsAttributes(…, PalletCapacity, IsWmsWarehouse)`, `GenerateRackBins(RackId, Plan, DryRun)`, `DeleteRackBins(RackId, DryRun)`; `IWmsLocationAdmin.IsWmsWarehouseAsync` |
| `CloseWmsOrderTask`, `PreviewWmsOrderTaskClose` | `WK` 8.7 `CloseWmsTask(TaskId, DryRun)` |
| `IWmsStockHistoryReader` | `WK` 6.6 `IWmsStockHistoryReader.ListTotalsAsync` (liefert `WmsStockHistoryTotal(ClientId, RunDate, Pallets, TotalQuantity, LocationCount)`, ohne `Definition`), `CountSerialPalletsNowAsync(clientId)`, `CountJournalPalletsAsync(clientId, date)` (Nachführung 08.12.2026) |
| Handbuchung der Kundenartikel | `WK` 8.9: `BookWmsDesk(BookingId, ClientId, Mode, TaskId, RegisterNewSerials, Lines)` mit `WmsDeskLineInput(LineNumber, ItemId, Quantity, SerialNumbers, SourceLocationId, TargetLocationId, Description)`, Ergebnis `WmsBookingResult` mit `WmsBookingIssue(LineNumber, Rule, Message, IsWarning)`; die zehn Abfragen mit ihren DTO (seit Nachzug W6 mit `ListWmsDeskGroups`), darunter `ListWmsDeskClients() → WmsDeskClientDto(ClientId, Number, Abbreviation, Name)` und `ListWmsDeskSources(ItemId, Search, Take)`; Grenzen `WmsDeskLimits` (Seite und Abruf höchstens 200, Vorprüfung höchstens 2'000 Seriennummern, Vorschlag höchstens 200 Zeilen); elf Routen (Nachführung 17.12.2026: dazu `GET …/groups?clientId=` mit `ListWmsDeskGroups`, Gruppen des Lagerkunden für die Artikelwahl, höchstens 2'000; A-157) `POST desk-bookings`, `GET …/clients`, `…/groups`, `…/items`, `…/items/{itemId}`, `…/sources`, `…/targets`, `…/serials`, `POST …/serials/check`, `GET …/tasks`, `…/tasks/{taskId}/lines`; Rechte je Route: das Recht der Maske «Lager» **und** `warehouse.wms.deskbookings.view` bzw. `.edit` (Nachführung und Nachbesserung 08.12.2026) |
| `WmsSerialStates.Text`, Liste 1087 | `SerialStateRules.Text` (`WK` 4.11, 6.6), `IWmsTaskDirectory.ListLineTypesAsync` |
| Rechte | `WK` 4.9; die Präfixe aus 3.5 gelten |

### 6.2 Ports zu anderen Modulen

```csharp
// W/Application/Wms/Printing/Ports/WmsTaskPaperSource.cs (OD)   Namensraum Helios.Modules.Warehouse.Application.Wms.Printing.Ports
// P-WD1 – Daten des Auftrags für den Lieferschein WMS. Anbieter: Auftrag. Kurzname wms_task_paper_source.
public interface IWmsTaskPaperSource
{
    bool IsAvailable { get; }
    Task<Result<WmsTaskPaperFacts>> GetAsync(Guid orderId, Guid taskId, CancellationToken cancellationToken);
}
public sealed record WmsTaskPaperFacts(
    Guid OrderId, int OrderNumber, string OrderTitle, long? DossierNumber, Guid DepartmentId, Guid? CustomerId,
    string CustomerLanguage, string OrderingPartyName /* «Auftraggeber» */, string ResponsibleName, string ResponsiblePhone,
    string ContactName, string ContactPhone,
    Guid TaskId, int TaskNumber, string TaskName, DateOnly? DateFrom, DateOnly? DateTo, TimeOnly? DepotTimeFrom,
    TimeOnly? CustomerTimeFrom, string DateTimeText, bool IsShownInScheduling, string RemarkRichText, string Instruction,
    IReadOnlyList<WmsPaperAddress> Addresses);
public sealed record WmsPaperAddress(int Kind, string Name, string Company, string Street, string Extra, string PostalCode,
    string City, string Floor, string Lift, string Distance, string Phone1, string Phone2, string Mobile, string Remark);
// Ersatz-Umsetzung UnavailableWmsTaskPaperSource: IsAvailable = false; GetAsync → Fail(IntegrationErrors.Unavailable("wms_task_paper_source"));
// der Druck meldet dann «Auftragsdaten nicht verfügbar».

// W/Application/Wms/Printing/Ports/WmsDocumentArchive.cs (OD)
// P-WD2 – Ablage eines PDF an der Etappe. Anbieter: Dokumentablage (V-12, nicht gebaut). Kurzname wms_document_archive.
public interface IWmsDocumentArchive
{
    bool IsAvailable { get; }
    Task<Result<Guid>> StoreAsync(string ownerType, Guid ownerId, string fileName, string contentType, byte[] content, CancellationToken cancellationToken);
}
// Ersatz-Umsetzung: IsAvailable = false; StoreAsync → Fail(Unavailable("wms_document_archive")); der Druck meldet «nicht abgelegt».
// Liefert Teil 1 einen gleichwertigen Ablage-Port (Lieferschein, Portal-PDF), benutzt OD diesen; P-WD2 entfällt dann.
// Abgleich 26.11.2026: P-WD2 entfällt. OD legt über IWmsTaskDocumentStore.StoreAsync von Teil 1 ab (WK 6.6; Port IWmsDocumentArchive
// von Teil 1, ohne Anbieter die Ersatz-Ablage wms_task_documents).

// W/Application/Wms/Reports/Ports/WmsOrderFacts.cs (OL)
// P-WL1 – Auftrags- und Etappenangaben für Listen (L01, L12, L13, L16). Anbieter: Auftrag. Kurzname wms_order_facts.
public interface IWmsOrderFacts
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<WmsTaskFact>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListTaskIdsAsync(IReadOnlyCollection<Guid> orderIds, DateOnly from, DateOnly to, bool shownInSchedulingOnly, CancellationToken cancellationToken);
}
public sealed record WmsTaskFact(Guid TaskId, Guid OrderId, int OrderNumber, string OrderTitle, long? DossierNumber, int TaskNumber,
    string TaskName, DateOnly? DateFrom, int TaskStatus, bool IsShownInScheduling, bool IsDeleted, string FirstDeliveryAddressName);
// Ersatz-Umsetzung: leere Listen; die Listen zeigen dann Nummern ohne Titel mit Hinweis «Auftragsangaben nicht verfügbar».
// Abgleich 26.11.2026: P-WL1 entfällt; OL liest Etappen über IWmsTaskDirectory (WK 6.6), das über den Port IWmsOrderGateway
// von Teil 1 liest (mit ListTaskIdsAsync, DossierNumber, FirstDeliveryAddressName).
```

| Port | Adapter (Paket) | ruft im Auftrag (Zulieferung OD, `O/Application/Integration/WmsPrint/`) |
|---|---|---|
| P-WD1 `IWmsTaskPaperSource` | `I/Warehouse/Wms/Printing/WmsTaskPaperSourceAdapter.cs` (OD) | `GetWmsTaskPaperFacts(Guid OrderId, Guid TaskId) : IQuery<WmsTaskPaperFactsDto>` – liest `OrderEntry`, `OrderTask`, `OrderTaskAddress` und die Namen wie die Papiere des Auftrags (`O/Application/Papers/OrderPaperDirectory.cs`) |
| P-WD2 `IWmsDocumentArchive` | entfällt (Abgleich): Port von Teil 1 (`WK` 6.1) | – |
| P-WL1 `IWmsOrderFacts` | entfällt (Abgleich): `IWmsTaskDirectory` von Teil 1 | `ListWmsTaskFacts(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<WmsTaskFactDto>>` (≤ 200 Ids), `ListWmsTaskIds(IReadOnlyList<Guid> OrderIds, DateOnly From, DateOnly To, bool ShownInSchedulingOnly) : IQuery<IReadOnlyList<Guid>>` |

Die Abfrage `GetWmsTaskPaperFacts` im Auftrag ist nur angemeldet, ohne Route (`V` M-9), und liest ausschliesslich.
`ListWmsTaskFacts` und `ListWmsTaskIds` entfallen mit P-WL1 (Abgleich 26.11.2026; Teil 1 liefert `ListWarehouseTaskIds`,
`WK` 6.4).

### 6.3 Benutzte Verträge des Moduls (gebaut in W1–W3)

| Vertrag | Signatur | wofür |
|---|---|---|
| `IWarehouseNames` | `GP` 3.1 | Kunden-, Benutzer-, Bereichs-, Dossiernamen in Druck und Listen |
| `IWarehouseItemCatalog` | `GP` 3.1 | Artikelnummer und -text in der Sprache |
| `IWarehousePrintLayoutSource` | `GP` 3.1; `WarehousePrintLayout.ApplyTo(document)` | Seite, Logo, Briefkopf des Lieferscheins (WR-M56) |
| `IWarehouseTreeReader`, `LocationTree` | `LE` 8.3 | Pfad und Platzcode, Fächer unter einem Ort |
| `WarehouseAccess.GetScopeAsync` | `LE` 8.3 (`GP` G-W09) | Sichtbereich (WR-M98) |
| `IStockRepository`, `IStockJournalReader` | `LE` 8.3 | Bestand und Bewegungen (L06, L11, L14; L05 zählt Teil 1 über `CountJournalPalletsAsync`, 6.1) |

### 6.4 Was Teil 2 anbietet

| Name und Signatur (8.3, 8.4) | Recht | Route `api/v1/warehouse/wms/…` | Abnehmer |
|---|---|---|---|
| `PrintWmsDeliveryNote(Guid OrderId, Guid TaskId, bool StoreAtTask) : ICommand<WmsDeliveryNoteResult>` | `order.orders.view` | `POST print/delivery-notes` (PDF, Kopfzeilen `X-Helios-Warnings`, `X-Helios-Page-Count`, `X-Helios-Document-Id`) | Auftrag (OA) |
| `WmsDeliveryNoteFactory.Build(WmsDeliveryNoteSource, WmsDeliveryNoteVariant, WarehousePrintLayout?, DateOnly)` | – (modulintern) | – | Teil 4 (Bestätigungs-PDF, Varianten 2–4) |
| `PrintWmsSerialLabels(IReadOnlyList<Guid> SerialNumberIds, bool MarkPrinted) : ICommand<WmsPrintPdf>` | `warehouse.wms.items.view` (+ `.edit` für `MarkPrinted`) | `POST print/serial-labels` | Kundenartikel (OM) |
| `PrintWmsItemLabels` – entfällt mit dem Artikelnummer-Etikett (C-097, D-035; WR-M61); keine Route `print/item-labels` | – | – | – |
| `PrintWmsItemInfoSheets(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers) : IQuery<WmsPrintPdf>` | `warehouse.wms.items.view` | `POST print/item-info-sheets` | OM |
| `PrintWmsBinLabels(Guid LocationId) : IQuery<WmsPrintPdf>` | `warehouse.stock.view` | `POST print/bin-labels` | Lager (OA) |
| `ListWmsReports : IQuery<IReadOnlyList<WmsReportDefinitionDto>>` | `warehouse.wms.reports.view` | `GET reports` | OW |
| `GetWmsReport(WmsReportKind Kind, WmsReportFilter Filter, int Page, int PageSize) : IQuery<WmsReportPageDto>` | `warehouse.wms.reports.view` | `POST reports/{kind}/page` | OW |
| `ExportWmsReport(WmsReportKind Kind, WmsReportFilter Filter) : IQuery<WmsReportFile>` | `warehouse.wms.reports.view` | `POST reports/{kind}/excel` (`application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`) | OW |
| `GetWmsDeskCapabilities : IQuery<WmsDeskCapabilitiesDto(bool OrderFacts, bool PaperSource, bool DocumentArchive)>` | Anmeldung | `GET desk/capabilities` | Oberfläche (`V` M-7) |
| `IWmsOrderConfirmationDocument.RenderAsync(Guid OrderId, Guid TaskId, WmsConfirmationKind Kind, string Language) : Task<Result<WmsPdf>>` (Datei `W/Application/Wms/Printing/WmsOrderConfirmationDocument.cs`; Abgleich 26.11.2026 mit Portal B-10: `WmsConfirmationKind` Order = Variante 2, Reservation = 3, Change = 4; baut aus P-WD1, `IWmsDeliveryNoteData` und `WmsDeliveryNoteFactory`, speichert nicht) | – (modulintern) | – | Teil 4 (WP4) |

Muster der PDF-Antwort: `H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Api/InvoicePrintController.cs`
(Kopfzeile «X-Helios-Warnings»). Routen der Masken liefert Teil 1.

### 6.5 Einsatzstellen in gebauten Oberflächen (setzt der Koordinator nach der Welle von OA ein, W6)

| Maske | Datei | Einsatz | Signatur |
|---|---|---|---|
| Auftrag | `EXT` (benannte Änderung OA: neuer Platz) | `positionTabs: PositionTabExtension[]` – Unterreiter von «Details/Adressen», nach «Dienstleistung» angezeigt | `export interface PositionTabExtension { key: string; title: string; appliesTo: (orderId: string) => boolean \| Promise<boolean>; component: (props: TaskTabProps) => JSX.Element }` |
| Auftrag | `PG` (benannte Änderung OA) | rendert die Einträge aus `positionTabs` als `TabButton` nach «Dienstleistung»; (Ausblenden von Positionen entfällt: Teil 1 führt Kundenartikel als eigene Zeilen, `WK` E-2) | – |
| Auftrag | `EXT` (Zeile des Koordinators) | `positionTabs.push(...wmsPositionTabs)`; `orderActions.push(...wmsOrderActions)` (Schlüssel `wmsDeliveryNote`, nach `papers`) | 8.6 |
| Lager | `WEB/warehouse/structure/WarehousePage.tsx` (Datei von LS, `GP` 1.2) | `{/* Gesamtplan: WmsWarehouseMenu (WMS Teil 2) */}` in der Werkzeugleiste nach «Drucken» | `WmsWarehouseMenu({ selectedNode, onChanged })` |
| Lager | Dialog «aus Auftrag übernehmen» in `WEB/warehouse/bookings/` (Datei von LB) | `{/* Gesamtplan: WmsCloseTaskButton (WMS Teil 2) */}` in der Knopfleiste des Dialogs (Original `WCTX/Warehouse:735`) | `WmsCloseTaskButton({ taskId, onClosed })` |
| Lager, Reiter «Artikel-Lagerung» (Nachführung 08.12.2026) | `WEB/warehouse/structure/WarehousePage.tsx:401` (Datei von LS) | an der Stelle von `<ItemStorageTab selectedNode={selectedRef} droppedNode={droppedNode} onBooked={…} />` steht die Hülle `<WmsItemStorageSwitch selectedNode={selectedRef} droppedNode={droppedNode} onBooked={…} />` mit denselben Eigenschaften; der Import von `ItemStorageTab` in `WarehousePage.tsx:19` entfällt. Ohne `warehouse.wms.deskbookings.view` rendert die Hülle nur `ItemStorageTab`; die Maske verhält sich dann wie vor dem Einsatz | `WmsItemStorageSwitch(props: ItemStorageTabProps): JSX.Element` (8.6) |
| Lager, Reiter «Artikel-Lagerung», Zeile «Lagerkunde» am Platz des Originals (Nachbesserung 08.12.2026) | `WEB/warehouse/bookings/ItemStorageTab.tsx:63-70` und zwischen `:535` und `:537` (Datei von LB; eingetragen nur vom Koordinator, 8.8) | in `ItemStorageTabProps` nach `onBooked` die optionale Eigenschaft `filterRow`; der Reiter gibt sie mit `{filterRow}` zwischen Meldungsband und Erfassung aus (unter Unterreitern `:477-483` und Leiste `:486-522`, vor dem `<fieldset>` der Erfassung `:538`). Ohne die Eigenschaft ändert sich am Reiter nichts. Lehnt der Koordinator die Ergänzung ab, steht die Zeile in beiden Varianten über den Unterreitern, und die Abweichung kommt als eigene Zeile ins Verzeichnis 9.2 | `/** Zeile zwischen Leiste und Erfassung (WMS: «Lagerkunde»). */ filterRow?: ReactNode` |
| Dossier | – | nur Öffnen über `openScreen('Project', { recordId })` | `H/web/src/app/screenProps.ts:37` |

### 6.6 Zulieferungen Shared (Paket OX)

| Baustein | Datei | Bemerkung |
|---|---|---|
| `PrintBarcode` (Code 128, QR) | neu `SH/Printing/PrintCodes.cs`; Zeichnen neu `SP/Barcodes/**`; benannt `SP/PrintDocumentBuilder.cs`, `SP/PrintDocumentChecker.cs` (wie 8.1) | ersetzt `LE` VL-5 (`PrintQrCode`, `LE:513`); hat der Koordinator VL-5 schon gebaut, fügt OX nur Code 128 hinzu und `PrintQrCode` bleibt |
| `PrintPicture` (Bild im Fluss) | dieselben Dateien | für Infoblatt (und später Kundenlager) |
| `ISpreadsheetWriter` (`.xlsx`) | neu `SH/Spreadsheets/ISpreadsheetWriter.cs`, `SP/Spreadsheets/XlsxWriter.cs` | `System.IO.Compression.ZipArchive`, keine neue Abhängigkeit; Registrierung `PrintingServiceCollectionExtensions.cs` (Koordinator) |

### 6.7 Kundenlager, Mietkonto, Kunde, Artikel

Keine Schnittstelle zu Kundenlager und Mietkonto (keine gemeinsamen Daten; `KE` 3.2 Punkt 4, `GL` 4.7). Kunde und
Artikel nur über die modulweiten Ports (6.3) und über Teil 1 (Kundenartikel als eigener Stamm `wms_items`, `WK` E-1).

---

## 7. Übernahme der WMS-Daten

### 7.1 Grundsatz

Teil 2 übernimmt **keine** Tabelle: Seine Masken, Drucke und Listen zeigen die Daten, die Teil 1 und der Lagerkern
übernehmen. Teil 2 liefert zwei Läufe, die **nichts schreiben**: einen Prüflauf, der die Kennzahlen der Listen mit
den Altdaten vergleicht (7.3), und einen Bericht der Rechte der WMS-Rollen (7.4). Exporte laufen nur lesend über
`python scripts/20_export_masterdata.py` (feste Spaltenliste, kein `SELECT *`, keine Passwortspalten;
`scripts/20_export_masterdata.py:1-16`, `:36-41`); Aufruf der Läufe wie `GP` 5:
`Helios.LegacyImport <befehl> --dir <Export-Ordner> --tenant <Guid> [--report]`.

### 7.2 Reihenfolge (nach `GP` 5 und Teil 1)

| Schritt | nach | Befehle | Für Teil 2 nötig |
|---|---|---|---|
| 0 | `GP` Schritt 0 | `identity`, `departments`, `countries`, `item-groups`, `items`, `customers`, `addresses`, `dossiers`, `orders`, `order-tasks`, `order-positions`, `order-task-addresses` … | Kunden, Dossiers, Aufträge, Etappen, Adressen der Lageraufträge (ERP-Gegenstücke, `GL` 3.3) |
| 1–3 | `GP` Schritte 1–3 (W1–W3) | `rent-*`, `warehouse-locations` → `warehouse-stock` → `warehouse-movements --from-year 2020` → `warehouse-inventories`, `customer-goods` | Lagerbaum des ERP (WMS-Lager hängen daneben) |
| 4 | Teil 1 (W5, `GL` 7.6) | die WMS-Befehle in der Reihenfolge von `wms-kern-entwurf.md` Abschnitt 7 (Namen dort): Lagerkunden mit Sparten → Gruppen, Kategorien, Hersteller → Kundenartikel und Bilder → WMS-Lagerorte mit Kürzeln, Massen, Paletten → Bestände und Lagerjournal → Seriennummern und Journal (beider Datenbanken) → WMS-Teil der Aufträge mit Kundenartikel-Positionen → Preismodell → Historie (Totale) | alle Masken, Druck und Listen |
| 5 | Teil 2 (W6) | `xslager-desk-check` (Prüflauf, 7.3), `xslager-desk-rights` (Bericht, 7.4) | Abnahme der Listen; Vergabe der Rechte |

### 7.3 Prüflauf `xslager-desk-check` (Paket OL)

Liest **keine eigenen Exporte**, sondern die WMS-Exporte von Teil 1 im angegebenen Ordner (Seriennummern mit
Zustand, Artikel, Fach und Lagerkunde; Bestände und Lagerjournal des WMS; Historie-Totale und -Läufe) und rechnet je
Lagerkunde die Werte aus den Exporten gegen das, was die Listen in Helios liefern. Seit dem Entscheid vom 08.12.2026
zählt Helios wie das Original; erwartet wird deshalb Gleichheit, ausser in L05 bei Umlagerungen (berichtigt nach C-097,
Nachführung 17.12.2026), und jede Abweichung wird mit ihrem Grund gezeigt:

| Prüfung | alt (aus den Exporten) | neu (Helios) | Erwartung |
|---|---|---|---|
| Seriennummern je Zustand | Zählung je `intStatus` | L14 gruppiert | gleich |
| «Paletten (Seriennummern)» heute (L03) | Gruppen Artikel × Bestandszeile unter den Seriennummern im Zustand 1, ohne Zubehör (`…GetPalettePerCustomer.sql:71-95`) | WR-M83 | gleich; ein Unterschied entsteht nur bei Mengenartikeln (Original: Artikelcode-Zeile im Zustand 1; Helios: Bestand > 0; `WK` A-WK-06) und wird je Artikel gezeigt |
| Bestand je Kundenartikel | Summe der WMS-Bestände | `stock_balances` | gleich |
| letzter Historien-Tag (L04) | `decTotalPalette`, `decTotalQty` des letzten übernommenen Laufs und die Zahl der verschiedenen Platzpfade seiner Detailzeilen, soweit der Export sie liefert (`WK` 7.1) | WR-M84 am selben Tag | gleich (L04 liest den übernommenen Lauf) |
| «Paletten (Lagerjournal)» am Tag des Exports (L05) | aus dem Lagerjournal zweimal gerechnet: nach der Regel des Originals (Umlagerung mit Herkunft und Ziel nur am Ziel, `…DateTotal.sql:29-39`) und mit der Berichtigung (− an der Quelle und + am Ziel) | WR-M85 | Helios = **zweite** Zahl, die Berichtigung (C-097, `WK` Q-WK-7 (c); Nachführung 17.12.2026): der Prüflauf rechnet mit der Einstellung des Hosts (`UseHostWmsSettings`) und meldet, wenn Werkzeug und Host verschieden eingestellt sind. Die Differenz zur ersten Zahl (Rechnung des Originals) ist die Wirkung von FW-25 und wird je Lagerkunde gezeigt, nicht als Fehler |
| beide Palettenzahlen nebeneinander | – | «Paletten (Seriennummern)» und «Paletten (Lagerjournal)» am Tag des Exports | Unterschied je Lagerkunde gezeigt, nicht als Fehler (Grundlage für die Antwort auf `WK` Q-WK-7) |
| Fächer ohne vollständigen Platzcode | – | Zählung (WR-M62) | 0 oder Liste für die Bereinigung vor dem Stichtag |

Der Bericht (`xslager-desk-check-report.json`) nennt nur Lagerkunden-Nummern, alte Schlüssel und Zahlen.

### 7.4 Bericht der Rechte `xslager-desk-rights` (Paket OW)

Neue Exporte, nur lesend, aus der WMS-Datenbank (`IMP/exports/xslager-desk-rights.<Name>.sql`; der zweite Teil
des Dateinamens ist der Name der Ausgabedatei, `scripts/20_export_masterdata.py:84-99`):

| Datei | Abfrage (feste Spalten) | Zeilen |
|---|---|---|
| `xslager-desk-rights.WMS_RightsRole.sql` | `SELECT intRoleID, strRoleName, IsWebAPI, dbStatus FROM tblRole` | 8 |
| `xslager-desk-rights.WMS_RightsContextAccess.sql` | `SELECT intRoleID, ContextID, IsEnabled, IsVisible, IsReadonly, IsDelete, dbStatus FROM xst_ContextAccess` | 345 |
| `xslager-desk-rights.WMS_RightsUserCompany.sql` | `SELECT intUserID, intCompDepID, intRoleID, IsAdministrator, dbStatus FROM tblUserCompany` | 182 |
| `xslager-desk-rights.WMS_RightsUser.sql` | `SELECT intUserID, intAbacusID, strUserName, dbStatus FROM tblUser` | 184 |

Abgleich 26.11.2026: Namen mit `WMS_` wie alle WMS-Exporte; jede Abfrage liefert zusätzlich `DB_NAME() AS strSourceDb`
und filtert `WHERE DB_NAME() = N'XS_WMS_DATA_Welti'` (`WK` 7.2). Aufruf: `python scripts/20_export_masterdata.py --db
XS_WMS_DATA_Welti --only xslager-desk-rights` – `--only` ist **Pflicht**, sonst liefen alle ERP-Abfragen gegen die WMS-Datenbank (`scripts/20_export_masterdata.py:76-79`). Der
Lauf schreibt nichts; er bildet je WMS-Rolle die Benutzer (über die Personal-Nr. auf die Helios-Benutzer,
`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Domain/Identity/User.cs:131`) und ihre Rechte auf
den WMS-Kontexten auf die Helios-Masken ab: `CompanyDepartment` → `WmsClient`, `Item` → `WmsItem`, `ItemGroup` →
`WmsItemGroup`, `ItemCategory` → `WmsItemCategory`, `ItemPriceModel`, `OrderAdd`, `Warehouse` → Zusatzrechte der Maske «Lager» **und** die Maske der Rechte `WmsDeskBooking`
(«Anzeigen» und «Ändern» der WMS-Maske «Lager» → `warehouse.wms.deskbookings.view` bzw. `.edit`; Nachbesserung 08.12.2026),
`Order` (Kennungen `WIDX`). Der Administrator vergibt danach die Rechte in «Zugriffsberechtigung» (Frage F-WM-6).

### 7.5 Mengen (Altbestand, `INV`)

| Gegenstand | Zeilen | Bedeutung für Teil 2 |
|---|---|---|
| Lagerkunden / Sparten / Standorte | 11 / 12 / 0 | Maske «Lagerkunde» |
| Kundenartikel (inkl. Kopien von ERP-Artikeln) / Bilder | 3'453 / 2'267 (1'227 MB) | Liste geblättert; Bilder nur über Route, nie in einer Antwort mit vielen Artikeln |
| Gruppen / Kategorien / Hersteller | 156 / 61 / 74 | Auswahllisten |
| Seriennummern / Journal (WMS) | 37'677 / 80'382 | Reiter, Etiketten, L02–L15; grösste Liste rund 38'000 Zeilen |
| Lagerorte (Lager / Geschoss / Regal / Fach) | 6 / 15 / 29 / 3'393 | Lagerplatz-Etiketten (Druck je Geschoss, WR-M65) |
| Bestände / Lagerjournal | 2'919 / 29'159 | L05, L06, L11, L14 |
| Aufträge / Etappen / Positionen | 6'321 / 6'383 / 23'924 | «Möbel», L01, L16 |
| Preismodell (Modell / Schritt / Zuordnung / Distanz / Preis) | 4 / 29 / 20 / 5 / 32 | Maske «Artikel-Preismodell» |
| Historie Totale / Detail | 11'268 / 2'522'570 | nur Totale, mit «Anzahl Lagerorte» je Lauf aus dem Export (`WK` 7.1), für L04 (WR-M84) |
| Rechte / Rollen / Benutzerzuordnungen | 345 / 8 / 182 | Bericht 7.4 |

### 7.6 Nicht übernommen und Hinweise an Teil 1

- Nicht übernommen: `xst_tmpSerialNo` (0), die Berichtsvorlagen `.lst`/`.lbl` (Layouts entstehen neu als
  `PrintDocument`), die Excel-Mappen selbst (sie enthalten keine Daten, nur Verbindungen), die Druckwarteschlange
  (`GL` 3.3).
- **Hinweis an Teil 1:** Das Exportskript schreibt jede Datei nach dem zweiten Teil des Dateinamens in denselben
  Ordner (`scripts/20_export_masterdata.py:84-99`). WMS-Exporte mit Tabellennamen wie `tblItem` oder `tblOrder`
  überschrieben die ERP-Exporte (wie `GP` G-W05); die WMS-Abfragen brauchen eigene Namen (z. B. `….wmsItem.sql`) oder
  einen eigenen Ausgabeordner. – Erledigt: alle WMS-Exporte heissen `<befehl>.WMS_<Name>.sql` (`WK` 7.2, `GL` 7.4).
- **Hinweis an Teil 1** (Nachführung 08.12.2026): L04 liest die Läufe der Bestandshistorie (Totale mit «Anzahl
  Lagerorte» je Lauf, `WK` WR-82); L05, L06 und L11 rechnen aus Bewegungen und Seriennummern-Journal. Die
  Historien-Detailzeilen (`GL` F-9) braucht Teil 2 nicht, solange die Übernahme «Anzahl Lagerorte» je Lauf mitliefert
  (`WK` 7.1, Q-WK-1).

---

## 8. Baupakete

### 8.0 Abgleich (verbindlich)

- **Wellen (Stand 08.12.2026, `GL` 7.6).** Die Lager-Welle W4 (KO, LN, PL, PO, NZ) läuft ohne WMS-Pakete. OX in **W5**
  (gleichzeitig mit Teil 1; nur Shared-Ordner). OD, OL, OM, OA, OW in **W6**, nach dem Zusammenführen von Teil 1
  (darunter WH mit den Routen `desk-bookings`, `WK` 8.9). Gebaut und benutzt werden aus W1–W4: LK (modulweite Ports,
  Baum, Sichtbereich), LS (`WarehousePage.tsx`, `SearchLocationOptions`), LB (Reiter «Artikel-Lagerung», Dialog «aus
  Auftrag übernehmen»), LD (Muster der Drucklisten). Innerhalb von W6 programmieren die Pakete gegen die Signaturen der
  anderen (OA und OW gegen OD/OL, OL gegen die Auftragsabfragen von OD; `_auftrag-bau.md` Regel 1).
- **Ordner.** Teil 2 benutzt im Bereich `Wms` nur `Printing/` und `Reports/` (Teil 1 nach `GL` 4.1: `Clients`,
  `Items`, `Serials`, `Orders`, `Bookings`, `Pricing`, `History`, `Migration`; Teil 3 `Devices`; Teil 4 `Portal`;
  Teil 5 `Tracking`; die Handbuchung der Kundenartikel liegt bei Teil 1 in `DeskBookings`, `WK` 8.1) und in der
  Oberfläche `WEB/warehouse/wms/{clients,items,catalog,pricing,shared,orders,structure,desk,reports}/`
  (Teil 3 `scanner/`; `desk/` neu 08.12.2026 für die Handbuchung, Paket OA). In der Übernahme die Dateien `IMP/XsLagerDesk*.cs` und `IMP/exports/xslager-desk-*.sql` (Teil 1
  benutzt nach Annahme `IMP/Wms*.cs` und `IMP/exports/wms-*.sql`). Im Auftrag `O/Application/Integration/WmsPrint/**`
  (Teil 1 benutzt nach Annahme `…/Integration/Wms/**`). Wählt Teil 1 andere Ordner, passt der Koordinator die
  Zuordnung an, bevor die Welle von Teil 2 beginnt. Abgleich 26.11.2026: Teil 1 benutzt `Common`, `Clients`, `Items`, `Pricing`,
  `Locations`, `Serials`, `History`, `Bookings`, `Orders`, `IMP/Wms*.cs` (ohne die Dateien der Teile 3 und 5) und
  `O/Application/Integration/Wms/**` (`WK` 8.1); keine Überschneidung.
- **Keine Migration**, keine Tabelle, keine Spalte. Kein Paket ändert eine Datei von Teil 1, `LE`, `ME`, `KE` oder `MS`
  ausser den benannten Änderungen in 8.1.
- **Teil 4** benutzt `IWmsOrderConfirmationDocument` (OD, 6.4) für seine Bestätigungs-PDF (gleiche Welle, gegen die Signatur).

### 8.1 Übersicht

| Paket | Aufgabe | Ordner und Dateien (nur diese) | Voraussetzung | Tests |
|---|---|---|---|---|
| **OX** Zulieferung Shared (W5) | Bausteine `PrintBarcode` (Code 128, QR) und `PrintPicture`; Excel-Schreiber `ISpreadsheetWriter` | neu `SH/Printing/PrintCodes.cs`, `SH/Spreadsheets/**`, `SP/Barcodes/**`, `SP/Spreadsheets/**`; benannt `SP/PrintDocumentBuilder.cs` (zwei Fälle im Baustein-Wechsel, `:586-601`), `SP/PrintDocumentChecker.cs` (zwei Prüfungen, `:78-105`) | – | `TSP/Barcodes/**`, `TSP/Spreadsheets/**`, `TSP/Pictures/**` |
| **OD** Druck WMS (W6) | Lieferschein WMS (mit Ablage über Teil 1), Seriennummer- und Lagerplatz-Etiketten (Artikelnummer-Etiketten entfallen, C-097, D-035), Infoblatt; Port P-WD1 (P-WD2 entfällt); Abfrage `GetWmsTaskPaperFacts` im Auftrag; `IWmsOrderConfirmationDocument` für Teil 4; Einstellungen; Fähigkeiten | `W/Application/Wms/Printing/**`, `W/Api/Wms/Printing/**`, `I/Warehouse/Wms/Printing/**`, `O/Application/Integration/WmsPrint/**` | OX, Teil 1, LK | `TW/Wms/Printing/**`, `TI/Warehouse/Wms/Printing/**`, `TO/Integration/WmsPrint/**` |
| **OL** Listen (W6) | 16 Auswertungen, Blättern, Excel-Export; Prüflauf `xslager-desk-check` (P-WL1 entfällt) | `W/Application/Wms/Reports/**`, `W/Infrastructure/Wms/Reports/**`, `W/Api/Wms/Reports/**`, `IMP/XsLagerDeskCheck*.cs` | OX, Teil 1 (Verträge `WK` 6.6), LK | `TW/Wms/Reports/**`; Prüflauf mit `--dry-run` |
| **OM** Masken Stammdaten (W6) | Lagerkunde, Kundenartikel, Gruppe, Kategorie, Artikel-Preismodell (~~Hersteller~~ entfällt, D-035); gemeinsame Bausteine | `WEB/warehouse/wms/clients/**`, `WEB/warehouse/wms/items/**`, `WEB/warehouse/wms/catalog/**`, `WEB/warehouse/wms/pricing/**`, `WEB/warehouse/wms/shared/**` | Routen Teil 1; Druckrouten OD (Signatur) | `npx --no-install tsc --noEmit` |
| **OA** Auftrag und Lager (W6) | Schnellerfassung; Unterreiter «Möbel», Lieferschein WMS (~~Seriennummern der Position~~ entfällt, D-035); Knopf «Lagerplatz-Etiketten» und «Auftrag schliessen» im Dialog «aus Auftrag übernehmen» (A-152; ~~Menü «WMS»~~); **Handbuchung der Kundenartikel** im Reiter «Artikel-Lagerung» (Hülle mit «Lagerkunde», Erfassung, Dialoge; Nachführung 08.12.2026) | `WEB/warehouse/wms/orders/**`, `WEB/warehouse/wms/structure/**`, `WEB/warehouse/wms/desk/**`; benannt `EXT` (neuer Platz `positionTabs`), `PG` (Anzeige der Einträge); keine Datei von LB oder LS (die benannten Zeilen in `ItemStorageTab.tsx` und `WarehousePage.tsx` trägt der Koordinator ein, 8.8) | Routen Teil 1, darunter `desk-bookings` von WH (`WK` 8.9, zusammengeführt); OD; OM (`shared/`, Signatur); LB und LS gebaut | Typprüfung; Prüfliste der Handbuchung (8.9) |
| **OW** Auswertungen, Menü, Rechte (W6) | Maske «Lager-Auswertungen»; Zeilen für Menü, Masken-Katalog, Rechte und `screens.tsx` aller Pakete; Bericht `xslager-desk-rights` mit Exporten | `WEB/warehouse/wms/reports/**`, `IMP/XsLagerDeskRights*.cs`, `IMP/exports/xslager-desk-rights.*.sql` | OL (Signatur) | Typprüfung; Bericht mit `--dry-run` |

Bei weniger Agenten: 5 → OX · OD · OL · OM · OA+OW; 4 → OX+OD · OL+OW · OM · OA; 3 → OX+OD+OL · OM · OA+OW.

**Erster nutzbarer Stand:** Teil 1 + OM (Lagerkunde, Kundenartikel, Ordnungsbegriffe, Preismodell) mit den Altdaten.
**Zweiter Stand:** + OD + OA (Auftrag, Lager mit der Handbuchung der Kundenartikel, Druck). **Dritter Stand:** + OL + OW (Listen, Rechte-Bericht). Vor dem
Stichtag alle drei (C-079).

### 8.2 Signaturen OX (Shared)

```csharp
// SH/Printing/PrintCodes.cs   Namensraum Helios.Shared.Application.Printing
public enum PrintBarcodeSymbology { Code128 = 1, QrCode = 2 }

/// Strichcode im Fluss. Code 128: Zeichen 32–126, höchstens 80 (Zeichensatz B, Prüfziffer Modulo 103);
/// QR: höchstens 500 Zeichen UTF-8, Fehlerkorrektur M (QRCoder wie SP/PaymentSlip/SwissQrMatrix.cs). Die Fläche ist
/// WidthMm × HeightMm (QR: Quadrat mit der kleineren Seite); ShowText: Klartext darunter in 8 pt.
public sealed record PrintBarcode(string Text, PrintBarcodeSymbology Symbology, double WidthMm, double HeightMm,
    bool ShowText = false, PrintAlignment Alignment = PrintAlignment.Left) : PrintBlock;

/// Bild im Fluss (PNG, JPEG), eingepasst in MaxWidthMm × MaxHeightMm, Seitenverhältnis bleibt; Inhalt höchstens 10 MB.
public sealed record PrintPicture(PrintImage Image, double MaxWidthMm, double MaxHeightMm,
    PrintAlignment Alignment = PrintAlignment.Left) : PrintBlock;
// PrintDocumentChecker: leerer Text, unzulässige Zeichen, Fläche ≤ 0 oder grösser als die Satzfläche → PrintDocumentException.

// SH/Spreadsheets/ISpreadsheetWriter.cs   Namensraum Helios.Shared.Application.Spreadsheets
public enum SpreadsheetValueKind { Text = 1, Integer = 2, Decimal = 3, Percent = 4, Date = 5, DateTime = 6, Boolean = 7 }
public sealed record SpreadsheetColumn(string Header, SpreadsheetValueKind Kind, double WidthChars);
public sealed record SpreadsheetSheet(string Name, IReadOnlyList<string> TitleLines, IReadOnlyList<SpreadsheetColumn> Columns,
    IEnumerable<IReadOnlyList<object?>> Rows);   // Name ≤ 31 Zeichen ohne []:*?/\ ; höchstens 1'048'575 Zeilen
public interface ISpreadsheetWriter
{
    /// Schreibt eine .xlsx-Datei (Office Open XML, Inline-Strings, Kopfzeile fett und fixiert, Datum dd.MM.yyyy,
    /// Zahlen #'##0.00, Prozent 0.00 %). Zellen: string, int, long, decimal, double, DateOnly, DateTime, bool, null.
    byte[] Write(IReadOnlyList<SpreadsheetSheet> sheets);
}
// SP/Spreadsheets/XlsxWriter.cs: internal sealed class XlsxWriter : ISpreadsheetWriter (System.IO.Compression.ZipArchive, XmlWriter)
// SP/Barcodes/Code128.cs: internal static class Code128 { public static IReadOnlyList<int> Modules(string text); }  // Balkenbreiten 1–4
// SP/Barcodes/BarcodeDrawing.cs: internal static class BarcodeDrawing (MigraDoc-Zeichnung als Bild; QR über QRCoder)
```

### 8.3 Signaturen OD (Druck)

```csharp
// Namensraum Helios.Modules.Warehouse.Application.Wms.Printing
public sealed record WmsPrintPdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Warnings);

// --- Lieferschein WMS ---
public enum WmsDeliveryNoteVariant { DeliveryNote = 1, OrderConfirmation = 2, ReservationConfirmation = 3, ChangeConfirmation = 4 }
public sealed record PrintWmsDeliveryNote(Guid OrderId, Guid TaskId, bool StoreAtTask) : ICommand<WmsDeliveryNoteResult>;
public sealed record WmsDeliveryNoteResult(WmsPrintPdf Pdf, bool Stored, Guid? DocumentId, string? NotStoredReason);
public sealed record WmsClientPaperFacts(Guid ClientId, int Number, string Name, Guid? DepartmentId,
    string HeaderRichText, string FooterRichText);                       // WR-M56; Texte in der Sprache des Kunden
public sealed record WmsDeliveryNoteLine(string ItemNumber, string ItemName, decimal Quantity, int OrderType,
    string OrderTypeText, string Room, int GroupTypeNumber, bool IsWarehouseRent);
public sealed record WmsDeliveryNoteSource(WmsTaskPaperFacts Task, WmsClientPaperFacts Client,
    IReadOnlyList<WmsDeliveryNoteLine> Lines, string Language);
public static class WmsDeliveryNoteFactory   // rein, getestet; auch für Teil 4
{
    /// WR-M50 bis WR-M59. Filtert die Zeilen nach WR-M52, setzt Titel, Kopf/Fuss, Legende; layout null → A4 ohne Briefkopf.
    public static PrintDocument Build(WmsDeliveryNoteSource source, WmsDeliveryNoteVariant variant,
        WarehousePrintLayout? layout, DateOnly printDate);
    public static string FileName(int orderNumber, int taskNumber);      // «Lieferschein-123456-M1.pdf»
}

// --- Etiketten und Infoblatt ---
public sealed record PrintWmsSerialLabels(IReadOnlyList<Guid> SerialNumberIds, bool MarkPrinted) : ICommand<WmsPrintPdf>;
// PrintWmsItemLabels, WmsItemLabel, WmsLabelFactory.ItemLabels: entfallen mit dem Artikelnummer-Etikett (C-097, D-035; WR-M61)
public sealed record PrintWmsBinLabels(Guid LocationId) : IQuery<WmsPrintPdf>;                                      // Ort und darunter
public sealed record PrintWmsItemInfoSheets(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers) : IQuery<WmsPrintPdf>;
public sealed record WmsSerialLabel(string SerialNumber, string ItemNumber, string ItemName, string ClientAbbreviation);
public sealed record WmsBinLabel(string BinCode, string? Level);
public sealed record WmsInfoSheet(string ItemNumber, string ClientName, string ItemName, decimal? LengthCm, decimal? WidthCm,
    decimal? HeightCm, string Color, string Material, PrintImage? Picture);
public static class WmsLabelFactory   // rein, getestet: ein Etikett je Seite, Format aus WmsDeskSettings, ohne Briefkopf
{
    public static PrintDocument SerialLabels(IReadOnlyList<WmsSerialLabel> labels, WmsLabelSize size);   // WR-M60
    public static PrintDocument BinLabels(IReadOnlyList<WmsBinLabel> labels, WmsLabelSize size);   // WR-M62; gebaut 17.12.2026: Pfeile als Zeichen ↑/↓ im Platzcode, keine PNG
    public static PrintDocument InfoSheets(IReadOnlyList<WmsInfoSheet> sheets, WarehousePrintLayout? layout);   // WR-M63
}
public sealed record WmsLabelSize(double WidthMm, double HeightMm);
public sealed record WmsDeskSettings(WmsLabelSize SerialLabel, WmsLabelSize BinLabel, int MaxLabelsPerPrint,
    bool StoreDeliveryNoteByDefault);   // Helios:Warehouse:Wms:Desk (3.4); gebaut ohne ItemLabel (C-097); die Grenzen der Listen liest OL selbst
public static class WmsPrintRules { /* 4.12 */ }
public static class WmsPrintPermissions
{
    public const string DeliveryNote = "order.orders.view";       // Recht der Maske «Auftrag» (Zeichenkette, kein Verweis auf das Modul)
    public const string ItemsView = "warehouse.wms.items.view", ItemsEdit = "warehouse.wms.items.edit", StockView = "warehouse.stock.view";
}
public sealed record GetWmsDeskCapabilities : IQuery<WmsDeskCapabilitiesDto>;
public sealed record WmsDeskCapabilitiesDto(bool PaperSource, bool DocumentArchive, bool OrderFacts);
// Fehler-Regeln: warehouse.wms.print.too_many_labels (WR-M65), warehouse.wms.print.no_bins_with_code (WR-M62),
// warehouse.wms.print.task_not_wms (WR-M47), integration.wms_task_paper_source.unavailable.
// WmsPrintingRegistration.cs: public static IServiceCollection AddWmsDeskPrinting(this IServiceCollection services)
//   – TryAddScoped<IWmsTaskPaperSource, UnavailableWmsTaskPaperSource> (die Ersatz-Umsetzung von IWmsDocumentArchive trägt Teil 1 ein, WK 8.3).

// W/Api/Wms/Printing/WmsPrintController.cs   [Route("api/v1/warehouse/wms")]
//   POST print/delivery-notes · POST print/serial-labels · POST print/item-info-sheets · POST print/bin-labels   (print/item-labels entfällt, C-097)
//   GET desk/capabilities   (PDF-Antwort mit X-Helios-Warnings, X-Helios-Page-Count, X-Helios-Document-Id; Muster InvoicePrintController)

// I/Warehouse/Wms/Printing/WmsTaskPaperSourceAdapter.cs   internal sealed class WmsTaskPaperSourceAdapter(ISender sender) : IWmsTaskPaperSource
// I/Warehouse/Wms/Printing/WmsDeskConfiguration.cs        liest Helios:Warehouse:Wms:Desk in WmsDeskSettings (Muster I/Warehouse/Core/WarehouseConfiguration.cs, GP 3.1)
// I/Warehouse/Wms/Printing/WmsDeskIntegrationRegistration.cs
//   public static IServiceCollection AddWarehouseWmsDeskIntegration(this IServiceCollection services, IConfiguration configuration);

// O/Application/Integration/WmsPrint/WmsPrintQueries.cs   Namensraum Helios.Modules.Order.Application.Integration.WmsPrint
public sealed record GetWmsTaskPaperFacts(Guid OrderId, Guid TaskId) : IQuery<WmsTaskPaperFactsDto>;   // Felder wie P-WD1
// ListWmsTaskFacts, ListWmsTaskIds: entfallen mit P-WL1 (Abgleich 26.11.2026; Teil 1 ListWarehouseTaskIds, WK 6.4)
```

### 8.4 Signaturen OL (Listen)

```csharp
// Namensraum Helios.Modules.Warehouse.Application.Wms.Reports
public enum WmsReportKind { Billing = 1, PalletsDetail = 2, PalletsTotal = 3, PalletsByLocationAtDate = 4, PalletsAtDate = 5,
    ItemCountAtDate = 6, ItemsIssued = 7, ItemsReceived = 8, ItemsDisposed = 9, OpenRelocations = 10, Turnover = 11,
    SerialsIssued = 12, SerialStatus = 13, SerialList = 14, BinInformation = 15, ReservedItems = 16 }   // = L01 bis L16
// Nachführung 08.12.2026: PalletsTotal (L03) und PalletsByLocationAtDate (L04) zeigen «Paletten (Seriennummern)», PalletsAtDate (L05)
// «Paletten (Lagerjournal)». OL rechnet keine der beiden Zahlen selbst: L03 IWmsStockHistoryReader.CountSerialPalletsNowAsync(clientId),
// L04 ListTotalsAsync(clientId, date, date) (Pallets, TotalQuantity, LocationCount), L05 CountJournalPalletsAsync(clientId, date) (WK 6.6).
// Spaltenschlüssel: "serialPallets", "journalPallets", "locationCount", "itemCount"; kein Schlüssel "pallets", keiner "occupiedBins".
public enum WmsReportFilterField { Client = 1, AllClients = 2, Date = 3, Period = 4, OrderNumber = 5, SerialOrderFilter = 6, Distance = 7 }
public enum WmsSerialOrderFilter { All = 1, WithOrder = 2, WithoutOrder = 3 }
public enum WmsReportValueKind { Text = 1, Integer = 2, Decimal = 3, Percent = 4, Date = 5, DateTime = 6 }
public sealed record WmsReportFilter(Guid? ClientId, bool AllClients, DateOnly? Date, DateOnly? From, DateOnly? To,
    int? OrderNumber, WmsSerialOrderFilter? SerialOrder, Guid? DistanceId);
public sealed record WmsReportColumnDto(string Key, string Header, WmsReportValueKind Kind, int WidthChars);
public sealed record WmsReportDefinitionDto(WmsReportKind Kind, string Code, string Title, string LegacyWorkbook,
    IReadOnlyList<WmsReportFilterField> Filters, IReadOnlyList<WmsReportColumnDto> Columns, bool HasDynamicColumns, string Description);
public sealed record WmsReportPageDto(WmsReportKind Kind, IReadOnlyList<WmsReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows, int TotalCount, IReadOnlyList<object?>? Totals, IReadOnlyList<string> Notes);
public sealed record WmsReportFile(byte[] Content, string FileName, int RowCount);

public sealed record ListWmsReports : IQuery<IReadOnlyList<WmsReportDefinitionDto>>;
public sealed record GetWmsReport(WmsReportKind Kind, WmsReportFilter Filter, int Page, int PageSize) : IQuery<WmsReportPageDto>;
public sealed record ExportWmsReport(WmsReportKind Kind, WmsReportFilter Filter) : IQuery<WmsReportFile>;   // über ISpreadsheetWriter

/// Eine Auswertung (Umsetzung je Liste in W/Infrastructure/Wms/Reports/Lists/L01…L16*.cs).
public interface IWmsReport
{
    WmsReportKind Kind { get; }
    WmsReportDefinitionDto Definition { get; }
    /// Prüft den Filter (WR-M80), liest nur lesend (AsNoTracking) und begrenzt auf maxRows (+1 für «abgeschnitten»).
    Task<Result<WmsReportData>> RunAsync(WmsReportFilter filter, int skip, int take, CancellationToken cancellationToken);
}
public sealed record WmsReportData(IReadOnlyList<WmsReportColumnDto> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows,
    int TotalCount, IReadOnlyList<object?>? Totals, IReadOnlyList<string> Notes);
public static class WmsReportRules { /* 4.12 */ }
public static class WmsReportPermissions { public const string View = "warehouse.wms.reports.view"; }
// Fehler-Regeln: warehouse.wms.reports.client_required, …period_invalid, …date_in_future, …too_many_rows, …unknown_kind.
// Abgleich 26.11.2026: AddWmsDeskReportPorts() und IWmsOrderFacts entfallen; Etappen über IWmsTaskDirectory (WK 6.6).

// W/Infrastructure/Wms/Reports/WmsReportsInfrastructureRegistration.cs
//   public static IServiceCollection AddWmsDeskReports(this IServiceCollection services);   // alle IWmsReport, Lesespeicher
// W/Api/Wms/Reports/WmsReportsController.cs   [Route("api/v1/warehouse/wms/reports")]: GET · POST {kind}/page · POST {kind}/excel
// (WmsOrderFactsAdapter und AddWarehouseWmsReportsIntegration() entfallen mit P-WL1)

// IMP/XsLagerDeskCheck.cs
public static class XsLagerDeskCheck { public const string Command = "xslager-desk-check";
    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
// schreibt nie; dryRun ohne Wirkung; liest die WMS-Exporte von Teil 1 (Dateinamen aus wms-kern-entwurf.md 7) als Strom.
```

Spalten und Filter je Auswertung stehen in 2.10 und 4.9; `WmsReportCatalog` (Application) hält die 16 Definitionen
mit Code «L01» bis «L16», Titel (Name der Mappe ohne Bindestriche, z. B. «Anzahl Paletten – Detail»), Filtern und
Spalten. L01 hat dynamische Spalten (eine je Prozessschritt, Reihenfolge nach Schritt).

### 8.5 Signaturen OM (Oberfläche Stammdaten, `WEB/warehouse/wms/`)

| Datei | Inhalt |
|---|---|
| `clients/WmsClientPage.tsx` | `export function WmsClientPage(props: ScreenProps)` (`H/web/src/app/screenProps.ts:40`); Aufbau 2.12; `useScreenRequest` für `recordId` (`H/web/src/app/useScreenRequest.ts:32`) |
| `clients/wmsClientApi.ts`, `ClientForm.tsx`, `ClientList.tsx`, `ClientSitesTable.tsx` (Sparten), `PortalAccessBox.tsx` (Einsatzstelle `{/* WMS-Portal: PortalClientPanel (WP5) */}` für den Bereich «Portal» von Teil 4, B-9); `ClientLocationsTable.tsx` entfällt (W-WM-12) | Typen nach 3.3; TanStack-Query-Hooks gegen die Routen von Teil 1; `PortalAccessBox` zeigt Zustand und Knopf nur, wenn Teil 4 seine Fähigkeit meldet |
| `items/WmsItemPage.tsx` | `export function WmsItemPage(props: ScreenProps)`; Reiter «Allgemein», «Artikel Seriennummern», «Liste» |
| `items/wmsItemApi.ts`, `ItemGeneralTab.tsx`, `ItemPicturesPanel.tsx`, `ItemSerialsTab.tsx`, `ItemListTab.tsx`, `ItemFilterDialog.tsx`, `SerialSearchDialog.tsx`, `ItemPrintMenu.tsx`, `InfoSheetDialog.tsx` | wie 2.3, Regeln 4.2; Druck über `shared/wmsPrintApi.ts` |
| `catalog/WmsItemGroupPage.tsx`, `WmsItemCategoryPage.tsx`, ~~`WmsManufacturerPage.tsx`~~ (entfällt, D-035), `catalogApi.ts` | `export function WmsItemGroupPage(props: ScreenProps)` usw.; 2.4, 4.3 |
| `pricing/ItemPriceModelPage.tsx`, `priceModelApi.ts`, `PriceGrid.tsx`, `StepAssignmentGrid.tsx`, `StepTotalsGrid.tsx`, `DistanceDialog.tsx`, `NameDialog.tsx` | `export function ItemPriceModelPage(props: ScreenProps)`; Raster als Tabellen ohne neue Abhängigkeit (Kopf zweizeilig Kategorie/Distanz) |
| `shared/ClientFilter.tsx` | `export function ClientFilter(props: { value: string \| null; onChange: (id: string \| null) => void; allowAll?: boolean; allLabel?: string; label?: string; options?: { id: string; label: string }[] }): JSX.Element` (`allLabel`: Text des leeren Eintrags, Vorgabe «alle»; die Handbuchung im Lager setzt «– (Artikel)»; Nachführung 08.12.2026. `options`: gegebene Liste statt der eigenen Abfrage der Lagerkunden – die Handbuchung im Lager gibt die Einträge aus `wmsDeskApi.clients`, weil ihre Benutzer das Recht `warehouse.wms.clients.view` nicht haben müssen; Nachbesserung 08.12.2026) |
| `shared/WmsItemPicker.tsx` | `export function WmsItemPicker(props: { clientId: string; open: boolean; activeOnly?: boolean; onPick: (item: WmsItemOption) => void; onClose: () => void }): JSX.Element`; `export interface WmsItemOption { id: string; number: string; name: string; hasSerialNumbers: boolean }` |
| `shared/wmsPrintApi.ts` | `printDeliveryNote(orderId, taskId, storeAtTask)`, `printSerialLabels(ids, markPrinted)`, `printInfoSheets(filter)` (`printItemLabels` entfällt, C-097, D-035), `printBinLabels(locationId)`, `getDeskCapabilities()` – je `Promise<{ blob: Blob; fileName: string; warnings: string[]; documentId: string \| null }>` (Routen 6.4) |
| `shared/wmsFormat.ts`, `shared/useLastClient.ts` | Zustandstexte (WR-M17), Auftragstypen (Liste 1087); zuletzt gewählter Lagerkunde je Maske im `localStorage` |

### 8.6 Signaturen OA (Oberfläche Auftrag und Lager)

| Datei | Inhalt |
|---|---|
| `orders/OrderAddPage.tsx`, `orders/orderAddApi.ts` | `export function OrderAddPage(props: ScreenProps)`; 2.6, 4.5; Sprung `props.openScreen('Project', { recordId })` |
| `orders/FurnitureTab.tsx` | `export function FurnitureTab(props: TaskTabProps): JSX.Element` (`EXT` `TaskTabProps`); 2.7, 4.6 |
| ~~`orders/LineSerialsPanel.tsx`~~ (entfällt, D-035), `orders/wmsOrderApi.ts` | ~~Seriennummern der Position (WR-M45)~~; WMS-Teil des Auftrags (Teil 1) mit Zwischenspeicher je Auftrag |
| `orders/WmsDeliveryNoteAction.tsx` | `export function WmsDeliveryNoteAction(props: OrderActionProps): JSX.Element` (`EXT` `OrderActionProps`); 5.6 Schritt 4 |
| `orders/registration.ts` | `export const wmsPositionTabs: PositionTabExtension[]` (Schlüssel `wmsFurniture`, Titel «Möbel», `appliesTo` über den WMS-Teil); `export const wmsOrderActions: OrderActionExtension[]` (Schlüssel `wmsDeliveryNote`) |
| `structure/WmsWarehouseMenu.tsx` | `export function WmsWarehouseMenu(props: { selectedNode: WarehouseNodeRef \| null; onChanged: () => void }): JSX.Element` (`WarehouseNodeRef` aus `WEB/warehouse/structure/warehouseTypes.ts`, `LE` 8.5) |
| `structure/WmsLocationDialog.tsx`, `GenerateBinsDialog.tsx`, `DeleteBinsDialog.tsx`, `CloseTaskDialog.tsx`, `wmsStructureApi.ts` | 5.7, 4.8 |
| `structure/WmsCloseTaskButton.tsx` | `export function WmsCloseTaskButton(props: { taskId: string \| null; onClosed: () => void }): JSX.Element` |
| `desk/WmsItemStorageSwitch.tsx` (Nachführung 08.12.2026) | `export function WmsItemStorageSwitch(props: ItemStorageTabProps): JSX.Element` (`ItemStorageTabProps` aus `WEB/warehouse/bookings/ItemStorageTab.tsx:63-70`): Hülle um den Reiter «Artikel-Lagerung». Ohne `deskPermissions.view` gibt sie `<ItemStorageTab {...props} />` zurück. Sonst bildet sie die Zeile «Lagerkunde» einmal (`shared/ClientFilter.tsx` mit `allowAll`, `allLabel="– (Artikel)"`, `options` aus `wmsDeskApi.clients`) und reicht sie als `filterRow` an **beide** Erfassungen, die sie eingehängt hält, eine sichtbar (WR-M75): an `ItemStorageTab` über dessen Eigenschaft `filterRow` (6.5, 8.8), an `WmsDeskBookingTab` über dieselbe Eigenschaft – so steht die Zeile in beiden unter der Leiste und über der Erfassung (Nachbesserung 08.12.2026); `selectedNode`, `droppedNode` und `onBooked` gehen nur an die sichtbare; ein gezogener Bestandsknoten (`kind === 'stock'` mit `itemId`) wird zuerst über `wmsDeskApi.item` geprüft |
| `desk/WmsDeskBookingTab.tsx` | `export interface WmsDeskBookingTabProps extends ItemStorageTabProps { clientId: string; clientName: string; presetItem: WmsDeskItem \| null }`; `export function WmsDeskBookingTab(props: WmsDeskBookingTabProps): JSX.Element` – Unterreiter, Leiste, `filterRow` (aus `ItemStorageTabProps`: die Zeile «Lagerkunde»), Erfassung, Liste und Buchungsknopf in dieser Reihenfolge nach 2.12; Regeln WR-M76 bis WR-M79; Ablageflächen mit `warehouseDropAttribute` («item», «target», «list») wie LB |
| `desk/SerialNumbersDialog.tsx` | `export function SerialNumbersDialog(props: { mode: BookingMode; clientId: string; item: WmsDeskItem; source: WmsDeskSource \| null; forTask: boolean; registerNew: boolean; value: string[]; maxCount: number \| null; onApply: (numbers: string[], checks: WmsDeskSerialCheck[]) => void; onClose: () => void }): JSX.Element` – 2.12, WR-M77; `maxCount` = offene Menge mit Etappe |
| `desk/DeskTaskDialog.tsx` | `export function DeskTaskDialog(props: { clientId: string; direction: 1 \| 2; onTake: (task: WmsDeskTask, lines: WmsDeskLineProposal[]) => void; onClose: () => void }): JSX.Element` – 2.12, WR-M78 (`direction` 1 = Auslagern, 2 = Einlagern, `WK` `WmsDirection`) |
| `desk/wmsDeskApi.ts` | Typen nach `WK` 8.9 (`WmsDeskClient`, `WmsDeskItem`, `WmsDeskSource`, `WmsDeskTarget`, `WmsDeskSerial`, `WmsDeskSerialCheck`, `WmsDeskTask`, `WmsDeskLineProposal`, `WmsDeskLineInput`, `BookWmsDeskInput`, `WmsBookingResult`, `WmsBookingIssue`); `export const deskPermissions = { stockView: 'warehouse.stock.view', stockEdit: 'warehouse.stock.edit', view: 'warehouse.wms.deskbookings.view', edit: 'warehouse.wms.deskbookings.edit' } as const` (Zeile und Listen: `stockView` und `view`; Buchen: `stockEdit` und `edit`; Nachbesserung 08.12.2026); `export const wmsDeskApi = { book, clients, items, item, sources, targets, serials, checkSerials, tasks, taskLines }` (`sources(itemId, search?, take?)`) gegen `/warehouse/wms/desk-bookings…` (Routen `WK` 8.9); `item(itemId)` liefert `null`, wenn der Artikel kein Kundenartikel ist; Abfrageschlüssel `['warehouse', 'wms', 'desk', …]` |
| `desk/deskBookingRules.ts` | reine Funktionen ohne React: `splitSerialText(text: string): string[]` (trennt an Zeilenende, Tabulator, Strichpunkt, Komma; Leerzeichen am Rand und leere Einträge weg), `duplicateSerials(lines: DeskLine[]): Map<string, number[]>`, `mergeLine(lines: DeskLine[], line: DeskLine): DeskLine[]` (WR-M76), `chosenByItem(lines: DeskLine[]): Map<string, number>` (WR-M78), `lineProblem(line: DeskLine, mode: BookingMode, hasTask: boolean): string \| null`, `toInput(lines: DeskLine[]): WmsDeskLineInput[]` (Zeilennummer = Platz in der Liste ab 1); `export interface DeskLine { key: string; item: WmsDeskItem; quantity: string; serialNumbers: string[]; source: { id: string; label: string } \| null; target: { id: string; label: string } \| null; description: string; taskLineId: string \| null }` |
| aus LB nur importiert; OA ändert keine dieser Dateien (die eine Ergänzung `filterRow` in `ItemStorageTab.tsx` trägt der Koordinator ein, 8.8) | `ItemStorageTab`, `ItemStorageTabProps` (`ItemStorageTab.tsx`); `BookingMode`, `bookingModeTitles`, `maxBookingLines`, `descriptionMaxLength`, `parseQuantity`, `defaultDescription` (`bookingsApi.ts`); `WarehouseNodeRef`, `WarehouseDrop`, `warehouseDropAttribute` (`WEB/warehouse/structure/warehouseTypes.ts:11-30`) |
| benannt `EXT` | neuer Typ `PositionTabExtension` (6.5), `export const positionTabs: PositionTabExtension[] = []`, Schlüssel in `extensionSlots` nicht nötig |
| benannt `PG` | nach dem Reiter «Dienstleistung» (`PG:373-379`) die Einträge aus `positionTabs`, deren `appliesTo` wahr ist, als `TabButton`; Inhalt `component(props)` mit den `TaskTabProps` des Rahmens; (das Ausblenden von Kundenartikeln in «Verkauf» entfällt: `WK` E-2, eigene Zeilen) |

### 8.7 Signaturen OW (Auswertungen, Menü, Rechte)

| Datei | Inhalt |
|---|---|
| `reports/WmsReportsPage.tsx` | `export function WmsReportsPage(props: ScreenProps)`; 2.12, 5.9 |
| `reports/wmsReportsApi.ts`, `ReportList.tsx`, `ReportFilterBar.tsx`, `ReportTable.tsx` | Typen 8.4; Filterzeile aus `WmsReportDefinitionDto.Filters`; Tabelle `Table singleLine`, Zahlen rechtsbündig, Datum `dd.MM.yyyy`; Excel als Datei-Download |
| `IMP/XsLagerDeskRights.cs` | `public static class XsLagerDeskRights { public const string Command = "xslager-desk-rights"; public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }` – schreibt nie (7.4) |
| `IMP/exports/xslager-desk-rights.{WMS_RightsRole,WMS_RightsContextAccess,WMS_RightsUserCompany,WMS_RightsUser}.sql` | Abfragen 7.4 |

OW liefert im Bericht die Zeilen aller Pakete für Menü, Masken-Katalog, Rechte und `screens.tsx` (8.8).

### 8.8 Gemeinsame Dateien (Zeilen im Bericht; eingetragen vom Koordinator)

| Datei | Zeile(n) | Paket |
|---|---|---|
| `SP/PrintingServiceCollectionExtensions.cs` | `services.TryAddSingleton<ISpreadsheetWriter, XlsxWriter>();` | OX |
| `W/Infrastructure/DependencyInjection.cs` | `services.AddWmsDeskPrinting();` · `services.AddWmsDeskReports();` | OD · OL |
| `I/Warehouse/Wms/WmsIntegrationRegistration.cs` (gemeinsame Datei nach Teil 1, `WK` 8.2) | `services.AddWarehouseWmsDeskIntegration(configuration);` (darin `services.Replace(ServiceDescriptor.Scoped<IWmsTaskPaperSource, WmsTaskPaperSourceAdapter>());`); `AddWarehouseWmsReportsIntegration()` entfällt mit P-WL1 | OD |
| `src/Helios.Api/appsettings.json` | Abschnitt `Helios:Warehouse:Wms:Desk` mit den Vorgaben aus 3.4 | OD |
| `MJ` (über `scripts/18_export_menu_catalog.py` oder von Hand) | sieben Masken nach 3.5 (Schlüssel, Titel, Kennung; «Hersteller» entfällt, D-035) und die Menüeinträge im Hauptmenü «WMS» (A-150) | OW |
| `MC` `PermissionPrefixes` | `["WmsClient"] = "warehouse.wms.clients", ["WmsItem"] = "warehouse.wms.items", ["WmsItemGroup"] = "warehouse.wms.itemgroups", ["WmsItemCategory"] = "warehouse.wms.itemcategories", ~~["WmsManufacturer"] = "warehouse.wms.manufacturers"~~ (entfällt, D-035), ["ItemPriceModel"] = "warehouse.wms.pricemodels", ["OrderAdd"] = "warehouse.wms.quickorders", ["WmsReports"] = "warehouse.wms.reports",`. Die Zeile `["WmsDeskBooking"] = "warehouse.wms.deskbookings",` (nach `["Warehouse"] = "warehouse.stock",`, `MC:79`) und ihren Eintrag unter `screens` in `MJ` (Schlüssel `WmsDeskBooking`, Titel «Lager: Kundenartikel buchen», feste neue Kennung, **kein** Menüknoten) trägt der Koordinator schon mit WH in der Welle von Teil 1 ein (`WK` VW-6, 8.2; Nachbesserung 08.12.2026); OW führt beide nur zur Kontrolle | OW |
| `MC` `ExtraPermissions` | `["Warehouse"] = [(".wmsbins", rights => rights.MayEdit), (".wmsbinsdelete", rights => rights.MayDelete), (".wmsclosetask", rights => rights.MayEdit)],` (ergänzt einen allfälligen Eintrag von `LE`). Ein Zusatzrecht `.wmsbook` gibt es nicht (Nachbesserung 08.12.2026: es wäre aus «Ändern» gefolgt und hätte nichts getrennt; an seiner Stelle die Maske `WmsDeskBooking`, Zeile darüber) | OW |
| `web/src/app/screens.tsx` | `['WmsClient', { component: WmsClientPage }]`, `['WmsItem', { component: WmsItemPage }]`, `['WmsItemGroup', { component: WmsItemGroupPage }]`, `['WmsItemCategory', { component: WmsItemCategoryPage }]`, ~~`['WmsManufacturer', { component: WmsManufacturerPage }]`~~ (entfällt, D-035), `['ItemPriceModel', { component: ItemPriceModelPage }]`, `['OrderAdd', { component: OrderAddPage }]`, `['WmsReports', { component: WmsReportsPage }]` | OM (5) · OA (1) · OW (1); gesammelt von OW |
| `EXT` | `positionTabs.push(...wmsPositionTabs)` · `orderActions.push(...wmsOrderActions)` | OA |
| `WEB/warehouse/structure/WarehousePage.tsx` | Einsatzstelle `<WmsWarehouseMenu selectedNode={…} onChanged={…} />`; in Zeile 401 `<WmsItemStorageSwitch selectedNode={selectedRef} droppedNode={droppedNode} onBooked={() => void refresh()} />` anstelle von `<ItemStorageTab …/>` und der Import `import { WmsItemStorageSwitch } from '../wms/desk/WmsItemStorageSwitch'` anstelle des Imports in Zeile 19 (6.5) | OA |
| `WEB/warehouse/bookings/ItemStorageTab.tsx` (Datei von LB; Nachbesserung 08.12.2026) | in `ItemStorageTabProps` (`:63-70`) nach `onBooked` (`:69`): `/** Zeile zwischen Leiste und Erfassung (WMS: «Lagerkunde»). */ filterRow?: ReactNode`; in der Komponente (`:193`) `filterRow` aus den Eigenschaften lesen; nach dem Meldungsband (`:524-535`) und vor der Erfassung (`:537-538`) die Zeile `{filterRow}`; `ReactNode` aus `react` importieren, falls noch nicht. Keine andere Zeile von LB ändert sich; ohne die Eigenschaft bleibt der Reiter gleich | OA (eingetragen vom Koordinator) |
| Dialog «aus Auftrag übernehmen» (Datei von LB in `WEB/warehouse/bookings/`) | Einsatzstelle `<WmsCloseTaskButton taskId={…} onClosed={…} />` | OA |
| `IMP/Program.cs` | `[XsLagerDeskCheck.Command] = ("xslager-desk-check-report.json", XsLagerDeskCheck.RunAsync),` · `[XsLagerDeskRights.Command] = ("xslager-desk-rights-report.json", XsLagerDeskRights.RunAsync),` und die Befehle in der Hilfe | OL · OW |
| Projektdateien, Migrationen | keine (prüfen: `…Warehouse.Application` verweist auf `Helios.Shared.Application`; sonst Zeile im Bericht) | – |

### 8.9 Tests je Paket

| Paket | Tests |
|---|---|
| OX | Code 128 gegen bekannte Muster (Prüfziffer, Start/Stopp), QR lesbar (Matrix nicht leer, Version passend), Prüfungen des Checkers; `.xlsx`: Datei öffnet als Zip, `[Content_Types].xml`, Blattname, Zellarten, 100'000 Zeilen unter 5 s |
| OD | `WmsPrintRules` (alle Fälle 4.12); `WmsDeliveryNoteFactory` mit Musterquelle (Reihenfolge der Blöcke, Titel je Variante, Zeilenfilter, leere Menge, «LN», «schnellstmöglich», Kopf/Fuss); Etiketten (eine Seite je Etikett, Format, Hinweisliste ohne Platzcode, Grenze 2'000; Lagerplatz-Etikette mit Platzcode oben und Code 128 darunter, Pfeil ↓ bei Ebene «00», WR-M62); Teildokumente zu höchstens 2'000 Bausteinen (300 Seriennummer- bzw. 450 Lagerplatz-Etiketten je Teil, `WmsPdfOutput`) und ein Hosttest mit dem echten Satz (450 Etiketten in Teilen gesetzt und zusammengefügt, `TI/Warehouse/Wms/Printing/WmsDeskPrintingHostTests.cs`; Nachführung 17.12.2026); Handler mit Ersatz-Umsetzungen (Ablage nicht verfügbar → `Stored = false`); Adapter nach `TI/Example/UserNameLookupAdapterTests.cs`; Auftragsabfragen in `TO/Integration/WmsPrint/` |
| OL | `WmsReportRules`; je Liste ein Test mit kleinen Daten (Zählweisen 4.9, Zubehör, Zustände, Stichtag, Teil-Lieferung, gelöschter Auftrag); **Paletten mit den Daten des Beispiels in 4.9:** L02 vier Zeilen (5, 1, 4, 2), L03 «Paletten (Seriennummern)» 4, L04 2 / 4 / 9 aus dem Lauf, L04 ohne Lauf → leer mit Hinweis, L04 mit `LocationCount = null` → leere Zelle, L05 «Paletten (Lagerjournal)» 5; L03 und L05 rufen die Verträge von Teil 1 (Test-Doppel zählt die Aufrufe; OL rechnet nicht selbst); kein Spaltenkopf lautet nur «Paletten»; Excel-Export (Spaltenköpfe, Zahlen als Zahl); Grenze `MaxExportRows`; L05 mit einer Umlagerung von Fach A nach B im Test-Doppel: OL zeigt die Zahl des Vertrags, rechnet nichts nach (die zwei Rechnungen selbst prüft Teil 1, `WK` 4.11; ab dem Stichtag zählt die Berichtigung, C-097); Prüflauf: die sechs Prüfungen aus 7.3 mit einer Musterdatei, darunter die zwei Rechnungen des Lagerjournals, mit der Einstellung des Hosts (`UseHostWmsSettings`) und der Meldung bei verschiedener Einstellung (Nachführung 17.12.2026) (FW-25: Helios = Rechnung des Originals, daneben die Berichtigung; Nachbesserung 08.12.2026) |
| OM, OA, OW | `npx --no-install tsc --noEmit` im Ordner `web/`; Breiten im Kopf nach 2.12 nachgerechnet. Nachführung 17.12.2026: Die Oberfläche hat inzwischen einen Testläufer (`node --test`); `npm run test:wms` prüft die reinen Regeln unter `web/src/features/warehouse/wms/*/tests/` (Gruppe, Handbuchung `desk/deskBookingRules.ts`, Kundenartikel, Auftrag mit Dossierauswahl und «Verfügbar», Preismodell, Auswertungen mit langen Abfragen, Druckaufrufe, Lager), `npm run test:scanner-admin` die Maske «Handscanner» mit der Versionsmarke der Barcode-Regeln (A-160). Die Maske selbst prüft OA nach der Prüfliste unten |

**Prüfliste der Handbuchung der Kundenartikel** (OA; von Hand am gebauten Stand mit WH, Lagerkunde und Fächern aus den
Altdaten; jede Zeile ist ein Schritt der Abnahme; die Server-Fälle prüft WH automatisch, `WK` 8.9 «Pflichttests WH»):

| Nr. | Schritt | erwartet |
|---|---|---|
| P-01 | Benutzer **mit** «Ändern» auf der Maske «Lager» (`warehouse.stock.edit`), aber **ohne** Recht auf «Lager: Kundenartikel buchen» (Rolle in «Zugriffsberechtigung» so einstellen; Nachbesserung 08.12.2026), öffnet «Lager», Reiter «Artikel-Lagerung» | keine Zeile «Lagerkunde»; Reiter von LB wie vor dem Einsatz; ein Artikel des Moduls Artikel lässt sich buchen, ein Kundenartikel nicht (Meldung `warehouse.booking.wms_item` unter der Zeile); die Routen `desk-bookings…` antworten diesem Benutzer mit 403 |
| P-01a | Derselbe Benutzer erhält «Anzeigen» auf «Lager: Kundenartikel buchen», nicht «Ändern» | Zeile «Lagerkunde» und Auswahllisten erscheinen; der Buchungsknopf der Kundenartikel bleibt gesperrt |
| P-02 | Benutzer mit «Ändern» auf beiden Masken, Lagerkunde «–» | Reiter von LB mit Valuta und «Mietartikel Rücknahme»; die Zeile «Lagerkunde» steht unter der Leiste und über der Erfassung; eine Buchung eines Artikels des Moduls Artikel gelingt wie bisher |
| P-03 | Lagerkunde wählen | Die Zeile «Lagerkunde» bleibt an derselben Stelle (unter der Leiste, über der Erfassung); Erfassung der Kundenartikel ohne Valuta, ohne «Mietartikel Rücknahme» und ohne Spalte «Menge (Rücknahme)» (W-WM-13); Artikelauswahl zeigt nur aktive Kundenartikel dieses Lagerkunden mit «SN»-Kennzeichen |
| P-04 | Einlagern, Artikel mit Seriennummern, drei bekannte Nummern (Zustand «bei Kunde») einfügen, «Prüfen», Ziel wählen, buchen | Menge 3 gesperrt; Erfolg «3 Seriennummern, Menge 3 gebucht»; Baum zeigt den Bestand + 3; Seriennummern «an Lager» am Fach («Kundenartikel», Reiter «Artikel Seriennummern») |
| P-05 | Einlagern mit einer unbekannten Nummer, Schalter aus | Vorprüfung zeigt «ist nicht erfasst»; «Übernehmen» gesperrt |
| P-06 | dasselbe mit «neue Seriennummern erfassen» | Hinweis «wird neu erfasst»; Rückfrage mit der Anzahl; danach Seriennummer vorhanden und «an Lager» |
| P-07 | Einlagern, dieselbe Nummer zweimal im Dialog | doppelte Nummer markiert, nur einmal übernommen |
| P-08 | Einlagern eines Mengenartikels, Menge 12,5 | Knopf «Seriennummern…» gesperrt; Bestand + 12,5; Menge 12,555 wird abgelehnt |
| P-09 | Auslagern: Bestandsknoten eines Kundenartikels auf den Reiter ziehen (Lagerkunde «–») | Lagerkunde des Artikels gewählt, Artikel und Quelle vorbelegt; die Liste von LB bleibt beim Zurückschalten erhalten |
| P-10 | Auslagern, zwei von fünf Seriennummern anhaken, buchen | Bestand − 2; die zwei Seriennummern «entsorgt» ohne Ort; drei bleiben «an Lager» |
| P-11 | Auslagern, im Suchfeld eine Nummer aus einem anderen Fach scannen | Meldung «liegt nicht in ‹Quelle›, sondern in ‹Fach›»; nichts angehakt |
| P-12 | Auslagern eines Mengenartikels über den Bestand | Meldung des Servers mit vorhandener Menge; nichts gebucht, Liste bleibt |
| P-13 | Umlagern von zwei Seriennummern in ein anderes Fach | eine Bewegung mit Quelle und Ziel im Journal des Lagers; Seriennummern «an Lager» am Ziel; Liste L10 «Falsche Umbuchungen» bleibt leer |
| P-14 | Umlagern mit Quelle = Ziel; Ziel in einem Lagerhaus ohne Kennzeichen «WMS-Lagerhaus» | Quelle = Ziel wird abgelehnt; das fremde Fach erscheint nicht in der Zielauswahl |
| P-15 | Auslagern «aus Auftrag übernehmen»: Etappe mit zwei offenen Zeilen, eine Zeile mit Seriennummern aus zwei Fächern | Etappen nur des Lagerkunden; Zeilen unvollständig bis zur Wahl; zweite Zeile desselben Artikels über «Einzelner Artikel hinzufügen»; «‹gewählt› von ‹offen›»; mehr als offen nicht möglich |
| P-16 | dieselbe Buchung abschliessen, eine Zeile vorher entfernt | Rückfrage «… wird damit abgeschlossen. 1 Zeilen bleiben ohne oder mit kleinerer Lieferung»; danach Seriennummern «bei Kunde», Reiter «Möbel» des Auftrags zeigt Liefermenge und Seriennummern, Scanner-Stand «abgeschlossen»; die Etappe erscheint nicht mehr im Dialog |
| P-17 | Einlagern «aus Auftrag übernehmen» (Rücknahme) | Seriennummern «an Lager über Auftrag» am Zielfach; der Schalter «neue Seriennummern erfassen» ist gesperrt |
| P-18 | Etappe, die ein anderer Benutzer am Scanner bearbeitet | im Dialog sichtbar mit «in Bearbeitung von ‹Name›», nicht wählbar |
| P-19 | Lagerkunde wechseln mit Zeilen in der Liste | Rückfrage; nach «Ja» leere Liste |
| P-20 | Buchung, die der Server ablehnt (eine von drei Zeilen fehlerhaft), berichtigen, erneut buchen | Meldung unter der betroffenen Zeile, nichts gebucht; nach der Berichtigung genau eine Buchung (kein Doppel) |
| P-21 | 201 Zeilen bzw. 2'001 Seriennummern, auch über «aus Auftrag übernehmen» und die Dialoge der Seriennummern | Meldung der Grenze; Buchen gesperrt; aus einer Etappe mit mehr offenen Zeilen werden die ersten 200 übernommen, mit Hinweis |
| P-21a | Buchung «aus Auftrag», die der Server ablehnt (eine Seriennummer inzwischen «bei Kunde»); danach die Etappe am Scanner und im Dialog «aus Auftrag übernehmen» ansehen; berichtigen und erneut buchen (Nachbesserung 08.12.2026) | nichts gebucht; die Etappe ist nicht gesperrt und steht weiter mit ihren offenen Zeilen in der Liste, eine Scanliste am Gerät besteht; die zweite Buchung gelingt und schliesst die Richtung |
| P-22 | nach den Schritten P-04 bis P-17: Liste der Abweichungen (`ListSerialStockDeviations`, `WK` 8.5) und Listen L03, L05 | keine neue Abweichung zwischen Bestand und Seriennummern; L03 und L05 ändern sich um die gebuchten Stücke nach WR-M83 und WR-M85 |
| P-23 | Fenster 1280 × 760 | Erfassung in drei Zeilen ohne Überlappung; Liste blättert in ihrem Rahmen; Dialoge passen ohne Blättern der Seite |
| P-24 | «aus Auftrag übernehmen»: im Suchfeld die Dossiernummer einmal mit, einmal ohne Punkte eingeben (Nachführung 17.12.2026, A-162) | beide Male dieselben Etappen; Auftragsnummer und «‹Nr›-M‹n›» finden weiter |
| P-25 | Benutzer mit Recht auf die Handbuchung, ohne Recht auf «Kundenartikel-Gruppe», wählt einen Lagerkunden (A-157) | die Artikelgruppen des Lagerkunden stehen zur Wahl; keine Meldung 403 |

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-WM-01 | Lagerkunde | Token-Feld und Knopf «Erstellen» | Zugangsdaten gehören nicht in eine Maske; das Portal-Konto legt Teil 4 an (WR-M09) | vorgesehen |
| W-WM-02 | Kundenartikel | «PNG zu Jpg» | Wartungshilfe mit festem Lagerkunden 10 (FW-03); Teil 1 prüft Bilder beim Hochladen | vorgesehen |
| W-WM-03 | Kundenartikel | Gruppe «Seriennummer hinzufügen» | unsichtbar, Prozedur fehlt (FW-04); Seriennummern entstehen am Scanner oder beim Einlagern in der Maske «Lager» mit «neue Seriennummern erfassen» (WR-M77) | vorgesehen |
| W-WM-04 | alle Masken | unsichtbare Felder: Vorlagen- und Speicherverzeichnis, Schacht (Lagerkunde); überschreibbar, Lieferant, Modell, Mitarbeiter Funktion, Fahrzeugtyp, Lagerbox, «drucken auf Materialschein (leer)» (Kundenartikel); Rabatt («Möbel») | im Original nicht sichtbar (`WCTX/CompanyDepartment:240-245`, `:256-257`; `WCTX/Item:529-543`, `:634-635`; `WCTX/Order:1900`) | vorgesehen |
| W-WM-05 | Kundenartikel, Reiter «Liste» | Spalten «1. Buchungskonto», «Mitarbeiter Funktion», «Fahrzeugtyp», «überschreibbar», «drucken auf Materialschein (leer)» | ERP-Angaben ohne Bedeutung für Kundenartikel, die nie fakturiert werden (`GL` 3.2 Folge 2) | Kandidat |
| W-WM-06 | Lieferschein WMS | leerer Schein (`@IsDelivery = 2`, Lagerkunde 4 fest) | kein Aufrufer im Client (`BLW/clsOrder.cs:1800` ruft mit 0); FW-15 | Kandidat |
| W-WM-07 | Auftrag | Transfer eines WMS-Auftrags (`SaveWMSTransferOrder`) | Prozedur in keiner Datenbank, keine Maske (`A25` 5.7) | vorgesehen |
| W-WM-08 | Dossier | WMS-Druckliste «Transferliste», «offene Akonto» | Listen des ERP-Dossiers; im WMS ohne Rechnungen (`GL` 2.1) | vorgesehen |
| W-WM-09 | Druck | Druckdialog mit Druckerwahl, Entwurfsmodus der Vorlagen, Druckwarteschlange | Helios erzeugt PDF (`H/docs/druck/druckgrundlage.md:171`) | vorgesehen |
| W-WM-10 | Listen | Excel-Mappen mit Datenbankverbindung | ersetzt durch Listen mit Excel-Export (`GL` F-12) | vorgesehen |
| W-WM-11 | alle Masken | Knöpfe Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen | übernimmt der Browser | vorgesehen |
| W-WM-12 | Lagerkunde | Liste «Standort» (`tblCompanyDepartmentLocation`, 0 Zeilen) | Tabelle des ERP-Schemas für die Disposition, im WMS leer; kein Datensatz in Teil 1 (`WK` W-WK-12; Abgleich 26.11.2026) | vorgesehen |
| W-WM-13 (Nachbesserung 08.12.2026) | Lager, Reiter «Artikel-Lagerung» mit gewähltem Lagerkunden | Schalter «Mietartikel Rücknahme» der Leiste (`WCTX/Warehouse:1309-1317`) und Spalte «Menge (Rücknahme)» der Liste (`:1354`) | beide gehören zum Mietkonto: die Rücknahme bucht nur Artikel der Gruppenarten 3 und 9 auf ein Mietkonto; Kundenartikel (Gruppenart 1) haben keines, und das WMS führt kein Mietkonto (21 Köpfe ohne Positionen, `WK` 7.5). Für Artikel des Moduls Artikel (Lagerkunde «–») bleibt der Schalter, wie LB ihn gebaut hat | vorgesehen |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-WM-01 | Menü, Masken | «Mandant», «Artikel», «Artikelgruppe», «Artikelkategorie» mit den Kennungen der ERP-Masken | «Lagerkunde», «Kundenartikel», «Kundenartikel-Gruppe», «Kundenartikel-Kategorie» mit eigenen Schlüsseln und neuen Kennungen (`MC:109`); «Lager-Auswertungen» als neue Maske (~~«Hersteller»~~ entfällt, D-035); alle im Hauptmenü «WMS» (A-150) | vorgesehen |
| A-WM-02 | Lagerkunde | Kennzeichen in `intPriceID`, Bestätigungs-E-Mail in `strOtherPagesTray`, Ort als «Auftragsgruppe» (FW-09) | eigene Felder; Beschriftung «Standort (Ort)» mit Hinweis auf den Scanner | vorgesehen |
| A-WM-03 | Gruppe, Kategorie, Hersteller | Filter ohne Wirkung; Hersteller aller Lagerkunden (FW-07, FW-08) | je Lagerkunde | vorgesehen |
| A-WM-04 | Schnellerfassung | zwei Blöcke für zwei Datenbanken, WMS-Dossier und -Checkliste, zwei Speicherungen ohne Transaktion, feste Benutzer (FW-11) | ein Block «Auftrag» und ein Block «Lager» (Lagerkunde, Sparte); eine Speicherung; angemeldeter Benutzer | vorgesehen |
| A-WM-05 | Kundenartikel, Seriennummern | Löschen in der Tabelle möglich; Suche exakt über alle Lagerkunden (FW-05, FW-06) | nur lesen; Suche mit Anfang im Sichtbereich | vorgesehen |
| A-WM-06 | Auftrag | keine Seriennummern in der Maske | ~~Seriennummern je Position (neu, WR-M45)~~ wie Original keine (D-035) | entfällt (D-035) |
| A-WM-07 | Lager | «Auftrag schliessen» ohne Rückfrage, auch beim Speichern einer Auslagerung (FW-12) | Positionen der Gruppenarten 1 und 3: nur auf Knopf, mit Rückfrage und Anzahl. Kundenartikel-Zeilen: eine Handbuchung «aus Auftrag» schliesst nach Rückfrage die Richtung der Etappe ab (WR-M78, `WK` A-WK-18) | vorgesehen; bei der Abnahme zu bestätigen (F-WM-4) |
| A-WM-08 | Infoblatt | PDF417 der Artikelnummer; Filter ohne «alle» (FW-23) | QR-Code (den liest der Scanner als Artikelnummer, `A27` 6.1); «alle / ja / nein» | vorgesehen |
| A-WM-09 | Lagerplatz-Etikette | Vorlage mit Code 128 aus einer Prozedur, die es im ERP nicht gibt (`LE` F-L27) | WMS-Etikette dieses Entwurfs für Fächer mit Platzcode; die Etikette von LD (`WarehouseListKind.BinLabels`) bleibt für die übrigen | vorgesehen |
| A-WM-10 | Seriennummer-Etikett | druckt eine Hilfstabelle, setzt kein Druckkennzeichen (FW-01) | gewählte Seriennummern; Druckkennzeichen | vorgesehen |
| A-WM-11 | Artikelnummer-Etikett | nicht wählbar, Lagerkunde 8 fest (FW-02) | entfällt (Nachführung 17.12.2026): nach dem Grundsatz C-097 nicht gebaut, weil im Betrieb nicht benutzt (WR-M61) | entfällt (C-097, D-035) |
| A-WM-12 | Lager | Kürzel, Masse, Paletten nicht pflegbar; Generator und Löschen nur per SQL, Löschen hart (FW-13, FW-14) | ~~Menü «WMS» mit Dialogen; Löschen nur leerer Fächer, weich~~ entfällt in der Oberfläche (D-035); Server-Routen von Teil 1 bleiben | entfällt (D-035) |
| A-WM-13 | Listen | Zählweisen nach 4.9 (FW-17 bis FW-22), feste Lagerkunden, Schreibfehler in Spaltenköpfen | berichtigt; Mengenartikel nach F-WM-2; Historien-Detail nicht nötig. Die Palettenzahlen bleiben zwei Zählweisen (A-WM-17); in L05 ist nur die Umlagerung berichtigt (FW-25, C-097) | vorgesehen |
| A-WM-14 | Lieferschein WMS | Ablage im ERP an der Referenz-Etappe mit Benutzer 1 und Firma 1; Dateiname ohne Etappe | Ablage an der Etappe in Helios mit dem angemeldeten Benutzer; «Lieferschein-‹Nr›-M‹Etappe›.pdf» | vorgesehen |
| A-WM-15 | Druck | List & Label mit Vorlagen je Lagerkunde-Logo im Formular | `PrintDocument` mit Drucklayout des betreuenden Bereichs und Texten des Lagerkunden (WR-M56) | vorgesehen |
| A-WM-16 | Auswahl Lagerkunde | Vorgabe `%COMPANYDEPARTMENT%` des Benutzers (`tblUserCompany`) | zuletzt gewählter Lagerkunde je Benutzer im Browser (Annahme) | vorgesehen |
| A-WM-17 | Listen, Paletten (entschieden 08.12.2026, `WK` Q-WK-2) | «Anzahl Paletten» in L03 und L04 aus den Seriennummern im Zustand 1, in L05 aus dem Lagerjournal; derselbe Spaltenkopf für zwei Zählweisen (FW-16) | beide Zählweisen wie bisher, aber mit eigenem Namen: «Paletten (Seriennummern)» und «Paletten (Lagerjournal)»; L04 aus dem Lauf der Historie; Hinweise in L02 und L05; L05 rechnet eine Umlagerung ab dem Stichtag an der Quelle ab und am Ziel zu, das Stück zählt nur am neuen Fach (FW-25 berichtigt nach dem Entscheid C-097 zu `WK` Q-WK-7 (c), Einstellung `JournalPalletsRelocationAtBothBins` = `true`; Nachführung 17.12.2026, ersetzt die Nachbesserung 08.12.2026); Seriennummern ohne Fach zählen in L03 und L04 nicht als Palette (`WK` A-WK-06 e). Die am 26.11.2026 vorgesehene einheitliche Zählweise mit der Spalte «belegte Fächer» ist gestrichen | vorgesehen (`WK` A-WK-06) |
| A-WM-18 | Lager, Reiter «Artikel-Lagerung» (entschieden 08.12.2026, `GL` F-14) | Handbuchung für alle Artikel gleich, nur Menge; «Mandant Filter» lädt nur die Artikelliste; keine Seriennummern; Bestand darf negativ werden (FW-26) | mit gewähltem Lagerkunden eigene Erfassung für Kundenartikel: Seriennummern Pflicht bei Artikeln mit Seriennummern, Menge bei Mengenartikeln, nur Fächer der WMS-Lagerhäuser, nie negativ, Valuta immer heute, ein Lagerkunde je Buchung; ohne Lagerkunde der Reiter von LB wie gebaut (WR-M75 bis WR-M79; `WK` A-WK-16, A-WK-17). Nachbesserung 08.12.2026: «Lagerkunde» steht am Platz von «Mandant Filter» (unter Unterreitern und Leiste, über der Erfassung) und heisst wie überall in Helios «Lagerkunde»; ihre erste Wahl «– (Artikel)» ist neu (im Original ist immer ein Mandant gewählt); die zwei Varianten führen je ihren Unterreiter; «aus Auftrag» nur für Etappen bis 200 offene Zeilen (`WK` A-WK-21); «Mietartikel Rücknahme» und «Menge (Rücknahme)» entfallen bei Kundenartikeln (W-WM-13) | vorgesehen |
| A-WM-19 | Lager, Rechte | das Recht der Maske «Lager» des Programms XS:Lager für alle Handbuchungen (eigene Rollen neben XS:Dispo) | eigene Maske der Rechte `WmsDeskBooking` «Lager: Kundenartikel buchen» (`warehouse.wms.deskbookings`, ohne Menüeintrag) zusätzlich zum Recht der Maske «Lager»; Nachbesserung 08.12.2026: statt des Zusatzrechts `.wmsbook`, das nichts getrennt hätte (3.5; `WK` A-WK-19) | vorgesehen |

---

## 10. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; je mit vorläufiger Annahme, nach Wichtigkeit. F-WM-1 ergänzt `GL` F-4,
F-WM-2 bis F-WM-3 ergänzen `GL` F-8 und F-12.

**Stand 08.12.2026 (Register C-095).** Die Gruppe A der zusammengeführten Fragen (`GL` 8) ist beantwortet. Für Teil 2
heisst das: `GL` F-4 – Etiketten als PDF (von F-WM-1 bleibt nur das Mass); `GL` F-8 – keine automatische Rechnung, die
Listen bleiben Listen; `GL` F-14 – Kundenartikel werden auch am Desktop von Hand gebucht (4.8, 5.8); `WK` Q-WK-2 –
Paletten wie bisher zählen (4.9). Zu den Folgen der zwei letzten Entscheide stellt Teil 1 zwei neue Fragen, die auch
die Listen und die Maske dieses Teils betreffen: **`WK` Q-WK-7** (welche der beiden Palettenzahlen ist Grundlage der
Verrechnung; sollen die Lücken der Zählung aus den Seriennummern bleiben) und **`WK` Q-WK-8** (wer klärt die
Abweichungen zwischen Bestand und Seriennummern aus den bisherigen Handbuchungen). Teil 2 stellt dazu keine eigene
Frage; F-WM-4 ist um den Abschluss bei der Handbuchung ergänzt.

| Nr. | Frage | Warum | Vorläufige Annahme bzw. Entscheid |
|---|---|---|---|
| F-WM-1 | **Etiketten.** (Nachführung 17.12.2026: das Artikelnummer-Etikett entfällt, C-097, D-035; die Frage gilt nur noch für das Seriennummer-Etikett.) Auf welchen Druckern und in welchem Format werden Seriennummer- und Artikelnummer-Etiketten gedruckt (Rollen- oder Bogenetiketten, Grösse)? Die Vorlagen `ArtikelSerienNr.lbl` und `ArtikelNr.lbl` liegen nicht vor, und das Seriennummer-Etikett des Programms druckt heute nur von Hand vorbereitete Nummern. Genügt ein PDF, das am Etikettendrucker ausgegeben wird? | Format und Ausgabeweg der Etiketten (`H/docs/druck/druckgrundlage.md:171`) | **Entschieden 08.12.2026 (`GL` F-4), wie die Annahme:** PDF, kein Direktdruck. Offen bleibt nur das Mass (bei der Abnahme, 10.1): ein Etikett je Seite, 100 × 50 mm, QR-Code; Lagerplatz 200 × 65 mm mit Code 128 wie heute; Formate als Einstellung |
| F-WM-2 | **Mengenartikel in den Auswertungen.** Die Mappen «Artikel-Einlagerungen», «-Auslagerungen», «-Entsorgung», «Artikel-Anzahl» und «Lagerumschlag» zählen heute nur Artikel mit Seriennummer. Sollen Artikel ohne Seriennummer (Mengen) mitgezählt werden? | Listen werden sonst unvollständig, Abrechnung nach Mengen fehlt (FW-18) | Ja, mit Spalte «davon Seriennummern» |
| F-WM-3 | **Abrechnungsliste und Distanz.** Die Abrechnungsliste rechnet immer mit der ersten Distanz des Preismodells. Ist das gewollt, oder soll die Distanz je Auftrag gelten (z. B. aus den Adressen)? | Beträge der Abrechnung (FW-22) | Wie heute die erste Distanz als Vorgabe, im Filter wählbar |
| F-WM-4 | **Lagerauftrag abschliessen.** Heute setzt das Programm beim Speichern einer Auslagerung im Lager die offenen Positionen der Etappe ohne Rückfrage auf «abgeschlossen». Soll das so bleiben? Ergänzt 08.12.2026: Soll eine Handbuchung «aus Auftrag» die Lieferung bzw. Rücknahme der Etappe für die Kundenartikel abschliessen (wie der Abschluss am Scanner), oder sollen Teillieferungen in mehreren Handbuchungen möglich sein? | Status der Positionen und Fakturierbarkeit (FW-12); Stand der Kundenartikel-Zeilen (`WK` A-WK-18) | Positionen: nein, nur auf Knopf mit Rückfrage. Kundenartikel-Zeilen: die Handbuchung «aus Auftrag» schliesst die Richtung der Etappe nach Rückfrage ab, eine Buchung je Etappe und Richtung (WR-M78) |
| F-WM-5 | **Lieferschein WMS.** Soll das PDF weiter bei jeder Ausgabe an der Etappe abgelegt werden, und soll der Druck – wie beim Lieferschein des ERP – den Status der Etappe ändern? | Ablage und Status (`MS` V-01) | Ablage ja (abschaltbar), kein Statusvermerk wie heute |
| F-WM-6 | **Rechte für die WMS-Masken.** Die 8 Rollen des WMS sind andere als die des ERP. Wer soll in Helios «Lagerkunde», «Kundenartikel», «Preismodell», «Schnellerfassung», «Lager-Auswertungen», «Lager: Kundenartikel buchen» (Handbuchung der Kundenartikel im Lager) und die WMS-Zusätze im Lager sehen, ändern, löschen? | Rechte werden je Maske und Rolle vergeben (`MC:131-173`) | Der Administrator vergibt sie nach dem Bericht `xslager-desk-rights`; keine automatische Übernahme |
| F-WM-7 | **Menü.** Sollen die WMS-Einträge wie in XS:Lager an ihren Plätzen stehen (Lagerkunde bei «Bereich», Kundenartikel bei «Artikel», Schnellerfassung nach «Offerte») oder gesammelt in einem Untermenü «Lager (WMS)»? | Auffindbarkeit für Benutzer beider Programme | ~~An ihren Plätzen wie in XS:Lager (3.5)~~ **Entschieden 15.12.2026 (C-097):** eigener Hauptmenü-Bereich «WMS» zwischen «Geschäft» und «Extra» (A-150; 3.5) |
| F-WM-8 | **Lagerplatz-Information.** Die Mappe zeigt ohne Auswahl fest die Lagerkunden 6 und 8 und nie die Lagerkunden 4 und 5. Hat das einen fachlichen Grund, der in Helios als Einstellung bleiben soll? | feste Nummern (FW-20) | Nein; Auswahl eines Lagerkunden oder «alle» |
| F-WM-9 | **Hersteller.** Hersteller pflegt heute nur das Kundenportal. Soll der Innendienst sie in Helios in einer eigenen Maske pflegen? | neue Maske (A-WM-01) | ~~Ja~~ **Entschieden 15.12.2026 (C-097):** keine Maske; Hersteller pflegt weiter das Kundenportal (D-035; WR-M23) |

### 10.1 Annahmen, bei der Abnahme zu bestätigen

- Masseinheit von Länge, Breite und Höhe an Kundenartikel und Fach: Zentimeter (Vorgaben 80/120/180 des Generators).
- Bilder höchstens 10 MB, PNG oder JPEG; das erste Bild ist das Vorschaubild.
- Höchstens 2'000 Etiketten je Druck; Excel bis 100'000 Zeilen.
- Pfeilrichtung der Lagerplatz-Etikette: Ebene «00» nach unten, sonst nach oben (die Bilder liegen nur als Daten in
  der Vorlage vor, `RPT/LagerortEtikettenWMS.lbl:240-409`).
- Kopf und Fuss des Lieferscheins aus den Texten des Lagerkunden, Seite und Logo aus dem Drucklayout seines Bereichs.
- Die Sparten des Lagerkunden heissen in der Maske weiter «Sparte»; die Liste «Standort» (heute 0 Zeilen) entfällt (W-WM-12).
- Etiketten (PDF entschieden 08.12.2026): Seriennummer-Etikett 100 × 50 mm, weil die Vorlage fehlt (das Artikelnummer-Etikett
  entfällt, C-097, D-035).
- Handbuchung der Kundenartikel (Nachführung 08.12.2026): Das Feld «Lagerkunde» der Maske «Lager» merkt den zuletzt
  gewählten Eintrag je Benutzer im Browser; der Schalter «neue Seriennummern erfassen» steht beim Öffnen und nach jeder
  Buchung auf «aus»; Auslagern ohne Auftrag setzt die Seriennummern auf «entsorgt» wie die freie Auslagerung am Scanner
  (`WK` WR-93); höchstens 200 Zeilen und 2'000 Seriennummern je Buchung; Seriennummern werden getippt, eingefügt oder
  mit einem Handscanner als Tastatur erfasst (kein Kamerascan am Desktop). Nachbesserung 08.12.2026: Das Recht
  «Lager: Kundenartikel buchen» erhalten zunächst die Rollen, die heute in XS:Lager die Maske «Lager» ändern dürfen
  (Bericht `xslager-desk-rights`, 7.4; Vergabe durch den Administrator, F-WM-6).
- Die Spaltenköpfe «Paletten (Seriennummern)» und «Paletten (Lagerjournal)» ersetzen in L03 bis L05 «Anzahl Paletten»
  bzw. «Anzahl Paletten pro Artikel»; die Titel der Listen bleiben.

### 10.2 Nicht gelesen oder offen geblieben

- `wms-kern-entwurf.md` (Teil 1) lag beim Schreiben nicht vor; abgeglichen am 26.11.2026 (Kopf, 3.2, 3.3, 6.1, 6.2, 8).
- Nachführung 08.12.2026: nachgelesen wurden der Reiter «Artikel-Lagerung» in `WCTX/Warehouse` und die
  Paletten-Prozeduren (Zeilenangaben in `WK` 2.9 und 2.11) sowie die gebauten Dateien von LB und LS
  (`WEB/warehouse/bookings/ItemStorageTab.tsx`, `bookingsApi.ts`, `WEB/warehouse/structure/WarehousePage.tsx`,
  `warehouseTypes.ts`). Nachbesserung 08.12.2026: nachgelesen `WCTX/Warehouse:1304-1363` (Platz von «Mandant Filter»,
  «Mietartikel Rücknahme», «Menge (Rücknahme)»), `MenuCatalog.cs`, `AccessSupport.cs` und
  `ItemStorageTab.tsx:470-540`. Nicht an Daten geprüft: wie oft Kundenartikel bisher am Desktop gebucht wurden und wie gross die
  Abweichungen zwischen Bestand und Seriennummern sind (`WK` 7.6 misst es bei der Übernahme; Q-WK-8).
- Die Inhalte der Pfeilbilder und Logos in den Vorlagen (`Contents=@2@…`) wurden nicht entschlüsselt.
- Der Inhalt von `tblCompanyDepartment` (welche Lagerkunden die Nummern 4, 5, 6, 8, 10 sind) liegt nicht vor
  (`A25:410`).
- Die Werte der WMS-Typliste 1087 (Auftragstyp) sind nur aus der Legende der Vorlage und der App erschlossen
  (`RPT/MaterialscheinWMS.lst:8250`; `A27` 3); die ERP-Liste weicht ab (`output/analysis/type_master.json`).
- Nicht geöffnet: `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`,
  `output/sys/**/applications.json`.

