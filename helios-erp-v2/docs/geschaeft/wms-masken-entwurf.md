# Entwurf Teil 2 «WMS-Masken und Auswertungen» (Desktop-Funktionen von XS:Lager in Helios) – Bauplan

Stand: 26.11.2026. Teil 2 der Gliederung `wms-gliederung.md` (`GL` 4.3) für den Bereich `Wms` des Moduls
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
wie in Teil 1 Paare Kundenartikel × Fach (WR-M83, WR-M85). Regeln dieses Teils heissen **WR-M** (vorher WR-, gleiche
Nummern), damit sie sich nicht mit WR- (Teil 1), WR-S, WR-P und WR-T überschneiden. Wellen nach `GL` 7: OX in W4
(verzahnt), OD, OL, OM, OA, OW in W5.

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

- **Umfang.** Sieben Masken (Lagerkunde, Kundenartikel, Kundenartikel-Gruppe, -Kategorie, Hersteller,
  Artikel-Preismodell, Auftrag Schnellerfassung), der WMS-Teil der gebauten Maske «Auftrag» (Unterreiter «Möbel» mit
  Seriennummern je Position, Lieferschein WMS), der WMS-Zusatz der Maske «Lager» (WMS-Angaben, Fächer generieren und
  löschen, Lagerplatz-Etiketten, Lagerauftrag abschliessen), fünf Druckvorlagen und eine Maske «Lager-Auswertungen»
  mit den 16 Excel-Mappen als Listen mit Excel-Export. Teil 2 legt **keine Fachtabelle** an (3.1).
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
  (`GL` F-9); Helios rechnet sie aus Bewegungen und Seriennummern-Journal, damit sie auch ohne die 2,5 Mio.
  Historienzeilen stimmen (4.9).
- **Feste Nummern** [Beobachtet]: Lagerkunden 4, 5, 6, 8, 10 und Benutzer 1, 220, 221, 252, 461 stehen im Code; in
  Helios gibt es keine.
- **Zulieferung Shared:** Helios hat weder Strichcode- noch Bildbaustein im Druck noch einen Excel-Schreiber
  (`SH/Printing/PrintBlocks.cs:38-82`; `H/docs/druck/druckgrundlage.md:171`); Paket OX baut sie ohne neue Abhängigkeit
  (QRCoder ist eingebunden, `.xlsx` über `System.IO.Compression`).
- **Pakete:** OX (W4), OD, OL, OM, OA, OW (W5; `GL` 7). **Fragen:** neun, die wichtigsten zu Etikettenformaten, Mengenartikeln
  in den Listen und den Rechten der WMS-Rollen (10).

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
| «Kundenartikel-Gruppe», «Kundenartikel-Kategorie», «Hersteller» | Ordnungsbegriffe je Lagerkunde |
| «Artikel-Preismodell» | Preise je Kategorie × Distanz × Prozessschritt und Zuordnung der Schritte zu den Auftragstypen |
| «Auftrag Schnellerfassung» | Lagerauftrag in einem Schritt anlegen und das Dossier öffnen |
| Maske «Auftrag», WMS-Teil | Kundenartikel-Positionen («Möbel») mit Raum und Auftragstyp, Seriennummern je Position, Lieferschein WMS drucken und ablegen |
| Maske «Lager», WMS-Zusatz | Kürzel, Masse, Paletten je Regal pflegen, Fächer generieren und löschen, Lagerplatz-Etiketten, Lagerauftrag abschliessen |
| «Lager-Auswertungen» (neu als Maske) | die 16 Excel-Mappen als Listen mit Anzeige und Excel-Export |

### 1.2 Abgrenzung

| Gegenstand | gehört | Teil 2 liefert |
|---|---|---|
| Datenmodell, Regeln, Befehle und Abfragen der WMS-Stammdaten, Seriennummern, Lageraufträge, Preise, Historie | Teil 1 | Oberfläche gegen deren Routen (6.1); Anforderungen an die Felder (3.3) |
| Maske «Lager» (Baum, Struktur, Buchungen, Drucklisten, Inventur) | `LE` (LS, LB, LD, LN) | nur das Menü «WMS» und den Knopf «Auftrag schliessen» an zwei Einsatzstellen (6.5; `LE` 6.7, `LE:590-595`) |
| Materialschein-Masken, Rüst- und Lieferschein des ERP | `MS` | den Lieferschein WMS (`MS:73-74`) |
| Portal-Konto, Token, «Zugriffsberechtigung Web» | Teil 4 | in «Lagerkunde» nur die Anzeige des Zugangs und einen Knopf, der den Befehl von Teil 4 ruft |
| Scanner-Oberfläche, Barcode-Regeln | Teil 3 | die Etiketten, die der Scanner liest (Symbologien nach `A27` 6.1) |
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
| `LagerortEtikettenWMS.lbl` | Lager → Drucken → «Lagerfach Etiketten» | `usp_WMS_WARE_GetWarehouseBinName` | Code 128 des Platzcodes (169 × 31 mm), darunter der Platzcode als Text, ein Pfeilbild je nach Ebene «00» oder nicht | Etikett 200 × 65 mm, eines je Blatt | `RPT/LagerortEtikettenWMS.lbl:149`, `:224`, `:240-375`, `:488-499` |
| `ArtikelInfoblatt.lbl` | Artikel → Drucken → «Artikelinfoblatt»; Dialog Artikelgruppe, Artikel, «Serien-Nr. Ja / Nein» | `usp_ITEM_LL_GetItemInfo` | PDF417 der Artikelnummer, Artikelnummer, Lagerkunde, Bezeichnung, «L / B / H», Farbe, Material, erstes Bild | A4 | `RPT/ArtikelInfoblatt.lbl:149-1068`, `:1274-1275`; `BLW/clsWMS.cs:207-318`; `RPW/dlgItemInfo.cs:100-279`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:33-68` |

### 2.10 Die 16 Excel-Mappen (`XLS:146-241`, Ordner `XS_Lager`)

Alle Mappen rufen je eine Prozedur der WMS-Datenbank mit dem Lagerkunden als ersten Parameter. «SN-Journal» =
`tblItemSerialNoJournal`, Bewegungsart 1 Einlagern, 2 Auslagern, 3 Umlagern [Beobachtet in den Prozeduren].

| Nr. | Mappe | Prozedur | Parameter | Spalten | Grundlage im Original | Fundstelle |
|---|---|---|---|---|---|---|
| L01 | Abrechnungsliste | `usp_WMS_ORDE_GetOrderStepsCost` | Lagerkunde, von, bis | Auftrag, Titel, Gebäude, je Prozessschritt eine Spalte (Menge), Datum, Betrag | Etappen im Zeitraum mit «in Disposition» = 1; Menge = grösser von bestellt und geliefert; Preis aus dem Preismodell (Kategorie, Distanz **1 fest**, Schritte des Auftragstyps) | `WSQL/procedures/usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:76-90`, `:100-160`, `:225-299` |
| L02 | Anzahl-Paletten-Detail | `usp_WMS_WARE_GetPalettePerCustomer` (`nein`) | Lagerkunde | Artikelnummer, Artikelbezeichnung, Lagerort, Menge | Seriennummern Status 1 und 2, Seriennummern-Artikel ohne Zubehör, je Artikel × Fach | `…GetPalettePerCustomer.sql:30-69` |
| L03 | Anzahl-Paletten-Total | dieselbe (`ja`) | Lagerkunde | Anzahl Paletten | Seriennummern Status **1**; Zahl der Paare Artikel × Fach | `…GetPalettePerCustomer.sql:71-95` |
| L04 | Anzahl-Paletten-Lagerort-Total-Datum | `usp_WMS_WARE_GetPalettePerCustomerLocationDateTotal` | Lagerkunde, Datum | Anzahl Lagerorte, Anzahl Paletten pro Artikel, Anzahl Artikel | Bestandshistorie des Tages (Detail und Total) | `…LocationDateTotal.sql:26-44` |
| L05 | Anzahl-Paletten-Total-Datum | `usp_WMS_WARE_GetPalettePerCustomerDateTotal` | Lagerkunde, Datum | Anzahl Paletten | Lagerjournal bis Datum, Saldo je Artikel × Fach > 0 | `…DateTotal.sql:26-66` |
| L06 | Artikel-Anzahl | `usp_WMS_WARE_GetPalettePerCustomerDate` | Lagerkunde, Datum | Artikelnummer, Artikelbezeichnung, Menge | SN-Journal bis Datum: Zugänge minus Abgänge je Artikel | `…PalettePerCustomerDate.sql:26-139` |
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

**Gruppe, Kategorie, Hersteller** (600 × 480): Leiste, Zeile «Lagerkunde», Formular, darunter die Tabelle. Hersteller
(neu) mit den Spalten Firma, Name, Ort, Telefon, E-Mail, Web.

**Artikel-Preismodell:** Kopfzeile Lagerkunde · Preismodell · drei Knöpfe; darunter drei Raster übereinander
(Preise 50 %, Schritte je Auftragstyp 30 %, Summe 20 %); die Preiszellen sind Zahlenfelder `w-20`; Spalten über
Kategorie × Distanz blättern waagrecht im Rahmen.

**Auftrag Schnellerfassung** (600 × 480): zwei Blöcke wie im Original, «XS:Dispo» heisst «Auftrag», «XS:Lager» heisst
«Lager»; Knopf «Auftrag erstellen» rechts unten.

**Auftrag, Unterreiter «Möbel»:** Kopfzeile «Lagerkunde: ‹Name› (‹Nr.›) · Scanner: ‹Bearbeitungsstand› (‹Bearbeiter›)»;
Tabelle Artikel (Rest) · Menge `w-20` · Verfügbar `w-20` · Preis `w-24` · Gesamt `w-24` · Liefermenge `w-20` ·
Raum `w-28` · Auftragstyp `w-32` · Serien-Nr. `w-16` (zusammen rund 740 px, «Artikel» mindestens 200 px); rechts
eine Spalte «Seriennummern der Position» (280 px), zu Beginn eingeklappt; ausgeklappt blättert die Tabelle waagrecht
in ihrem Rahmen, nichts überlappt.

**Lager, Menü «WMS»:** ein Menüknopf in der Werkzeugleiste der Maske «Lager» mit den Einträgen «WMS-Angaben…»,
«Fächer generieren…», «Fächer im Regal löschen…», «Lagerplatz-Etiketten», «Lagerauftrag abschliessen…».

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
Seriennummern, Lagerauftrag abschliessen, Fächer generieren und löschen. Die einzige Ablage, die Teil 2 selbst
anstösst, ist das PDF des Lieferscheins in der Dokumentablage (Port P-WD2, 6.2).

### 3.2 Gelesene Daten

| Quelle | Eigentümer | wofür | Zugriff |
|---|---|---|---|
| `warehouse.wms_clients`, `wms_client_branches` (`WK` 3.3) | Teil 1 | alle Masken (Filter), Kopf/Fuss des Lieferscheins, Listen | Leser von Teil 1 (6.1) |
| Kundenartikel = `warehouse.wms_items`, `wms_item_pictures`, `wms_files` | Teil 1 (`WK` E-1) | Etiketten, Infoblatt, Listen | `IWmsItemCatalog` (`WK` 6.6); Namen auch über `IWarehouseItemCatalog` mit dem Dekorator von Teil 1 (`WK` 6.3) |
| `wms_item_groups`, `wms_item_categories`, `wms_manufacturers` | Teil 1 | Listen (Zubehör), Infoblatt-Filter | `IWmsItemCatalog` |
| `warehouse.serial_numbers`, `serial_number_journal` | Teil 1 (`GL` E-5) | Seriennummer-Etiketten, Listen L02, L03, L06–L15, Reiter «Möbel» | Lesespeicher OL (EF über `WarehouseDbContext`, nur lesen) |
| `storage_locations` (mit Kürzel, Massen, Paletten je Regal) | LK + Spalten von Teil 1 | Lagerplatz-Etiketten, Spalte «Lagerort» | `IWarehouseTreeReader`, `LocationTree` (`LE` 8.3) |
| `stock_balances`, `stock_movements` | LK | Listen L05, L06, L11, L14 (Bestand, Stichtag) | `IStockRepository`, `IStockJournalReader` (`LE` 8.3) bzw. Lesespeicher OL |
| Kundenartikel-Positionen `wms_order_lines` (`WK` E-2) | Teil 1 | «Möbel», Lieferschein, L01, L16 | `IWmsTaskDirectory`, `IWmsDeliveryNoteData` (`WK` 6.6) |
| `warehouse.wms_tasks` (Sperre, Bearbeitungsstand) | Teil 1 (`WK` E-3) | Kopfzeile «Möbel» | `IWmsTaskDirectory` |
| `warehouse.wms_price_models` und Teile | Teil 1 | L01 | Preisregel von Teil 1 |
| `warehouse.wms_stock_history_*` | Teil 1 | Abgleich in `xslager-desk-check` (7.3) | Lesespeicher OL |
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
| `Labels:Serial:WidthMm`, `HeightMm` | 100, 50 | Annahme (Vorlage fehlt; Frage F-WM-1) |
| `Labels:Item:WidthMm`, `HeightMm` | 100, 50 | Annahme (Vorlage fehlt) |
| `Labels:Bin:WidthMm`, `HeightMm` | 200, 65 | `RPT/LagerortEtikettenWMS.lbl:495-496` |
| `Labels:MaxPerPrint` | 2'000 | Annahme (WR-M65) |
| `Reports:MaxExportRows` | 100'000 | Annahme (grösste Liste L14/L15 rund 38'000 Zeilen, `INV`) |
| `Reports:PageSize` | 100 | Annahme |
| `DeliveryNote:StoreAtTaskByDefault` | `true` | wie Original (WR-M57) |

### 3.5 Masken, Schlüssel und Rechte

Rechte entstehen aus dem Präfix der Maske mit `.view`, `.edit`, `.delete` und den Zusatzrechten (`MC:131-173`,
`:90-96`). Ein Recht ohne Maske lässt sich in der «Zugriffsberechtigung» nicht vergeben; darum hängen die WMS-Zusätze
der Maske «Lager» als Zusatzrechte an deren Maske `Warehouse` (Präfix `warehouse.stock`, `GP` 4.7).

| Schlüssel | Titel | Menüplatz (`MJ`) | `legacyContextId` | Präfix | Zusatzrechte |
|---|---|---|---|---|---|
| `WmsClient` | Lagerkunde | Stammdaten, nach «Bereich» | neu (Kontext «Mandant» hat die Kennung von «Bereich») | `warehouse.wms.clients` | – |
| `WmsItem` | Kundenartikel | Stammdaten → Artikel, nach «Artikelpreise» | neu | `warehouse.wms.items` | – |
| `WmsItemGroup` | Kundenartikel-Gruppe | dort, danach | neu | `warehouse.wms.itemgroups` | – |
| `WmsItemCategory` | Kundenartikel-Kategorie | dort, danach | neu | `warehouse.wms.itemcategories` | – |
| `WmsManufacturer` | Hersteller | dort, danach | neu (keine Maske im Original) | `warehouse.wms.manufacturers` | – |
| `ItemPriceModel` | Artikel-Preismodell | dort, danach (WMS: nach «Artikelpreise», `WCTX/Dispo:142`) | `d8781172-5413-48c1-bf45-b5a907555470` | `warehouse.wms.pricemodels` | – |
| `OrderAdd` | Auftrag Schnellerfassung | Geschäft, nach «Offerte» (`WCTX/Dispo:153`) | `6654c00a-6acb-4e35-89a6-0efe0989cdaa` | `warehouse.wms.quickorders` | – |
| `WmsReports` | Lager-Auswertungen | Geschäft, nach «Kundenlager» | neu | `warehouse.wms.reports` | – |
| `Warehouse` (besteht, `LE`) | Lager | – | – | `warehouse.stock` | `.wmsbins` (Ändern: WMS-Angaben, Fächer generieren), `.wmsbinsdelete` (Löschen: Fächer löschen), `.wmsclosetask` (Ändern: Lagerauftrag abschliessen) |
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
| `WarehousePage.tsx`, `WarehouseNodeRef` (`LE` 8.5) | LS | Einsatzstelle des Menüs «WMS» |
| Dialog «aus Auftrag übernehmen» (`LE` 8.4 «L3», `ListIssueTasks`) | LB | Einsatzstelle «Auftrag schliessen» |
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
| WR-M10 | Lagerkunde Pflicht; vorbelegt mit dem Lagerkunden der Kopfzeile; nach dem Anlegen nur mit dem Recht Administrator änderbar und nur ohne Bestand und Seriennummern (Teil 1) | `WCTX/Item:14`, `:58`, `:548-549` |
| WR-M11 | Gruppe, Kategorie und Hersteller nur desselben Lagerkunden (das Original zeigt alle Hersteller, FW-08) | `WCTX/Item:174-191`, `:65-69` |
| WR-M12 | Gesamtmenge, Kundenmenge, Reservierte Menge und Lagermenge sind berechnet und gesperrt | `WCTX/Item:616-631` (Felder mit `enabled="false"`) |
| WR-M13 | Volumen 0–10'000, übrige Mengen und Masse ≥ 0 mit zwei Stellen | Prüfer `Number.Min0.Max10000`, `Number.Min0` (`WCTX/Item:619`, `:621-641`) |
| WR-M14 | Bilder: JPEG, PNG, GIF, BMP (`WK` WR-16), höchstens 10 MB je Bild (Annahme; heute rund 0,5 MB im Mittel, 1'227 MB / 2'267); das erste Bild der Reihenfolge ist das Vorschaubild für Infoblatt, Scanner und Portal; Reihenfolge änderbar (neu) | `WSQL/tables/tblItemPicture.sql:2`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:51` |
| WR-M15 | Reiter «Artikel Seriennummern» nur lesen: keine neue Seriennummer und kein Löschen in der Maske (Seriennummern entstehen beim Erfassen am Scanner, Teil 1/3) | `WCTX/Item:740`, `:757`; FW-04, FW-05 |
| WR-M16 | «Seriennummer suchen»: ganze Nummer oder Anfang (mindestens 4 Zeichen, neu), über die Lagerkunden im Sichtbereich; Treffer Artikelnr., Bezeichnung, Seriennummer, Status, Bemerkung (bei «bei Kunde» Auftrag und Kunde, sonst Lagerort), Datum; Doppelklick öffnet den Artikel im Reiter «Artikel Seriennummern» | `WSQL/procedures/usp_ITEM_GetItemSerialNo.sql:35-45`, `:59`; `WCTX/Item:374-379` |
| WR-M17 | Zustandstexte einheitlich aus Teil 1: 0 «erfasst», 1 und 2 «eingelagert», 3 «bei Kunde», 4 «entsorgt», 7 «Umlagerung» (5 und 6 nach Teil 1) | `WSQL/procedures/usp_WMS_ITEM_GetItemSerialList.sql:29-34`; `GL` 4.2 |
| WR-M18 | Filter «nur aktive Artikel» wie Original; Vorgabe aus | `WCTX/Item:140-152`, `:293-335` |
| WR-M19 | Drucken bietet: «Artikelinfoblatt», «Seriennummer-Etiketten», «Artikelnummer-Etiketten» (neu wählbar); «PNG zu Jpg» entfällt | `RPW/dlgItemSelectPrintlist.cs:57-69`; W-WM-02 |

### 4.3 Gruppe, Kategorie, Hersteller

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M20 | Je Lagerkunde: die Liste zeigt nur die Einträge des gewählten Lagerkunden (berichtigt, FW-07); ein neuer Eintrag erhält ihn | `WCTX/ItemGroup:15`, `:165-166`; `WCTX/ItemCategory:154-155` |
| WR-M21 | Gruppe: Typ Pflicht (Liste 1078), Beschreibung Pflicht, Sortierung ganzzahlig; Kennzeichen Bestellbar, Zubehör, Lagermiete; «Zubehör» nimmt die Artikel aus den Paletten- und Bewegungslisten | `WCTX/ItemGroup:188-198`; `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:60` |
| WR-M22 | Kategorie: Nr. und Beschreibung; die Kategorie ist Achse des Preismodells | `WCTX/ItemCategory:172-175`; `WSQL/tables/tblItemPriceModelDetail.sql` |
| WR-M23 | Hersteller (neu als Maske): Firma oder Name Pflicht, Land aus der Länderliste, E-Mail und Web geprüft | `WSQL/tables/tblItemManufacturer.sql:4-21` |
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
| WR-M31 | Kunde vorbelegt mit dem Kunden des Lagerkunden (neu); Dossiers: aktive, nicht gesperrte Dossiers des Kunden in Bereich und Sparte (wie `@IsActiveByDate = 1`) | `WCTX/OrderAdd:84-96` |
| WR-M32 | Das Original verlangt zusätzlich ein WMS-Dossier (frei; leer = Monatsdossier) und eine WMS-Checkliste. In einer Datenbank gibt es ein Dossier und eine Checkliste je Auftrag: die Felder entfallen (A-WM-04); bietet Teil 1 das Monatsdossier an (`GL` 4.2), darf «Dossier» leer bleiben und die Maske zeigt «leer = Monatsdossier des Lagerkunden» | `WCTX/OrderAdd:248-255`; `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:63-107` |
| WR-M33 | Ein Befehl, eine Speicherung (Teil 1); Fehler werden angezeigt, nichts wird halb angelegt | FW-11 |
| WR-M34 | Sachbearbeiter ist der angemeldete Benutzer, Zuständige aus dem Dossier (Regel des Auftrags); keine festen Benutzer | `ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:45-49` |
| WR-M35 | Nach Erfolg öffnet Helios die Maske «Dossier» mit dem Dossier (wie Original); die Meldung nennt die Auftragsnummer mit Sprung in «Auftrag» (neu) | `CTW/xsOrderAddManager.cs:75-98` |

### 4.6 Auftrag, WMS-Teil

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M40 | Der Unterreiter «Möbel» erscheint nur bei Aufträgen mit WMS-Teil (Lagerauftrag nach Teil 1) und dort an zweiter Stelle nach «Dienstleistung» (Platz von «Verkauf» im ERP) | `WCTX/Order:1881-1906` |
| WR-M41 | Artikel-Auswahl: aktive Kundenartikel des Lagerkunden des Auftrags | `WCTX/Order:712-722` |
| WR-M42 | Spalten wie Original; «Verfügbar» = Lagermenge minus reservierte Menge (Teil 1), «Liefermenge» schreibt nur der Buchungsdienst (Teil 1/3) | `WCTX/Order:1897`, `:1903`; `GL` 4.2 |
| WR-M43 | Auftragstyp Pflicht (Liste 1087), Vorgabe 1 «Lieferung/Auslagern»; Raum frei (100 Zeichen, Annahme) | `WCTX/Order:1904-1905`, `:500-505` |
| WR-M44 | Bearbeiten nur, wenn die Etappe bearbeitbar ist (Status 15–24, Auftrag R-36) und der Scanner sie nicht in Bearbeitung hat (Teil 1 E-3); sonst nur lesen mit Hinweis «in Bearbeitung durch ‹Benutzer›» | `EXT` (`TaskTabProps.taskStatus`); `GL` 3.2 Folge 1 |
| WR-M45 | «Seriennummern der Position» (neu): die über das Journal mit der Position verbundenen Seriennummern (Ein- und Auslagerung), mit Nummer, Asset-Nr., Status und Zeitpunkt; nur lesen | `WSQL/tables/tblItemSerialNo.sql:13`; `WSQL/procedures/usp_WMS_ITEM_GetItemSerialJournalExcel.sql:49-51` |
| WR-M46 | Kundenartikel-Positionen werden nicht fakturiert (Teil 1 E-2); Preis und Gesamt sind Angaben zur Abrechnung des Lagerkunden; die Fusszeile des Reiters zeigt «nicht fakturiert» | `WSQL/triggers/utr_ORDE_UpdOrderDetail.sql:80-82` |
| WR-M47 | «Lieferschein WMS» in der Werkzeugleiste nur bei Aufträgen mit WMS-Teil; Etappe = gewählte Etappe, sonst Auswahl | `BLW/clsOrder.cs:1793` |

### 4.7 Druck

**Lieferschein WMS** (Reihenfolge der Vorlage `RPT/MaterialscheinWMS.lst`):

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M50 | Inhalt und Reihenfolge wie die Vorlage (2.9): Kopf · Dossier-Nr. · Auftrag «‹Nr›-M‹Etappe›» · Titel · Sachbearbeiter/Tel. · Auftraggeber · Bestellung · Adressen · Wunschdatum mit Hinweis · Zeitrahmen · Bemerkung · Instruktionen · Positionen · Unterschriften · Bemerkungszeile · Ausstelldatum, Kontakt, Telefon · Legende · Fuss | `RPT/MaterialscheinWMS.lst:176-8250` |
| WR-M51 | Titel: «Lieferschein», wenn die Etappe «in Disposition anzeigen» hat; sonst der Titel der Variante («Materialschein» aus der Maske; «Reservationsbestätigung», «Änderungsbestätigung», «Auftragsbestätigung» für Teil 4) | `RPT/MaterialscheinWMS.lst:496`; `BLW/clsWMSApiAccount.cs:1102-1118` |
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
| WR-M61 | Artikelnummer-Etikett: für die markierten Artikel (Reiter «Liste») oder alle des Filters, Anzahl je Artikel 1–99; QR-Code der Artikelnummer, darunter Artikelnummer, Bezeichnung, Farbe, Material (je eine Zeile, wenn gesetzt) | `WSQL/procedures/usp_ITEM_LL_GetItemNoLabel.sql:27-36`; FW-02 |
| WR-M62 | Lagerplatz-Etikette: gewählter Ort und alle Fächer darunter, nur Fächer mit vollständigem Platzcode «Kürzel Lager-Geschoss-Regal-Fach»; Code 128 des Platzcodes (169 × 31 mm), darunter der Platzcode als Text; Pfeil nach unten bei Ebene «00», sonst nach oben (Annahme zur Richtung, die Bilder liegen nur als Daten vor); sortiert nach Platzcode; Fächer ohne vollständigen Code als Hinweisliste | `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-40`; `RPT/LagerortEtikettenWMS.lbl:149`, `:224`, `:240-375` |
| WR-M63 | Infoblatt: Filter Lagerkunde (Pflicht), Gruppe, Artikel, «mit Seriennummer» (alle / ja / nein; berichtigt, FW-23); je Artikel eine A4-Seite: QR-Code der Artikelnummer (statt PDF417, A-WM-08), Artikelnummer, Lagerkunde, Bezeichnung, «L / B / H», Farbe, Material, Vorschaubild (sonst leer) | `RPT/ArtikelInfoblatt.lbl:149-1068`; `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:33-68` |
| WR-M64 | Ausgabe als PDF zum Öffnen oder Speichern; kein Direktdruck auf einen Etikettendrucker (`H/docs/druck/druckgrundlage.md:171`; Frage F-WM-1) | – |
| WR-M65 | Höchstens `MaxPerPrint` Etiketten je Druck (Vorgabe 2'000; ein Lager mit 3'393 Fächern wird je Geschoss gedruckt); mehr → Meldung «Bitte Auswahl einschränken» | Annahme |

### 4.8 Lager, WMS-Zusatz

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M70 | Das Menü «WMS» ist aktiv für Knoten unter einem WMS-Lagerhaus (Kennzeichen von Teil 1) und mit den Zusatzrechten aus 3.5; «Lagerplatz-Etiketten» mit `warehouse.stock.view` | 3.5 |
| WR-M71 | WMS-Angaben: Kürzel je Ebene (Lager, Geschoss, Regal: ohne «-», weil der Platzcode mit «-» trennt; Fach: «NN-EE» oder frei; je höchstens 50 Zeichen (`WK` 3.7), die zwei Zeichen nach dem ersten «-» sind die Ebene), Länge/Breite/Höhe am Fach ≥ 0, Paletten je Regal ganzzahlig ≥ 0 oder leer (`WK` WR-31); Hinweis, wenn der Platzcode im Lager doppelt vorkäme | `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-40`; Annahme Länge; FW-14 |
| WR-M72 | Fächer generieren (Regal): Fach-Nr. von–bis (Vorgabe 1–59), Ebene von–bis und Schritt (Vorgabe 0–10, 10), Masse (Vorgabe Länge 120, Breite 80, Höhe 180); Name und Kürzel «NN-EE»; vorhandene Namen werden übersprungen; Vorschau «n neu, m übersprungen» und Rückfrage | `WSQL/procedures/usp_WMS_WARE_GenerateWarehouseBin.sql:30-37`, `:97`, `:111` |
| WR-M73 | Fächer im Regal löschen: nur Fächer ohne Bestand, Belegung, Seriennummer und Unterknoten (`LE` R-L04); Rückfrage mit Anzahl «n löschen, m behalten (mit Inhalt)»; weiches Löschen wie im Lager | FW-13 |
| WR-M74 | Lagerauftrag abschliessen: Etappe wählen (Liste wie «aus Auftrag übernehmen»), Rückfrage «n offene Positionen dieser Etappe abschliessen?»; setzt Positionen der Gruppenarten 1 und 3 mit Status < 30 auf 30 (Befehl von Teil 1 über den Auftrag); **nicht** automatisch beim Auslagern (A-WM-07) | `WSQL/procedures/usp_WARE_CloseOrderTask.sql:29-39`; `WCTX/Warehouse:366`, `:518` |

### 4.9 Listen («Lager-Auswertungen»)

Gemeinsam (WR-M80): Lagerkunde Pflicht (ausser L15 mit «alle»); von ≤ bis; Stichtag ≤ heute; Anzeige auf dem Server
geblättert; Excel-Datei mit Blatt «Daten» (Kopfzeilen: Titel, Lagerkunde, Filter, «Stand ‹Datum Zeit›»; dann die
Tabelle mit Spaltenköpfen, Zahlen als Zahl, Datum als Datum) bis `MaxExportRows`, darüber Meldung «Bitte Filter
einschränken»; Dateiname «‹Mappe›_‹Lagerkunde-Nr›_‹JJJJMMTT›.xlsx». Spaltenköpfe wie die Mappen, Schreibfehler
berichtigt («Serien-Nr», «Artikel-Nr», FW-20, FW-21). Grundlage in Helios: Seriennummern und Seriennummern-Journal
(Teil 1) für die Seriennummern-Listen, Bestand und Bewegungen (Lagerkern) für die Mengenlisten.

| Nr. | Liste | Regel in Helios | Abweichung zum Original |
|---|---|---|---|
| WR-M81 | L01 Abrechnungsliste | Etappen der Aufträge **des Lagerkunden** mit Datum im Zeitraum und «in Disposition anzeigen»; je Kundenartikel-Position: Menge = grösser von bestellt und geliefert; Preis = Preisregel von Teil 1 (Kategorie des Artikels, Distanz aus dem Filter – Vorgabe `DefaultDistanceId` des Lagerkunden, sonst die Distanz mit dem kleinsten «Km von» (`WK` WR-71) –, Schritte des Auftragstyps); eine Spalte je Prozessschritt (Menge), Spalte Betrag = Σ; Gebäude = Name der ersten Lieferadresse (Art 2) | Lagerkunde filtert die Etappen (FW-22); Distanz wählbar (Frage F-WM-3); nur das gewählte Preismodell |
| WR-M82 | L02 Anzahl Paletten – Detail | Seriennummern im Zustand «eingelagert» (1, 2) der Seriennummern-Artikel ohne Zubehör, je Artikel × Fach: Artikelnummer, Bezeichnung, Lagerort (Pfad), Menge | wie Original |
| WR-M83 | L03 Anzahl Paletten – Total | Anzahl Paare **Kundenartikel × Fach** mit Bestand > 0 ohne Zubehör (Zählweise des Nachtlaufs, `WK` WR-80; Abgleich 26.11.2026), dazu Spalte «belegte Fächer» | Original nur Zustand 1 (FW-16); Zählweise nach Q-WK-2 (`GL` 8) |
| WR-M84 | L04 Paletten je Lagerort am Stichtag | Anzahl Lagerorte (belegte Fächer), Anzahl Paletten pro Artikel (Paare Artikel × Fach), Anzahl Artikel (Stück) am Ende des Stichtags, gerechnet aus den Bewegungen bis Stichtag; für Tage vor dem Stichtag der Einführung zusätzlich die übernommenen Totale der Historie (Teil 1) als Vergleich | ohne Historien-Detail (`GL` F-9); Abweichung zur Historie als Hinweis |
| WR-M85 | L05 Anzahl Paletten am Stichtag | Anzahl Paare Kundenartikel × Fach mit positivem Saldo ohne Zubehör am Ende des Stichtags (aus `stock_movements`; wie Original und `WK` WR-80), dazu «belegte Fächer» | wie Original |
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

### 4.10 Rechte und Sichtbereich

| Nr. | Regel | Beleg |
|---|---|---|
| WR-M97 | Jede Maske prüft ihr Präfix (3.5) auf dem Server; Druck aus «Kundenartikel» mit `warehouse.wms.items.view`; Listen mit `warehouse.wms.reports.view`; Lieferschein WMS mit `order.orders.view`; Etiketten der Lagerorte mit `warehouse.stock.view` | `_auftrag-bau.md` Regel 7 |
| WR-M98 | Lagerorte in Etiketten und Listen nur im Sichtbereich (`LE` R-L05, `GP` G-W09) | `GP:170` |
| WR-M99 | Lagerkunden: alle Lagerkunden für Inhaber der Rechte (wie Original, das nicht einschränkt); schränkt Teil 1 über den betreuenden Bereich ein, folgt die Oberfläche | `WCTX/Item:481-482`; Annahme |

### 4.11 Vermutete Fehler des Originals (aus Code und Masken gelesen, nicht an Daten geprüft)

| Nr. | Befund | Beleg | Berichtigung |
|---|---|---|---|
| FW-01 | Seriennummer-Etikett druckt alle Zeilen der Hilfstabelle `xst_tmpSerialNo` (0 Zeilen, kein Schreiber), nicht die gewählten Seriennummern | `WSQL/procedures/usp_ITEM_LL_GetItemSerialNoLabel.sql:26-42`; `INV` | WR-M60 |
| FW-02 | Artikelnummer-Etikett nicht wählbar; Lagerkunde 8 fest; immer alle Artikel | `RPW/dlgItemSelectPrintlist.cs:57-69`; `BLW/clsWMS.cs:153` | WR-M61 |
| FW-03 | «PNG zu Jpg» wandelt die Bilder des Lagerkunden 10, Firma 1 fest um | `BLW/clsWMS.cs:320-337` | entfällt; Teil 1 prüft Bilder beim Hochladen (W-WM-02) |
| FW-04 | «Neue Seriennummer»: Gruppe unsichtbar, Prozedur `usp_ITEM_NewItemSerialNo` fehlt in beiden Datenbanken | `WCTX/Item:740`, `:250`; `output/db/*/raw/stored_procedures_list.json` (0 Treffer) | entfällt (WR-M15) |
| FW-05 | Eine Seriennummer lässt sich in der Tabelle löschen (Löschen speichert), ohne Journal und ohne Bestandsprüfung | `WCTX/Item:757` | nur lesen (WR-M15) |
| FW-06 | Suche nach Seriennummer über alle Lagerkunden, nur exakt; Kundenname aus der leeren WMS-Kundentabelle | `WSQL/procedures/usp_ITEM_GetItemSerialNo.sql:38`, `:59`; `INV` (`tblCustomer` 0) | WR-M16; Kunde über `IWarehouseNames` |
| FW-07 | Filter «Mandant» in Gruppe und Kategorie ohne Wirkung (keine Aktion `Request`); Liste aller Lagerkunden | `WCTX/ItemGroup:46-60`, `:165-166`; `WCTX/ItemCategory:154-155` | WR-M20 |
| FW-08 | Hersteller-Liste der Artikelmaske ohne Lagerkunde | `WCTX/Item:65-69` | WR-M11 |
| FW-09 | Feldmissbrauch: Kennzeichen in `intPriceID`, Bestätigungs-E-Mail in `strOtherPagesTray`, Beschriftung «Auftragsgruppe» für den Ort; das Menü «Neu» heisst für Sparte und Standort beide «Branche» | `WCTX/CompanyDepartment:155-157`, `:248-249`, `:258-262` | eigene Felder und Beschriftungen (3.3) |
| FW-10 | Lagerkunde, Sparte, Standort löschen ohne Prüfung der Verweise | `WCTX/CompanyDepartment:51-53`, `:269` | WR-M08 |
| FW-11 | Schnellerfassung: zwei Speicherungen ohne Transaktion, Fehler verschluckt, Monatsdossier ohne Jahr, Benutzer fest | `BLW/clsWMS.cs:497-529`; `WSQL/procedures/usp_WMS_ORDE_CreateOrder.sql:71`, `:92-93`; `ESQL/procedures/usp_WMS_ORDE_CreateOrder.sql:45-49` | WR-M32 bis WR-M34 |
| FW-12 | «Auftrag schliessen» ohne Rückfrage; dieselbe Aufgabe läuft beim Speichern einer Auslagerung mit der zuletzt angekreuzten Etappe [Abgeleitet] | `WCTX/Warehouse:366`, `:518-526`, `:735` | WR-M74 |
| FW-13 | Fächer löschen: hart, ohne Bestandsprüfung; die Freigaben werden nach den Zuordnungen gelöscht und bleiben stehen; Bestandsknoten unter den Fächern bleiben ohne Eltern | `WSQL/procedures/usp_WMS_WARE_DeleteWarehouseBinInRack.sql:44-46` | WR-M73 |
| FW-14 | Fächer, die in der Maske «Lager» angelegt werden, haben kein Kürzel: der Platzcode wird «L-G-R-» und weder Etikett noch Scanner finden das Fach | `WCTX/Warehouse` (keine Bindung `strAbbr`); `WSQL/procedures/usp_WMS_WARE_GetWarehouseBinName.sql:31-38` | WR-M71, Hinweisliste in WR-M62 |
| FW-15 | Lieferschein: Lagerorte je Position werden berechnet und verworfen; zwei Textverknüpfungen mit `TOP 1` vor dem Join bleiben leer; der leere Schein nimmt Lagerkunde 4 fest; Ablage mit Benutzer 1, Firma 1 | `WSQL/procedures/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:760-806` («obsolete» `:802`), `:440`, `:442`, `:517-519`; `BLW/clsOrder.cs:1963-1964` | WR-M52, WR-M56, WR-M57; leerer Schein entfällt (W-WM-06) |
| FW-16 | Paletten: «Total» zählt nur Zustand 1, «Detail» Zustand 1 und 2 (gezählt werden Paare Artikel × Fach wie in der Historie) | `WSQL/procedures/usp_WMS_WARE_GetPalettePerCustomer.sql:63`, `:87`, `:92`; `…DateTotal.sql:56` | WR-M83, WR-M85 |
| FW-17 | Lagerumschlag teilt durch einen Bestand 0; ab 3.4.2023 Bestand aus der Historie des Vortags | `WSQL/procedures/usp_WMS_ITEM_GetInventoryTurnover.sql:102`, `:109`, `:127` | WR-M91 |
| FW-18 | Ein-, Aus- und Entsorgungslisten zählen nur Seriennummern-Artikel; Mengenartikel fehlen | `WSQL/procedures/usp_WMS_ITEM_GetItemMoveIn.sql:84-88`; `…MoveOut.sql:83-87` | WR-M87 bis WR-M89 (Frage F-WM-2) |
| FW-19 | Reservierte Artikel: Aufträge und Etappen jedes Zustands, auch gelöschte Aufträge; Teil-Lieferungen fehlen (`decQtyDelivered = 0`) | `WSQL/procedures/usp_WMS_ORDE_GetItemReserved.sql:36-41` | WR-M96 |
| FW-20 | Lagerplatz-Information: ohne Lagerkunde fest 6 und 8, immer ohne 4 und 5; Spaltenkopf «Artikle-Nr» | `WSQL/procedures/usp_WMS_WARE_GetBinInfoAll.sql:57`, `:64`, `:78` | WR-M95 |
| FW-21 | Seriennummern-Status: Spaltenkopf «Sierien-Nr»; Auftragsnummer filtert nur in Anzeige 2 | `WSQL/procedures/usp_WMS_ITEM_GetItemSerialExcel.sql:39`, `:53-63` | WR-M93 |
| FW-22 | Abrechnungsliste: Distanz fest 1; Etappen aller Lagerkunden; Schritte aller Preismodelle des Lagerkunden; globale Hilfstabellen `##T55`/`##T66` stören gleichzeitige Aufrufe | `WSQL/procedures/usp_WMS_ORDE_GetOrderStepsCost.sql:72`, `:76-90`, `:132-136`, `:252`, `:294` | WR-M81 |
| FW-23 | Infoblatt: ohne Häkchen «Serien-Nr.» nur Artikel **ohne** Seriennummer, nie alle | `WSQL/procedures/usp_ITEM_LL_GetItemInfo.sql:34-35`, `:67` | WR-M63 |
| FW-24 | Paletten je Regal hat keinen Leser ausser einer Scanner-Prozedur ohne Aufrufer | `WSQL/procedures/usp_WMS_SD_WARE_GetWarehouseFloorRackBin.sql:59-61` | Feld bleibt (WR-M71), keine Regel |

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
| `WmsPrintRules.BinCode(string? warehouse, string? floor, string? rack, string? bin)` → `null`, wenn ein Kürzel fehlt | WR-M62, WR-M71 |
| `WmsPrintRules.BinLevel(string? binAbbreviation)` → zwei Zeichen nach dem ersten «-» | WR-M62 |
| `WmsReportRules.Turnover(decimal stock, decimal issued)` → `decimal?` | WR-M91 |
| `PalletCount.Of` von Teil 1 (`WK` 4.11; Paare mit Menge > 0) und `WmsReportRules.OccupiedBins(...)` → Anzahl Fächer mit Menge > 0 | WR-M83, WR-M85 |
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
6. «Drucken ▾»: «Artikelinfoblatt» (Dialog Gruppe, Artikel, mit Seriennummer), «Seriennummer-Etiketten», «Artikelnummer-
   Etiketten» (markierte Artikel der Liste oder alle des Filters, Anzahl je Artikel).

### 5.3 Gruppe, Kategorie, Hersteller

Lagerkunde wählen → Liste; Formular über der Liste; Neu, Speichern, Löschen (unbenutzt). Bei Wechsel des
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

### 5.6 Auftrag: Möbel, Seriennummern, Lieferschein WMS

1. Der Rahmen des Auftrags fragt beim Öffnen einmal den WMS-Teil des Auftrags ab (Teil 1); ohne WMS-Teil erscheinen
   weder «Möbel» noch «Lieferschein WMS».
2. «Möbel»: Positionen der Etappe laden; «Neu» öffnet die Artikelauswahl (Kundenartikel des Lagerkunden); Menge,
   Preis, Raum, Auftragstyp in der Zeile ändern → Befehl von Teil 1 je Zeile mit Versionsmarke; Löschen mit Rückfrage
   (nur ohne Liefermenge, Teil 1).
3. Zeile wählen → rechte Spalte zeigt ihre Seriennummern (WR-M45).
4. «Lieferschein WMS» (Werkzeugleiste): Dialog mit Etappe (Vorgabe die gewählte), «an der Etappe ablegen» (Vorgabe
   aus 3.4) → `POST …/print/delivery-notes` → PDF öffnet sich; Hinweis, wenn nicht abgelegt (WR-M57).

### 5.7 Lager: Menü «WMS»

| Eintrag | Ablauf |
|---|---|
| WMS-Angaben… | Dialog zum gewählten Knoten (Lager, Geschoss, Regal: Kürzel; Regal zusätzlich Paletten je Block; Fach: Kürzel, Länge, Breite, Höhe) → Befehl von Teil 1 mit Versionsmarke des Orts → Baum neu laden |
| Fächer generieren… | nur auf einem Regal: Dialog mit Vorgaben (WR-M72) → Vorschau (Abfrage) → Rückfrage → Befehl → Baum neu laden |
| Fächer im Regal löschen… | nur auf einem Regal: Abfrage «n leer, m mit Inhalt» → Rückfrage → Befehl → Baum neu laden |
| Lagerplatz-Etiketten | gewählter Knoten (oder Ortsauswahl) → PDF (WR-M62); Hinweisliste der Fächer ohne Platzcode |
| Lagerauftrag abschliessen… | Dialog mit Etappenliste (Suche nach Auftrag, Dossier, Kunde, Datum; Quelle wie «aus Auftrag übernehmen», `LE` 8.4 `ListIssueTasks`) → Rückfrage mit Anzahl → Befehl von Teil 1; derselbe Knopf «Auftrag schliessen» steht im Dialog «aus Auftrag übernehmen» von LB (Einsatzstelle) |

### 5.8 Lager-Auswertungen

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
| Lagerorte (WMS-Spalten) | `SetWmsLocationAttributes(Guid LocationId, uint Version, string? Abbreviation, decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, int? PalletSlotsPerBlock)`; `PreviewWmsBinGeneration(…)`, `GenerateWmsBins(Guid RackId, int BinFrom, int BinTo, int LevelFrom, int LevelTo, int LevelStep, decimal LengthCm, decimal WidthCm, decimal HeightCm)`; `PreviewWmsBinDeletion(Guid RackId)`, `DeleteWmsBinsInRack(Guid RackId)`; Kennzeichen «WMS-Lager» im Lesemodell des Baums | Befehl, Abfrage | OA; OD (Platzcode) |
| Lagerauftrag abschliessen | `CloseWmsOrderTask(Guid TaskId) : ICommand<int>` (Anzahl abgeschlossener Positionen) und `PreviewWmsOrderTaskClose(Guid TaskId) : IQuery<int>` | Befehl, Abfrage | OA |
| Historie | Leser `IWmsStockHistoryReader` (Totale je Lagerkunde und Tag) | Leser | OL (L04-Vergleich, `xslager-desk-check`) |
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
| `IWmsStockHistoryReader` | `WK` 6.6 `IWmsStockHistoryReader.ListTotalsAsync` |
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
| `IStockRepository`, `IStockJournalReader` | `LE` 8.3 | Bestand und Bewegungen (L05, L06, L11, L14) |

### 6.4 Was Teil 2 anbietet

| Name und Signatur (8.3, 8.4) | Recht | Route `api/v1/warehouse/wms/…` | Abnehmer |
|---|---|---|---|
| `PrintWmsDeliveryNote(Guid OrderId, Guid TaskId, bool StoreAtTask) : ICommand<WmsDeliveryNoteResult>` | `order.orders.view` | `POST print/delivery-notes` (PDF, Kopfzeilen `X-Helios-Warnings`, `X-Helios-Page-Count`, `X-Helios-Document-Id`) | Auftrag (OA) |
| `WmsDeliveryNoteFactory.Build(WmsDeliveryNoteSource, WmsDeliveryNoteVariant, WarehousePrintLayout?, DateOnly)` | – (modulintern) | – | Teil 4 (Bestätigungs-PDF, Varianten 2–4) |
| `PrintWmsSerialLabels(IReadOnlyList<Guid> SerialNumberIds, bool MarkPrinted) : ICommand<WmsPrintPdf>` | `warehouse.wms.items.view` (+ `.edit` für `MarkPrinted`) | `POST print/serial-labels` | Kundenartikel (OM) |
| `PrintWmsItemLabels(IReadOnlyList<Guid> ItemIds, int Copies) : IQuery<WmsPrintPdf>` | `warehouse.wms.items.view` | `POST print/item-labels` | OM |
| `PrintWmsItemInfoSheets(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers) : IQuery<WmsPrintPdf>` | `warehouse.wms.items.view` | `POST print/item-info-sheets` | OM |
| `PrintWmsBinLabels(Guid LocationId) : IQuery<WmsPrintPdf>` | `warehouse.stock.view` | `POST print/bin-labels` | Lager (OA) |
| `ListWmsReports : IQuery<IReadOnlyList<WmsReportDefinitionDto>>` | `warehouse.wms.reports.view` | `GET reports` | OW |
| `GetWmsReport(WmsReportKind Kind, WmsReportFilter Filter, int Page, int PageSize) : IQuery<WmsReportPageDto>` | `warehouse.wms.reports.view` | `POST reports/{kind}/page` | OW |
| `ExportWmsReport(WmsReportKind Kind, WmsReportFilter Filter) : IQuery<WmsReportFile>` | `warehouse.wms.reports.view` | `POST reports/{kind}/excel` (`application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`) | OW |
| `GetWmsDeskCapabilities : IQuery<WmsDeskCapabilitiesDto(bool OrderFacts, bool PaperSource, bool DocumentArchive)>` | Anmeldung | `GET desk/capabilities` | Oberfläche (`V` M-7) |
| `IWmsOrderConfirmationDocument.RenderAsync(Guid OrderId, Guid TaskId, WmsConfirmationKind Kind, string Language) : Task<Result<WmsPdf>>` (Datei `W/Application/Wms/Printing/WmsOrderConfirmationDocument.cs`; Abgleich 26.11.2026 mit Portal B-10: `WmsConfirmationKind` Order = Variante 2, Reservation = 3, Change = 4; baut aus P-WD1, `IWmsDeliveryNoteData` und `WmsDeliveryNoteFactory`, speichert nicht) | – (modulintern) | – | Teil 4 (WP4) |

Muster der PDF-Antwort: `H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Api/InvoicePrintController.cs`
(Kopfzeile «X-Helios-Warnings»). Routen der Masken liefert Teil 1.

### 6.5 Einsatzstellen in gebauten Oberflächen (setzt der Koordinator nach W5 ein)

| Maske | Datei | Einsatz | Signatur |
|---|---|---|---|
| Auftrag | `EXT` (benannte Änderung OA: neuer Platz) | `positionTabs: PositionTabExtension[]` – Unterreiter von «Details/Adressen», nach «Dienstleistung» angezeigt | `export interface PositionTabExtension { key: string; title: string; appliesTo: (orderId: string) => boolean \| Promise<boolean>; component: (props: TaskTabProps) => JSX.Element }` |
| Auftrag | `PG` (benannte Änderung OA) | rendert die Einträge aus `positionTabs` als `TabButton` nach «Dienstleistung»; (Ausblenden von Positionen entfällt: Teil 1 führt Kundenartikel als eigene Zeilen, `WK` E-2) | – |
| Auftrag | `EXT` (Zeile des Koordinators) | `positionTabs.push(...wmsPositionTabs)`; `orderActions.push(...wmsOrderActions)` (Schlüssel `wmsDeliveryNote`, nach `papers`) | 8.6 |
| Lager | `WEB/warehouse/structure/WarehousePage.tsx` (Datei von LS, `GP` 1.2) | `{/* Gesamtplan: WmsWarehouseMenu (WMS Teil 2) */}` in der Werkzeugleiste nach «Drucken» | `WmsWarehouseMenu({ selectedNode, onChanged })` |
| Lager | Dialog «aus Auftrag übernehmen» in `WEB/warehouse/bookings/` (Datei von LB) | `{/* Gesamtplan: WmsCloseTaskButton (WMS Teil 2) */}` in der Knopfleiste des Dialogs (Original `WCTX/Warehouse:735`) | `WmsCloseTaskButton({ taskId, onClosed })` |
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
| 4 | Teil 1 (W4) | die WMS-Befehle in der Reihenfolge von `wms-kern-entwurf.md` Abschnitt 7 (Namen dort): Lagerkunden mit Sparten → Gruppen, Kategorien, Hersteller → Kundenartikel und Bilder → WMS-Lagerorte mit Kürzeln, Massen, Paletten → Bestände und Lagerjournal → Seriennummern und Journal (beider Datenbanken) → WMS-Teil der Aufträge mit Kundenartikel-Positionen → Preismodell → Historie (Totale) | alle Masken, Druck und Listen |
| 5 | Teil 2 (W5) | `xslager-desk-check` (Prüflauf, 7.3), `xslager-desk-rights` (Bericht, 7.4) | Abnahme der Listen; Vergabe der Rechte |

### 7.3 Prüflauf `xslager-desk-check` (Paket OL)

Liest **keine eigenen Exporte**, sondern die WMS-Exporte von Teil 1 im angegebenen Ordner (Seriennummern mit
Zustand, Artikel, Fach und Lagerkunde; Bestände des WMS; Historie-Totale und -Läufe) und rechnet je Lagerkunde die
Werte nach der alten und nach der neuen Zählweise gegen das, was die Listen in Helios liefern:

| Prüfung | alt (aus den Exporten) | neu (Helios) | Erwartung |
|---|---|---|---|
| Seriennummern je Zustand | Zählung je `intStatus` | L14 gruppiert | gleich |
| Paletten heute (L03) | Paare Artikel × Fach, Zustand 1 (`…GetPalettePerCustomer.sql:71-92`) und Fächer mit Zustand 1 oder 2 | WR-M83 | Unterschied wird gezeigt, nicht als Fehler |
| Bestand je Kundenartikel | Summe der WMS-Bestände | `stock_balances` | gleich |
| letzter Historien-Tag (L04) | `decTotalPalette`, `decTotalQty` des letzten Laufs | WR-M84 am selben Tag | Unterschied wird gezeigt |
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
`WmsItemGroup`, `ItemCategory` → `WmsItemCategory`, `ItemPriceModel`, `OrderAdd`, `Warehouse` → Zusatzrechte,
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
| Historie Totale / Detail | 11'268 / 2'522'570 | nur Totale für den Vergleich (WR-M84) |
| Rechte / Rollen / Benutzerzuordnungen | 345 / 8 / 182 | Bericht 7.4 |

### 7.6 Nicht übernommen und Hinweise an Teil 1

- Nicht übernommen: `xst_tmpSerialNo` (0), die Berichtsvorlagen `.lst`/`.lbl` (Layouts entstehen neu als
  `PrintDocument`), die Excel-Mappen selbst (sie enthalten keine Daten, nur Verbindungen), die Druckwarteschlange
  (`GL` 3.3).
- **Hinweis an Teil 1:** Das Exportskript schreibt jede Datei nach dem zweiten Teil des Dateinamens in denselben
  Ordner (`scripts/20_export_masterdata.py:84-99`). WMS-Exporte mit Tabellennamen wie `tblItem` oder `tblOrder`
  überschrieben die ERP-Exporte (wie `GP` G-W05); die WMS-Abfragen brauchen eigene Namen (z. B. `….wmsItem.sql`) oder
  einen eigenen Ausgabeordner. – Erledigt: alle WMS-Exporte heissen `<befehl>.WMS_<Name>.sql` (`WK` 7.2, `GL` 7.4).
- **Hinweis an Teil 1:** Die Listen L04 bis L06 und L11 rechnen aus Bewegungen und Seriennummern-Journal; die
  Historien-Detailzeilen (`GL` F-9) braucht Teil 2 nicht.

---

## 8. Baupakete

### 8.0 Abgleich (verbindlich)

- **Wellen.** OX in **W4** (gleichzeitig mit Teil 1, verzahnt nach `GL` 7; nur Shared-Ordner, keine Überschneidung mit
  KO, LN, PL, PO). OD, OL, OM, OA, OW in **W5** (`GL` 7), nach dem Zusammenführen von Teil 1. Gebaut und benutzt werden aus W1–W4: LK (modulweite Ports,
  Baum, Sichtbereich), LS (`WarehousePage.tsx`, `SearchLocationOptions`), LB (Dialog «aus Auftrag übernehmen»), LD
  (Muster der Drucklisten). Innerhalb von W5 programmieren die Pakete gegen die Signaturen der anderen (OA und OW gegen
  OD/OL, OL gegen die Auftragsabfragen von OD; `_auftrag-bau.md` Regel 1).
- **Ordner.** Teil 2 benutzt im Bereich `Wms` nur `Printing/` und `Reports/` (Teil 1 nach `GL` 4.1: `Clients`,
  `Items`, `Serials`, `Orders`, `Bookings`, `Pricing`, `History`, `Migration`; Teil 3 `Devices`; Teil 4 `Portal`;
  Teil 5 `Tracking`) und in der Oberfläche `WEB/warehouse/wms/{clients,items,catalog,pricing,shared,orders,structure,reports}/`
  (Teil 3 `scanner/`). In der Übernahme die Dateien `IMP/XsLagerDesk*.cs` und `IMP/exports/xslager-desk-*.sql` (Teil 1
  benutzt nach Annahme `IMP/Wms*.cs` und `IMP/exports/wms-*.sql`). Im Auftrag `O/Application/Integration/WmsPrint/**`
  (Teil 1 benutzt nach Annahme `…/Integration/Wms/**`). Wählt Teil 1 andere Ordner, passt der Koordinator die
  Zuordnung an, bevor W5 beginnt. Abgleich 26.11.2026: Teil 1 benutzt `Common`, `Clients`, `Items`, `Pricing`,
  `Locations`, `Serials`, `History`, `Bookings`, `Orders`, `IMP/Wms*.cs` (ohne die Dateien der Teile 3 und 5) und
  `O/Application/Integration/Wms/**` (`WK` 8.1); keine Überschneidung.
- **Keine Migration**, keine Tabelle, keine Spalte. Kein Paket ändert eine Datei von Teil 1, `LE`, `ME`, `KE` oder `MS`
  ausser den benannten Änderungen in 8.1.
- **Teil 4** benutzt `IWmsOrderConfirmationDocument` (OD, 6.4) für seine Bestätigungs-PDF (gleiche Welle, gegen die Signatur).

### 8.1 Übersicht

| Paket | Aufgabe | Ordner und Dateien (nur diese) | Voraussetzung | Tests |
|---|---|---|---|---|
| **OX** Zulieferung Shared (W4) | Bausteine `PrintBarcode` (Code 128, QR) und `PrintPicture`; Excel-Schreiber `ISpreadsheetWriter` | neu `SH/Printing/PrintCodes.cs`, `SH/Spreadsheets/**`, `SP/Barcodes/**`, `SP/Spreadsheets/**`; benannt `SP/PrintDocumentBuilder.cs` (zwei Fälle im Baustein-Wechsel, `:586-601`), `SP/PrintDocumentChecker.cs` (zwei Prüfungen, `:78-105`) | – | `TSP/Barcodes/**`, `TSP/Spreadsheets/**`, `TSP/Pictures/**` |
| **OD** Druck WMS (W5) | Lieferschein WMS (mit Ablage über Teil 1), Seriennummer-, Artikelnummer-, Lagerplatz-Etiketten, Infoblatt; Port P-WD1 (P-WD2 entfällt); Abfrage `GetWmsTaskPaperFacts` im Auftrag; `IWmsOrderConfirmationDocument` für Teil 4; Einstellungen; Fähigkeiten | `W/Application/Wms/Printing/**`, `W/Api/Wms/Printing/**`, `I/Warehouse/Wms/Printing/**`, `O/Application/Integration/WmsPrint/**` | OX, Teil 1, LK | `TW/Wms/Printing/**`, `TI/Warehouse/Wms/Printing/**`, `TO/Integration/WmsPrint/**` |
| **OL** Listen (W5) | 16 Auswertungen, Blättern, Excel-Export; Prüflauf `xslager-desk-check` (P-WL1 entfällt) | `W/Application/Wms/Reports/**`, `W/Infrastructure/Wms/Reports/**`, `W/Api/Wms/Reports/**`, `IMP/XsLagerDeskCheck*.cs` | OX, Teil 1 (Verträge `WK` 6.6), LK | `TW/Wms/Reports/**`; Prüflauf mit `--dry-run` |
| **OM** Masken Stammdaten (W5) | Lagerkunde, Kundenartikel, Gruppe, Kategorie, Hersteller, Artikel-Preismodell; gemeinsame Bausteine | `WEB/warehouse/wms/clients/**`, `WEB/warehouse/wms/items/**`, `WEB/warehouse/wms/catalog/**`, `WEB/warehouse/wms/pricing/**`, `WEB/warehouse/wms/shared/**` | Routen Teil 1; Druckrouten OD (Signatur) | `npx --no-install tsc --noEmit` |
| **OA** Auftrag und Lager (W5) | Schnellerfassung; Unterreiter «Möbel», Seriennummern der Position, Lieferschein WMS; Menü «WMS» und «Auftrag schliessen» im Lager | `WEB/warehouse/wms/orders/**`, `WEB/warehouse/wms/structure/**`; benannt `EXT` (neuer Platz `positionTabs`), `PG` (Anzeige der Einträge) | Routen Teil 1; OD; OM (`shared/`, Signatur) | Typprüfung |
| **OW** Auswertungen, Menü, Rechte (W5) | Maske «Lager-Auswertungen»; Zeilen für Menü, Masken-Katalog, Rechte und `screens.tsx` aller Pakete; Bericht `xslager-desk-rights` mit Exporten | `WEB/warehouse/wms/reports/**`, `IMP/XsLagerDeskRights*.cs`, `IMP/exports/xslager-desk-rights.*.sql` | OL (Signatur) | Typprüfung; Bericht mit `--dry-run` |

Bei weniger Agenten: 5 → OX · OD · OL · OM · OA+OW; 4 → OX+OD · OL+OW · OM · OA; 3 → OX+OD+OL · OM · OA+OW.

**Erster nutzbarer Stand:** Teil 1 + OM (Lagerkunde, Kundenartikel, Ordnungsbegriffe, Preismodell) mit den Altdaten.
**Zweiter Stand:** + OD + OA (Auftrag, Lager, Druck). **Dritter Stand:** + OL + OW (Listen, Rechte-Bericht). Vor dem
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
public sealed record PrintWmsItemLabels(IReadOnlyList<Guid> ItemIds, int Copies) : IQuery<WmsPrintPdf>;               // Copies 1–99
public sealed record PrintWmsBinLabels(Guid LocationId) : IQuery<WmsPrintPdf>;                                      // Ort und darunter
public sealed record PrintWmsItemInfoSheets(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers) : IQuery<WmsPrintPdf>;
public sealed record WmsSerialLabel(string SerialNumber, string ItemNumber, string ItemName, string ClientAbbreviation);
public sealed record WmsItemLabel(string ItemNumber, string ItemName, string Color, string Material);
public sealed record WmsBinLabel(string BinCode, string? Level);
public sealed record WmsInfoSheet(string ItemNumber, string ClientName, string ItemName, decimal? LengthCm, decimal? WidthCm,
    decimal? HeightCm, string Color, string Material, PrintImage? Picture);
public static class WmsLabelFactory   // rein, getestet: ein Etikett je Seite, Format aus WmsDeskSettings, ohne Briefkopf
{
    public static PrintDocument SerialLabels(IReadOnlyList<WmsSerialLabel> labels, WmsLabelSize size);   // WR-M60
    public static PrintDocument ItemLabels(IReadOnlyList<WmsItemLabel> labels, int copies, WmsLabelSize size);   // WR-M61
    public static PrintDocument BinLabels(IReadOnlyList<WmsBinLabel> labels, WmsLabelSize size, PrintImage arrowUp, PrintImage arrowDown);   // WR-M62; Pfeile als eingebettete PNG von OD
    public static PrintDocument InfoSheets(IReadOnlyList<WmsInfoSheet> sheets, WarehousePrintLayout? layout);   // WR-M63
}
public sealed record WmsLabelSize(double WidthMm, double HeightMm);
public sealed record WmsDeskSettings(WmsLabelSize SerialLabel, WmsLabelSize ItemLabel, WmsLabelSize BinLabel, int MaxLabelsPerPrint,
    int MaxExportRows, int ReportPageSize, bool StoreDeliveryNoteByDefault);   // Helios:Warehouse:Wms:Desk (3.4)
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
//   POST print/delivery-notes · POST print/serial-labels · POST print/item-labels · POST print/item-info-sheets · POST print/bin-labels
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
| `catalog/WmsItemGroupPage.tsx`, `WmsItemCategoryPage.tsx`, `WmsManufacturerPage.tsx`, `catalogApi.ts` | `export function WmsItemGroupPage(props: ScreenProps)` usw.; 2.4, 4.3 |
| `pricing/ItemPriceModelPage.tsx`, `priceModelApi.ts`, `PriceGrid.tsx`, `StepAssignmentGrid.tsx`, `StepTotalsGrid.tsx`, `DistanceDialog.tsx`, `NameDialog.tsx` | `export function ItemPriceModelPage(props: ScreenProps)`; Raster als Tabellen ohne neue Abhängigkeit (Kopf zweizeilig Kategorie/Distanz) |
| `shared/ClientFilter.tsx` | `export function ClientFilter(props: { value: string \| null; onChange: (id: string \| null) => void; allowAll?: boolean; label?: string }): JSX.Element` |
| `shared/WmsItemPicker.tsx` | `export function WmsItemPicker(props: { clientId: string; open: boolean; activeOnly?: boolean; onPick: (item: WmsItemOption) => void; onClose: () => void }): JSX.Element`; `export interface WmsItemOption { id: string; number: string; name: string; hasSerialNumbers: boolean }` |
| `shared/wmsPrintApi.ts` | `printDeliveryNote(orderId, taskId, storeAtTask)`, `printSerialLabels(ids, markPrinted)`, `printItemLabels(ids, copies)`, `printInfoSheets(filter)`, `printBinLabels(locationId)`, `getDeskCapabilities()` – je `Promise<{ blob: Blob; fileName: string; warnings: string[]; documentId: string \| null }>` (Routen 6.4) |
| `shared/wmsFormat.ts`, `shared/useLastClient.ts` | Zustandstexte (WR-M17), Auftragstypen (Liste 1087); zuletzt gewählter Lagerkunde je Maske im `localStorage` |

### 8.6 Signaturen OA (Oberfläche Auftrag und Lager)

| Datei | Inhalt |
|---|---|
| `orders/OrderAddPage.tsx`, `orders/orderAddApi.ts` | `export function OrderAddPage(props: ScreenProps)`; 2.6, 4.5; Sprung `props.openScreen('Project', { recordId })` |
| `orders/FurnitureTab.tsx` | `export function FurnitureTab(props: TaskTabProps): JSX.Element` (`EXT` `TaskTabProps`); 2.7, 4.6 |
| `orders/LineSerialsPanel.tsx`, `orders/wmsOrderApi.ts` | Seriennummern der Position (WR-M45); WMS-Teil des Auftrags (Teil 1) mit Zwischenspeicher je Auftrag |
| `orders/WmsDeliveryNoteAction.tsx` | `export function WmsDeliveryNoteAction(props: OrderActionProps): JSX.Element` (`EXT` `OrderActionProps`); 5.6 Schritt 4 |
| `orders/registration.ts` | `export const wmsPositionTabs: PositionTabExtension[]` (Schlüssel `wmsFurniture`, Titel «Möbel», `appliesTo` über den WMS-Teil); `export const wmsOrderActions: OrderActionExtension[]` (Schlüssel `wmsDeliveryNote`) |
| `structure/WmsWarehouseMenu.tsx` | `export function WmsWarehouseMenu(props: { selectedNode: WarehouseNodeRef \| null; onChanged: () => void }): JSX.Element` (`WarehouseNodeRef` aus `WEB/warehouse/structure/warehouseTypes.ts`, `LE` 8.5) |
| `structure/WmsLocationDialog.tsx`, `GenerateBinsDialog.tsx`, `DeleteBinsDialog.tsx`, `CloseTaskDialog.tsx`, `wmsStructureApi.ts` | 5.7, 4.8 |
| `structure/WmsCloseTaskButton.tsx` | `export function WmsCloseTaskButton(props: { taskId: string \| null; onClosed: () => void }): JSX.Element` |
| benannt `EXT` | neuer Typ `PositionTabExtension` (6.5), `export const positionTabs: PositionTabExtension[] = []`, Schlüssel in `extensionSlots` nicht nötig |
| benannt `PG` | nach dem Reiter «Dienstleistung» (`PG:373-379`) die Einträge aus `positionTabs`, deren `appliesTo` wahr ist, als `TabButton`; Inhalt `component(props)` mit den `TaskTabProps` des Rahmens; (das Ausblenden von Kundenartikeln in «Verkauf» entfällt: `WK` E-2, eigene Zeilen) |

### 8.7 Signaturen OW (Auswertungen, Menü, Rechte)

| Datei | Inhalt |
|---|---|
| `reports/WmsReportsPage.tsx` | `export function WmsReportsPage(props: ScreenProps)`; 2.12, 5.8 |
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
| `MJ` (über `scripts/18_export_menu_catalog.py` oder von Hand) | acht Masken nach 3.5 (Schlüssel, Titel, Kennung) und die Menüeinträge an den Plätzen aus 3.5 | OW |
| `MC` `PermissionPrefixes` | `["WmsClient"] = "warehouse.wms.clients", ["WmsItem"] = "warehouse.wms.items", ["WmsItemGroup"] = "warehouse.wms.itemgroups", ["WmsItemCategory"] = "warehouse.wms.itemcategories", ["WmsManufacturer"] = "warehouse.wms.manufacturers", ["ItemPriceModel"] = "warehouse.wms.pricemodels", ["OrderAdd"] = "warehouse.wms.quickorders", ["WmsReports"] = "warehouse.wms.reports",` | OW |
| `MC` `ExtraPermissions` | `["Warehouse"] = [(".wmsbins", rights => rights.MayEdit), (".wmsbinsdelete", rights => rights.MayDelete), (".wmsclosetask", rights => rights.MayEdit)],` (ergänzt einen allfälligen Eintrag von `LE`) | OW |
| `web/src/app/screens.tsx` | `['WmsClient', { component: WmsClientPage }]`, `['WmsItem', { component: WmsItemPage }]`, `['WmsItemGroup', { component: WmsItemGroupPage }]`, `['WmsItemCategory', { component: WmsItemCategoryPage }]`, `['WmsManufacturer', { component: WmsManufacturerPage }]`, `['ItemPriceModel', { component: ItemPriceModelPage }]`, `['OrderAdd', { component: OrderAddPage }]`, `['WmsReports', { component: WmsReportsPage }]` | OM (5) · OA (1) · OW (1); gesammelt von OW |
| `EXT` | `positionTabs.push(...wmsPositionTabs)` · `orderActions.push(...wmsOrderActions)` | OA |
| `WEB/warehouse/structure/WarehousePage.tsx` | Einsatzstelle `<WmsWarehouseMenu selectedNode={…} onChanged={…} />` | OA |
| Dialog «aus Auftrag übernehmen» (Datei von LB in `WEB/warehouse/bookings/`) | Einsatzstelle `<WmsCloseTaskButton taskId={…} onClosed={…} />` | OA |
| `IMP/Program.cs` | `[XsLagerDeskCheck.Command] = ("xslager-desk-check-report.json", XsLagerDeskCheck.RunAsync),` · `[XsLagerDeskRights.Command] = ("xslager-desk-rights-report.json", XsLagerDeskRights.RunAsync),` und die Befehle in der Hilfe | OL · OW |
| Projektdateien, Migrationen | keine (prüfen: `…Warehouse.Application` verweist auf `Helios.Shared.Application`; sonst Zeile im Bericht) | – |

### 8.9 Tests je Paket

| Paket | Tests |
|---|---|
| OX | Code 128 gegen bekannte Muster (Prüfziffer, Start/Stopp), QR lesbar (Matrix nicht leer, Version passend), Prüfungen des Checkers; `.xlsx`: Datei öffnet als Zip, `[Content_Types].xml`, Blattname, Zellarten, 100'000 Zeilen unter 5 s |
| OD | `WmsPrintRules` (alle Fälle 4.12); `WmsDeliveryNoteFactory` mit Musterquelle (Reihenfolge der Blöcke, Titel je Variante, Zeilenfilter, leere Menge, «LN», «schnellstmöglich», Kopf/Fuss); Etiketten (eine Seite je Etikett, Format, Hinweisliste ohne Platzcode, Grenze 2'000); Handler mit Ersatz-Umsetzungen (Ablage nicht verfügbar → `Stored = false`); Adapter nach `TI/Example/UserNameLookupAdapterTests.cs`; Auftragsabfragen in `TO/Integration/WmsPrint/` |
| OL | `WmsReportRules`; je Liste ein Test mit kleinen Daten (Zählweisen 4.9, Zubehör, Zustände, Stichtag, Teil-Lieferung, gelöschter Auftrag); Excel-Export (Spaltenköpfe, Zahlen als Zahl); Grenze `MaxExportRows` |
| OM, OA, OW | `npx --no-install tsc --noEmit` im Ordner `web/`; Breiten im Kopf nach 2.12 nachgerechnet |

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-WM-01 | Lagerkunde | Token-Feld und Knopf «Erstellen» | Zugangsdaten gehören nicht in eine Maske; das Portal-Konto legt Teil 4 an (WR-M09) | vorgesehen |
| W-WM-02 | Kundenartikel | «PNG zu Jpg» | Wartungshilfe mit festem Lagerkunden 10 (FW-03); Teil 1 prüft Bilder beim Hochladen | vorgesehen |
| W-WM-03 | Kundenartikel | Gruppe «Seriennummer hinzufügen» | unsichtbar, Prozedur fehlt (FW-04); Seriennummern entstehen am Scanner | vorgesehen |
| W-WM-04 | alle Masken | unsichtbare Felder: Vorlagen- und Speicherverzeichnis, Schacht (Lagerkunde); überschreibbar, Lieferant, Modell, Mitarbeiter Funktion, Fahrzeugtyp, Lagerbox, «drucken auf Materialschein (leer)» (Kundenartikel); Rabatt («Möbel») | im Original nicht sichtbar (`WCTX/CompanyDepartment:240-245`, `:256-257`; `WCTX/Item:529-543`, `:634-635`; `WCTX/Order:1900`) | vorgesehen |
| W-WM-05 | Kundenartikel, Reiter «Liste» | Spalten «1. Buchungskonto», «Mitarbeiter Funktion», «Fahrzeugtyp», «überschreibbar», «drucken auf Materialschein (leer)» | ERP-Angaben ohne Bedeutung für Kundenartikel, die nie fakturiert werden (`GL` 3.2 Folge 2) | Kandidat |
| W-WM-06 | Lieferschein WMS | leerer Schein (`@IsDelivery = 2`, Lagerkunde 4 fest) | kein Aufrufer im Client (`BLW/clsOrder.cs:1800` ruft mit 0); FW-15 | Kandidat |
| W-WM-07 | Auftrag | Transfer eines WMS-Auftrags (`SaveWMSTransferOrder`) | Prozedur in keiner Datenbank, keine Maske (`A25` 5.7) | vorgesehen |
| W-WM-08 | Dossier | WMS-Druckliste «Transferliste», «offene Akonto» | Listen des ERP-Dossiers; im WMS ohne Rechnungen (`GL` 2.1) | vorgesehen |
| W-WM-09 | Druck | Druckdialog mit Druckerwahl, Entwurfsmodus der Vorlagen, Druckwarteschlange | Helios erzeugt PDF (`H/docs/druck/druckgrundlage.md:171`) | vorgesehen |
| W-WM-10 | Listen | Excel-Mappen mit Datenbankverbindung | ersetzt durch Listen mit Excel-Export (`GL` F-12) | vorgesehen |
| W-WM-11 | alle Masken | Knöpfe Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen | übernimmt der Browser | vorgesehen |
| W-WM-12 | Lagerkunde | Liste «Standort» (`tblCompanyDepartmentLocation`, 0 Zeilen) | Tabelle des ERP-Schemas für die Disposition, im WMS leer; kein Datensatz in Teil 1 (`WK` W-WK-12; Abgleich 26.11.2026) | vorgesehen |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-WM-01 | Menü, Masken | «Mandant», «Artikel», «Artikelgruppe», «Artikelkategorie» mit den Kennungen der ERP-Masken | «Lagerkunde», «Kundenartikel», «Kundenartikel-Gruppe», «Kundenartikel-Kategorie» mit eigenen Schlüsseln und neuen Kennungen (`MC:109`); «Hersteller» und «Lager-Auswertungen» als neue Masken | vorgesehen |
| A-WM-02 | Lagerkunde | Kennzeichen in `intPriceID`, Bestätigungs-E-Mail in `strOtherPagesTray`, Ort als «Auftragsgruppe» (FW-09) | eigene Felder; Beschriftung «Standort (Ort)» mit Hinweis auf den Scanner | vorgesehen |
| A-WM-03 | Gruppe, Kategorie, Hersteller | Filter ohne Wirkung; Hersteller aller Lagerkunden (FW-07, FW-08) | je Lagerkunde | vorgesehen |
| A-WM-04 | Schnellerfassung | zwei Blöcke für zwei Datenbanken, WMS-Dossier und -Checkliste, zwei Speicherungen ohne Transaktion, feste Benutzer (FW-11) | ein Block «Auftrag» und ein Block «Lager» (Lagerkunde, Sparte); eine Speicherung; angemeldeter Benutzer | vorgesehen |
| A-WM-05 | Kundenartikel, Seriennummern | Löschen in der Tabelle möglich; Suche exakt über alle Lagerkunden (FW-05, FW-06) | nur lesen; Suche mit Anfang im Sichtbereich | vorgesehen |
| A-WM-06 | Auftrag | keine Seriennummern in der Maske | Seriennummern je Position (neu, WR-M45) | vorgesehen |
| A-WM-07 | Lager | «Auftrag schliessen» ohne Rückfrage, auch beim Speichern einer Auslagerung (FW-12) | nur auf Knopf, mit Rückfrage und Anzahl | vorgesehen; bei der Abnahme zu bestätigen (F-WM-4) |
| A-WM-08 | Infoblatt | PDF417 der Artikelnummer; Filter ohne «alle» (FW-23) | QR-Code (den liest der Scanner als Artikelnummer, `A27` 6.1); «alle / ja / nein» | vorgesehen |
| A-WM-09 | Lagerplatz-Etikette | Vorlage mit Code 128 aus einer Prozedur, die es im ERP nicht gibt (`LE` F-L27) | WMS-Etikette dieses Entwurfs für Fächer mit Platzcode; die Etikette von LD (`WarehouseListKind.BinLabels`) bleibt für die übrigen | vorgesehen |
| A-WM-10 | Seriennummer-Etikett | druckt eine Hilfstabelle, setzt kein Druckkennzeichen (FW-01) | gewählte Seriennummern; Druckkennzeichen | vorgesehen |
| A-WM-11 | Artikelnummer-Etikett | nicht wählbar, Lagerkunde 8 fest (FW-02) | wählbar für markierte Artikel | vorgesehen |
| A-WM-12 | Lager | Kürzel, Masse, Paletten nicht pflegbar; Generator und Löschen nur per SQL, Löschen hart (FW-13, FW-14) | Menü «WMS» mit Dialogen; Löschen nur leerer Fächer, weich | vorgesehen |
| A-WM-13 | Listen | Zählweisen nach 4.9 (FW-16 bis FW-22), feste Lagerkunden, Schreibfehler in Spaltenköpfen | berichtigt; Mengenartikel nach F-WM-2; Historien-Detail nicht nötig | vorgesehen |
| A-WM-14 | Lieferschein WMS | Ablage im ERP an der Referenz-Etappe mit Benutzer 1 und Firma 1; Dateiname ohne Etappe | Ablage an der Etappe in Helios mit dem angemeldeten Benutzer; «Lieferschein-‹Nr›-M‹Etappe›.pdf» | vorgesehen |
| A-WM-15 | Druck | List & Label mit Vorlagen je Lagerkunde-Logo im Formular | `PrintDocument` mit Drucklayout des betreuenden Bereichs und Texten des Lagerkunden (WR-M56) | vorgesehen |
| A-WM-16 | Auswahl Lagerkunde | Vorgabe `%COMPANYDEPARTMENT%` des Benutzers (`tblUserCompany`) | zuletzt gewählter Lagerkunde je Benutzer im Browser (Annahme) | vorgesehen |

---

## 10. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; je mit vorläufiger Annahme, nach Wichtigkeit. F-WM-1 ergänzt `GL` F-4,
F-WM-2 bis F-WM-3 ergänzen `GL` F-8 und F-12.

| Nr. | Frage | Warum | Vorläufige Annahme |
|---|---|---|---|
| F-WM-1 | **Etiketten.** Auf welchen Druckern und in welchem Format werden Seriennummer- und Artikelnummer-Etiketten gedruckt (Rollen- oder Bogenetiketten, Grösse)? Die Vorlagen `ArtikelSerienNr.lbl` und `ArtikelNr.lbl` liegen nicht vor, und das Seriennummer-Etikett des Programms druckt heute nur von Hand vorbereitete Nummern. Genügt ein PDF, das am Etikettendrucker ausgegeben wird? | Format und Ausgabeweg der Etiketten (`H/docs/druck/druckgrundlage.md:171`) | PDF, ein Etikett je Seite, 100 × 50 mm, QR-Code; Lagerplatz 200 × 65 mm mit Code 128 wie heute; Formate als Einstellung |
| F-WM-2 | **Mengenartikel in den Auswertungen.** Die Mappen «Artikel-Einlagerungen», «-Auslagerungen», «-Entsorgung», «Artikel-Anzahl» und «Lagerumschlag» zählen heute nur Artikel mit Seriennummer. Sollen Artikel ohne Seriennummer (Mengen) mitgezählt werden? | Listen werden sonst unvollständig, Abrechnung nach Mengen fehlt (FW-18) | Ja, mit Spalte «davon Seriennummern» |
| F-WM-3 | **Abrechnungsliste und Distanz.** Die Abrechnungsliste rechnet immer mit der ersten Distanz des Preismodells. Ist das gewollt, oder soll die Distanz je Auftrag gelten (z. B. aus den Adressen)? | Beträge der Abrechnung (FW-22) | Wie heute die erste Distanz als Vorgabe, im Filter wählbar |
| F-WM-4 | **Lagerauftrag abschliessen.** Heute setzt das Programm beim Speichern einer Auslagerung im Lager die offenen Positionen der Etappe ohne Rückfrage auf «abgeschlossen». Soll das so bleiben? | Status der Positionen und Fakturierbarkeit (FW-12) | Nein; nur auf Knopf mit Rückfrage |
| F-WM-5 | **Lieferschein WMS.** Soll das PDF weiter bei jeder Ausgabe an der Etappe abgelegt werden, und soll der Druck – wie beim Lieferschein des ERP – den Status der Etappe ändern? | Ablage und Status (`MS` V-01) | Ablage ja (abschaltbar), kein Statusvermerk wie heute |
| F-WM-6 | **Rechte für die WMS-Masken.** Die 8 Rollen des WMS sind andere als die des ERP. Wer soll in Helios «Lagerkunde», «Kundenartikel», «Preismodell», «Schnellerfassung», «Lager-Auswertungen» und die WMS-Zusätze im Lager sehen, ändern, löschen? | Rechte werden je Maske und Rolle vergeben (`MC:131-173`) | Der Administrator vergibt sie nach dem Bericht `xslager-desk-rights`; keine automatische Übernahme |
| F-WM-7 | **Menü.** Sollen die WMS-Einträge wie in XS:Lager an ihren Plätzen stehen (Lagerkunde bei «Bereich», Kundenartikel bei «Artikel», Schnellerfassung nach «Offerte») oder gesammelt in einem Untermenü «Lager (WMS)»? | Auffindbarkeit für Benutzer beider Programme | An ihren Plätzen wie in XS:Lager (3.5) |
| F-WM-8 | **Lagerplatz-Information.** Die Mappe zeigt ohne Auswahl fest die Lagerkunden 6 und 8 und nie die Lagerkunden 4 und 5. Hat das einen fachlichen Grund, der in Helios als Einstellung bleiben soll? | feste Nummern (FW-20) | Nein; Auswahl eines Lagerkunden oder «alle» |
| F-WM-9 | **Hersteller.** Hersteller pflegt heute nur das Kundenportal. Soll der Innendienst sie in Helios in einer eigenen Maske pflegen? | neue Maske (A-WM-01) | Ja |

### 10.1 Annahmen, bei der Abnahme zu bestätigen

- Masseinheit von Länge, Breite und Höhe an Kundenartikel und Fach: Zentimeter (Vorgaben 80/120/180 des Generators).
- Bilder höchstens 10 MB, PNG oder JPEG; das erste Bild ist das Vorschaubild.
- Höchstens 2'000 Etiketten je Druck; Excel bis 100'000 Zeilen.
- Pfeilrichtung der Lagerplatz-Etikette: Ebene «00» nach unten, sonst nach oben (die Bilder liegen nur als Daten in
  der Vorlage vor, `RPT/LagerortEtikettenWMS.lbl:240-409`).
- Kopf und Fuss des Lieferscheins aus den Texten des Lagerkunden, Seite und Logo aus dem Drucklayout seines Bereichs.
- Die Sparten des Lagerkunden heissen in der Maske weiter «Sparte»; die Liste «Standort» (heute 0 Zeilen) entfällt (W-WM-12).

### 10.2 Nicht gelesen oder offen geblieben

- `wms-kern-entwurf.md` (Teil 1) lag beim Schreiben nicht vor; abgeglichen am 26.11.2026 (Kopf, 3.2, 3.3, 6.1, 6.2, 8).
- Die Inhalte der Pfeilbilder und Logos in den Vorlagen (`Contents=@2@…`) wurden nicht entschlüsselt.
- Der Inhalt von `tblCompanyDepartment` (welche Lagerkunden die Nummern 4, 5, 6, 8, 10 sind) liegt nicht vor
  (`A25:410`).
- Die Werte der WMS-Typliste 1087 (Auftragstyp) sind nur aus der Legende der Vorlage und der App erschlossen
  (`RPT/MaterialscheinWMS.lst:8250`; `A27` 3); die ERP-Liste weicht ab (`output/analysis/type_master.json`).
- Nicht geöffnet: `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`,
  `output/sys/**/applications.json`.

