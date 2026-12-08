# Entwurf Bereich «Kundenlager» (Kundenlager, Güter, Zollpapiere, Buchungen korrigieren, Güter Inventar, Güter Zoll Angaben) – Bauplan

Stand: 26.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`, `_auftrag-bau.md` (Wellen 1 bis 7,
«Oberfläche: kompakt, nichts überlappt», «Stand nach Welle 6»: Aufbau wie im Original),
`geschaeftskern-vertrag.md` (kurz «Vertrag», Abschnitte 1 bis 3) und das Register
`docs/abweichungen-vom-original.md` Abschnitt C. Dieser Entwurf ist der Bauplan; gebaut wird in den
Paketen K1 bis K6 aus Abschnitt 8.

**Gesamtplan.** `docs/geschaeft/warehouse-gesamtplan.md` (26.11.2026) geht diesem Entwurf vor: Aufbau des Moduls, Eigentum der Tabellen,
Ports, Paketzuschnitt, Wellen und Fragen gelten von dort. Angepasste Stellen tragen den Vermerk «(Gesamtplan)».

Festlegungen, die durchgehend gelten:

- Zielmodul ist **`Helios.Modules.Warehouse`**, Schema **`warehouse`** (Gerüst besteht:
  `W/Infrastructure/DependencyInjection.cs`, `W/Infrastructure/Persistence/WarehouseDbContext.cs`).
  In dasselbe Modul bauen gleichzeitig die Entwürfe **«Lager»** (`LE`: Lagerorte, Artikelbestand,
  Inventur, Belegung) und **«Mietkonto»** (`ME`: Unterbereich `Rental` mit Konto, Zeile und Journal
  beider Arten). **Dieser Entwurf baut nur den Unterbereich `CustomerStorage`**: Kundengüter,
  Güterjournal, Zuordnung Lagermiete-Position → Mietkonto-Zeile und die drei Masken. Lagerorte kommen
  aus `LE` (Paket L1), Konto und Zeile des Mietkontos aus `ME` (Paket M1); Abgleich 3.1 und 8.0.
  Später folgt der Bereich `Wms` (3.2).
- Gebaut werden die Masken **«Kundenlager»** (`CustomerWarehouse`), **«Güter»** (`CustomerGoods`) und
  **«Kunden-Güter Buchungen korrigieren»** (`CustomerGoodsCorrBooking`). «Zollpapiere» (`Customs`),
  «Güter Inventar» (`CustomerGoodsInventory`) und «Güter Zoll Angaben» (`CustomerGoodsCustomsInput`)
  werden nicht gebaut: im Altsystem ohne Daten bzw. nur für Fine Art wirksam (2.5; W-KL-01; 10).
- Fine Art (Firma 2, Zollfelder OZL/ZFL, Status 1 bis 6, Auftragsschein-Wahl) gehört nicht zum
  Umfang (Entscheid des Auftraggebers vom 11.11.2026: WMS kommt mit, Fine Art bleibt vorerst aussen
  vor; im Register nicht als C-Eintrag geführt); die Felder werden aufbewahrt, nicht gezeigt (3.6).
- Rechte-Präfixe aus den Menüschlüsseln: `warehouse.customerstorage`, `warehouse.goods`,
  `warehouse.goodscorrections`. Mechanik zwischen Modulen nach Vertrag Abschnitt 1. Mengen sind
  `decimal` mit zwei Stellen wie im Original; Beträge kommen in diesen Masken nicht vor.

Kürzel der Fundstellen (alle Pfade unter `C:/Users/M Konrad/Desktop/Development/XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `XW:` `XG:` `XK:` | `output/sys/XS_SYS_V250_Welti/contexts/CustomerWarehouse.resolved.xml`, `CustomerGoods.resolved.xml`, `CustomerGoodsCorrBooking.resolved.xml` |
| `XZ:` `XI:` `XC:` `XM:` | dort `Customs.resolved.xml`, `CustomerGoodsInventory.resolved.xml`, `CustomerGoodsCustomsInput.resolved.xml`, `Dispo.resolved.xml` (Hauptmenü) |
| `T/` `P/` `TR/` | `output/db/XS_ERP_V250_Welti/sql/tables/`, `…/procedures/`, `…/triggers/` |
| `WS/` | `output/db/XS_WMS_DATA_Welti/sql/` |
| `BW:` `BR:` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWarehouse.cs`, `clsCustRent.cs` |
| `MW:` `MG:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsCustomerWarehouseManager.cs`, `xsCustomerGoodsManager.cs` |
| `RD:` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/dlgWarehouseSelectPrintlist.cs` |
| `A08` `A16` | `output/analysis/framework/08-logic-warehouse-wms.md`, `16-manager-warehouse.md` (unbestätigte Analysen) |
| `A24` `A25` `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `COV` | `output/analysis/sp_coverage.json` |
| `RE` | `helios-erp-v2/docs/geschaeft/rechnung-entwurf.md` |
| `LE` `ME` | `helios-erp-v2/docs/geschaeft/lager-entwurf.md`, `…/mietkonto-entwurf.md` (gleichzeitig entworfen, Stand 26.11.2026; verwiesen wird nach Abschnitt und Namen) |
| `TM` | `output/analysis/type_master.json` (Inhalt von `tblTypeMaster`) |
| `H/` | `helios-erp-v2/` |
| `W/` | `H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.` – danach die Schicht |
| `O/` | `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.` – danach die Schicht |
| `TW/` | `H/tests/Helios.Modules.Warehouse.Tests/` |
| `Reg.` | `H/docs/abweichungen-vom-original.md` |

Kennzeichnung: «Annahme» = nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus dem Code
gelesen, nicht an Daten geprüft. «laut A08 …» = nur aus der Analyse übernommen. Eine Fundstelle ohne
Zusatz ist für diesen Entwurf gelesen.

**Befundlage vorweg.**

| Befund | Beleg |
|---|---|
| In der Datenbank `XS_ERP_V250_Welti` gibt es genau **eine Firma**. Fine Art läuft in einer **eigenen Datenbank**; die Firma-2-Zweige der Masken sind in dieser Installation tot. | `T/tblCompany.sql:2` (1 Zeile); Datenbankname `XS_ERP_V250_FINEART_V33` in `TR/utr_CUST_InsUpdCustRentGoods.sql:37`, `XS_ERP_V250_FINEART` in `P/usp_INVO_SaveInvoice.sql:1174` |
| Das Kundenlager ist **das Mietkonto der Art «Lagermiete» eines Auftrags** plus die Güter, die unter dessen Zeilen eingelagert sind. Ohne Lagermiete-Position gibt es keinen Kundenlager-Auftrag. | `P/usp_CUST_InitRentAccountCustWarehouse.sql:304-312`, `:392-400`; `P/usp_ORDE_GetOrderListWarehouse.sql:154-159` |
| Genutzt: Güter 125'880, Güterjournal 117'529, Mietkonten 15'910 mit 74'965 Zeilen und 1'609'772 Journalzeilen (beide Arten). | `T/tblCustRentGoods.sql:2`, `T/tblCustRentGoodsJournal.sql:2`, `T/tblCustRentAccount.sql:2`, `T/tblCustRentAccountDetail.sql:2`, `T/tblCustRentAccountJournal.sql:2` |
| Leer: Zollpapiere 0, Güterinventur 0 / 0 / 0, Fehlerprotokoll 0, Audit 0, Lagerbox 0. | `T/tblCustoms.sql:2`, `T/tblCustRentGoodsInventory*.sql:2`, `T/tblCustRentGoodsJournalFailure.sql:2`, `T/tblCustRentGoods_Audit.sql:2`, `T/tblWarehouseBox.sql:2` |
| «Güter Zoll Angaben» speichert nur für Firma 2. | `P/usp_CUST_SaveCustRentGoodsCustomsInput.sql:153` |
| Die WMS-Datenbank führt **kein** Kundenlager (Güter und Mietkonto dort 0 Zeilen); sie hat eigene Lagerorte und schreibt Aufträge über Trigger direkt in die ERP-Datenbank. | `WS/tables/tblCustRentGoods.sql:2`, `WS/tables/tblCustRentAccountDetail.sql:2`, `WS/triggers/utr_ORDE_UpdOrder.sql:52`, `:74-96`; 3.2 |
| Gebaut sind Stammdaten, Offerte, Dossier, Auftrag, Disposition, Rückmeldung; die Rechnung ist im Bau. Lagerorte, Mietkonto und Artikellager gibt es im Nachbau noch nicht; sie entstehen gleichzeitig nach `LE` und `ME` im selben Modul. Die Rechnung wartet mit Port P-R10 `IInvoiceRentSource` auf das Mietkonto (Adapter nach `ME`). | `O/…`; `H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Application/Common/Ports/InvoiceRentSource.cs:10-27`; `RE` 2.3 |
| Die Typliste der Bewegungen (1009) kennt nur 1 «Lieferung / Eingang (Lagerhaus)» und 2 «Rücknahme / Ausgang (Lagerhaus)»; Umlagerungen (Typ 3) zeigen die Journale des Originals ohne Text. | `TM` (Einträge 1010, 1011); `XW:972`, `:1064` |

---

## 1. Zweck und Ablauf

Das Kundenlager führt die Gegenstände, die Welti-Furrer für Kunden einlagert, mit Lagerort und
Bewegungsjournal, und die Lagermiete, die dafür verrechnet wird. Grundlage ist ein Auftrag mit
mindestens einer Position «Lagermiete» (Artikelgruppe der Art Miete mit Kennzeichen «Lagermiete»,
im Nachbau `PriceLineKind.WarehouseRent`). Öffnet der Benutzer diesen Auftrag in der Maske
«Kundenlager», entsteht ein Mietkonto der Art «Lagermiete» mit einer Zeile je Lagermiete-Position.
Auf dieser Zeile bucht er die eingelagerte Menge in der Einheit der Lagermiete ein und aus; ihr Journal
ist die Grundlage der periodischen Lagermiete-Rechnung (`RE` 2.2, R-82). Die Güter selbst legt er
vorher in der Maske «Güter» beim Kunden an (Nummer, Etiketten-Nr., Beschreibung, Eigentümer, Menge).
Im Kundenlager wählt er Güter des Kunden aus, weist ihnen einen Lagerort zu und speichert: das ist die
Einlagerung, ein späterer anderer Lagerort eine Umlagerung. Ausgelagert wird einzeln («Buchung») oder
für eine Auswahl («Teilauslagerung»); wird die Lagermiete-Zeile ganz zurückgebucht, lagert das System
die restlichen Güter dieser Zeile mit aus. «Konto schliessen» beendet die Lagermiete einer Zeile.
Fehler im Güterjournal (Valuta, Text) berichtigt die Maske «Kunden-Güter Buchungen korrigieren».
Gedruckt werden Inventarlisten (ohne oder mit Lagerort, wahlweise auf einen Stichtag), Lagerjournal mit
Inventar, die Lagerliste je Bereich und Lager sowie die Güterliste eines Kunden.

---

## 2. Aufbau der Masken

### 2.1 Einstieg

Hauptmenü des Originals, Untermenü «Kundenlager» mit sechs Einträgen (`XM:172-179`); im Nachbau
identisch in `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:227-253`.
Davor stehen «Lager» und «Lager Inventur» (`XM:170-171`; Entwurf `LE`).

### 2.2 «Kundenlager» (`CustomerWarehouse`, Fenster 1200 × 900, `XW:475`)

Ein einzelner Datensatz (der Auftrag) mit Suche, keine dauernd sichtbare Liste.

| Teil | Inhalt | Tabelle, Prozedur | Fundstelle |
|---|---|---|---|
| Werkzeugleiste | Neu, Speichern (im Menü abgeschaltet), Drucken, Suchen (F3) | – | `XW:871-892`, `:904-918` |
| Gruppe «Auftrag» | eine Zeile: Dossier, Auftrag, Kunde, Adresse, CRE, Datum, MOD, Datum | `tblOrder`, `tblProject`, `tblAddress` über `usp_CUST_InitRentAccountCustWarehouse` (erste Ergebnistabelle) | `XW:921-932`; `P/usp_CUST_InitRentAccountCustWarehouse.sql:281-301` |
| Reiter «Artikel» | Lagermiete-Zeilen: Artikelnr., Artikel, Menge, Menge (Rücknahme), Saldo, Datum (Valuta), CRE, Datum, MOD, Datum, geschlossen; Leiste: Buchung, Blättern, Suchen, Konto schliessen, Konto öffnen | `tblCustRentAccountDetail` | `XW:935-967` |
| Reiter «Journal» (oben) | Artikelnr., Artikel, Typ, Menge, Text, Datum (Valuta), Datum, Zeit | `tblCustRentAccountJournal` | `XW:968-979` |
| Reiter «Güter» | Güter der Zeilen, nach Etiketten-Nr. (`XW:494`); Leiste: Auswahl, Speichern, Buchung, Blättern, Suchen, Lagerort [Auswahl] + «Übernehmen», «Teilauslagerung» | `tblCustRentGoods` | `XW:982-1058` |
| Reiter «Journal» (unten) | Güter, Nr., Etiketten-Nr., Typ, Menge, Text, Lagerort (von), Lagerort (nach), Datum (Valuta), Datum, Zeit, Künstler, Titel, Beschreibung, Auftr.-Nr. (`Init` blendet für Firma 1 nur Zollpapiere, Zollwert, Land und Bruttogewicht aus; Künstler und Titel sind Fine-Art-Felder, leer) | `tblCustRentGoodsJournal` | `XW:1059-1080`; `:67-68`, `:84`, `:86` |
| Dialog «Suche» | Bereich (für Nicht-Administratoren gesperrt, Vorgabe eigener Bereich), Sparte, Auftr.-Nr. von–bis, Auftragsdatum von–bis, Auftragstitel, Re.-Nr. von–bis, Dossier-Bezeichnung, Dossier, Sachbearbeiter, Berater/Vermittler, Eigentümer, Künstler, Objekttitel, Objekt-Nr., Kunden-Referenz, Kunde (Mehrfachwahl; die aktiven Kunden holt erst «Kunden laden»); Treffer (einer anhakbar): Auftr.-Nr., Auftragsdatum, Kunde; «Ok» schliesst nur, wenn der Auftrag geladen wurde. Die Prozedur liefert nur Aufträge **aktiver**, nicht gelöschter Dossiers (Vorgabe `@IsActive = 1`) | `usp_ORDE_GetOrderListWarehouse` | `XW:42`, `:178`, `:306-342`, `:411`, `:510-618`; `P/usp_ORDE_GetOrderListWarehouse.sql:49`, `:154-155`, `:190-193` |
| Dialog «Neu» | «Mietartikelverwaltung (Mietkonto)»: Auswahlliste aller Lagermiete-Aufträge (Auftrags-Nr.) | `usp_ORDE_GetOrderListWarehouse` nur mit Firma (alle Lagermiete-Aufträge aktiver Dossiers) | `XW:4-37`, `:623-660`, `:652` |
| Dialog «Buchung» (Artikel) | Menge (Vorgabe 1, ≥ 0, zwei Stellen), Datum (Valuta), Typ (Liste 1009: «Lieferung / Eingang (Lagerhaus)», «Rücknahme / Ausgang (Lagerhaus)»; «Ok» erst mit Typ), Buchungstext | `usp_CUST_SaveCustRentAccountDetail` | `XW:226-243`, `:442-444`, `:662-705`; `TM` |
| Dialog «Buchung» (Gut) | Menge (Vorgabe 1, **ganzzahlig** ≥ 0), Datum (Valuta), Typ (Liste 1009), Buchungstext (Zollfelder nur Firma 2); gesperrt bei Status 1, 3, 5 | Methode `SaveCustRentGoods` → `usp_CUST_SaveCustRentGoods` | `XW:244-265`, `:454-456`, `:707-775`, `:743` |
| Auswahl «Güter» | Mehrfachauswahl aus den nicht eingelagerten Gütern des Kunden | `usp_CUST_GetCustRentGoodsList` | `XW:296-304`, `:776-826` |
| Drucken | Dialog «Liste wählen»: für Firma 1 die Listen 1, 2, 3, 12 | Methode `PrintCustomerWarehouse` | `XW:99-107`; `RD:89-158`; `BW:2218-2440`, `:3260-3300` |

Sichtbar für Firma 1 sind in «Güter» nur: Nr., Etiketten-Nr., Menge, Menge (Rücknahme), Saldo,
Lagerort, Nettogewicht, Eigentümer, Beschreibung, Bemerkungen, Zollpapiere, Ersteinlagerung, CRE,
Datum, MOD, Datum, Status; alle übrigen Spalten blendet `Init` für Firma 1 aus (`XW:41-98`;
ausgewertet über alle `set_Visible`-Aufgaben). «Teilauslagerung» ist nur für Firma 1 sichtbar
(`XW:85`).

### 2.3 «Güter» (`CustomerGoods`, «Verwaltung der Kunden-Güter», `XG:262`, `:433`)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Werkzeugleiste | Neu, Speichern, Drucken (Leiste und Menü «Datei»); Löschen nur über das Menü «Bearbeiten» oder «Zeile löschen» in der Liste, das sofort speichert | `XG:402-419`, `:434-445`, `:474` |
| Gruppe «Kunde» | Kunden-Nr. und Kunde (Auswahl), «…» öffnet den Kunden | `XG:454-469`, `:362-366` |
| Reiter «Liste» | Güter des Kunden; Leiste: Blättern, Suchen, Zollpapiere [Auswahl] + «Übernehmen», «Güter zu neuem Kunden transferieren» | `XG:472-537` |
| Reiter «Position» | Formular des gewählten Guts; «Bemerkungen» als hohes Feld rechts | `XG:538-670`, `:648` |
| Dialog «Neue Datensätze» | Anzahl (1 bis 1000), «Ist Kiste»; vorher speichert «Neu» offene Änderungen | `XG:7-25`, `:284-322`, `:313`; `P/usp_CUST_NewCustRentGoods.sql:20-27` |
| Dialog «Güter zu neuem Kunden transferieren» | Kunde | `XG:324-360`; `MG:206-253` |

Für Firma 1 sichtbar: Nr., Etiketten-Nr. (änderbar, `XG:253-255`), Menge, Menge (Rücknahme), Saldo,
Eigentümer, Nettogewicht, Beschreibung, Bemerkungen, Zollpapiere, Ersteinlagerung (`XG:39-131`,
sichtbar über `:40-45`, `:105-107`; nicht ausgeblendet `colWeightNet`, `colCustoms`, `colRemarks`). Ohne
Güter ist der Reiterbereich gesperrt (`XG:247-249`); die Kundenauswahl bietet nur aktive Kunden
(`XG:161-167`).

### 2.4 «Kunden-Güter Buchungen korrigieren» (`CustomerGoodsCorrBooking`, Banner «Güter Korrektur», `XK:165`, `:374`)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Dialog «Suche Güter Journal» | Bereich, Sparte, Kunde, Auftr.-Nr.; Treffer mit Häkchen: Beschriftung (Etiketten-Nr.), Künstler, Objekttitel, Saldo | `XK:186-253`; `P/usp_CUST_CorrBooking_GetCustRentGoodsList.sql` |
| oben | Lagermiete je Auftrag und Artikel: Dossier, Auftrag, Auftragsdatum, Artikel, Menge, Menge (Rücknahme), Saldo | `XK:405-413`; `P/usp_CUST_CorrBooking_InitRentAccount.sql:103-112` |
| Mitte | die gewählten Güter (nur lesen) | `XK:416-449` |
| unten | Journal des gewählten Guts; änderbar: Datum (Valuta), Text, Zollpapiere, Zolldatum, Zollstelle, Zollwert, Zollbemerkung, Land, Bruttogewicht, Verpackungsart; «Speichern» | `XK:453-475` |

### 2.5 Masken, die nicht gebaut werden

| Maske | Befund | Fundstelle |
|---|---|---|
| «Zollpapiere» (`Customs`) | Stammdaten Zolldokument je Kunde; Tabelle leer; die Rasterspalte `strDescription` gibt es in der Tabelle nicht | `XZ:91-256`, `:250`; `T/tblCustoms.sql:2`, `:6-20` |
| «Güter Inventar» (`CustomerGoodsInventory`) | Inventurläufe ohne Bestandsbuchung; alle drei Tabellen leer; Zählungen kämen nur vom Fine-Art-Scanner (`FAsp_ORDE_SaveCustRentGoodsInventoryJournal`) | `XI:219`; `T/tblCustRentGoodsInventory*.sql:2-5`; `COV:338-340` (Quelle «Scanner_FAWarehouse»); laut A08 3.3 |
| «Güter Zoll Angaben» (`CustomerGoodsCustomsInput`) | speichert nur für Firma 2 | `P/usp_CUST_SaveCustRentGoodsCustomsInput.sql:153`; `XC:44-63` |

Die Menüeinträge bleiben ohne Funktion (wie jede Maske ohne Rechte-Präfix im Menükatalog).

### 2.6 Kern, Zusatz, tot

| Was | Einordnung | Fundstelle |
|---|---|---|
| Suche, Neu, Artikel, Journal, Güter, Journal, Auswahl, Lagerort übernehmen, Speichern, Buchung, Teilauslagerung, Konto schliessen/öffnen, Listen 1, 2, 3, 12 | Kern | 2.2 |
| Güter: Kunde, Liste, Position, Neu, Speichern, Löschen, Transfer, Güterliste | Kern | 2.3 |
| Korrektur: Suche, Laden, Valuta und Text | Kern | 2.4 |
| Spalte und Auswahl «Zollpapiere» in «Güter» und «Kundenlager» | tot: keine Zollpapiere | `XG:508`, `:531-533`; `T/tblCustoms.sql:2` |
| Zollfelder, Künstler, Titel, Typ, Ausführung, Wert, Währung, Versicherung, Masse, Referenzen, Alt-Nummern, Verpackung, Jahr, Bruttogewicht, Zollstatus OZL/ZFL | Fine Art (Firma 2) | `XW:41-98`; `XG:39-131`; `MG:81-187` |
| Status 1/3/5, Einfärbung, Sperren, Auftragsschein-Wahl, Listen 4–11 und 13–15, «mit Bemerkung» | Fine Art | `MW:110-146`, `:208-285`; `BW:439-498` laut A08 3.2; `RD:89-158` |
| «Speichern» und «Löschen» im Kundenlager | tot: Menü abgeschaltet bzw. keine Aktion «Delete» im Context | `XW:873`, `:888`; Aktionen `XW:4-414` |
| Korrektur: «Neu», «Drucken», Dialog «Mietkonto» | tot: keine Aktion «AddNew», Drucken abgeschaltet, kein Auslöser für `BookRentAccountDetail` | `XK:341-345`, `:105`, `:255` |
| Lagerbox (`CustomerWarehouseBox`, `WarehouseBoxMaster`) | nicht im Menü, Tabellen leer | `XM:160-185`; `T/tblWarehouseBox.sql:2` |

### 2.7 Aufbau im Nachbau

Alle drei Masken folgen dem Original im neuen Aussehen; Bausteine aus `H/web/src/components/ui/`
(`Toolbar`, `Tabs`, `Table singleLine`, `Dialog`, `Picker`, `Pager`, `Form`, `Badge`).

**Kundenlager** (Vorbild für «einzelner Datensatz mit Suche»: Dossier und Rechnung)

```
┌ Werkzeugleiste: Neu · Drucken · Suchen · [Schnellsuche Auftr.-Nr.] ──────────────────────────┐
│ Auftrag: Dossier 226.11.0042 · Auftrag 300-12345 · Kunde · Adresse · CRE/Datum · MOD/Datum   │  eine Zeile
├ [Artikel | Journal] ───────────────────────────────────────────────────────────────────────── ┤
│ Leiste: Buchung · Suchen · Konto schliessen · Konto öffnen                                    │
│ Tabelle der Lagermiete-Zeilen (gewählte Zeile = Ziel der Einlagerung)                          │  ~40 %
├ [Güter | Journal] ─────────────────────────────────────────────────────────────────────────── ┤
│ Leiste: Auswahl · Speichern · Buchung · Suchen · Lagerort [Picker] Übernehmen · Teilauslagerung │
│ Tabelle der Güter (Lagerort und Nettogewicht in der Zeile änderbar, Mehrfachauswahl)          │  ~60 %
└────────────────────────────────────────────────────────────────────────────────────────────── ┘
```

- Bei 1280 × 760 zeigt jede der beiden Tabellen mindestens sieben Zeilen. Die Gütertabelle hat mehr
  Spalten als Breite: sie blättert waagrecht in ihrem Rahmen; Nr. (`w-14`), Etiketten-Nr. (`w-20`),
  Mengen (`w-16`), Ersteinlagerung und Datumsspalten (`w-24`) fest, Lagerort und Beschreibung
  erhalten den Rest (je mindestens 200 px). Die Spalte «Status» wird zum Kennzeichen «an Lager» /
  «neu» (A-KL-04).
- Die Schnellsuche (ein Feld «Auftr.-Nr.», Treffer aufklappend) ist eine Ergänzung wie in Dossier und
  Rechnung (A-KL-18).
- Dialoge: Suche (zweispaltig; Treffer darunter, auf dem Server geblättert), Buchung Artikel, Buchung
  Gut, Auswahl Güter (Tabelle mit Häkchen, Suchfeld), Speichern (Datum Valuta, Vorgabe heute),
  Drucken (Liste; Stichtag bei 1 und 2; Bereich und Lager bei 12).

**Güter:** Gruppe «Kunde» oben (Kunden-Nr. `w-28` und Name in einem Behälter, «…»), darunter die
Reiter «Liste» (Eingabetabelle, Beschreibung erhält den Platz; auf dem Server geblättert) und
«Position» (Formular links zweispaltig, «Bemerkungen» rechts über die ganze Höhe).

**Korrektur:** drei übereinanderliegende Tabellen wie im Original; im Journal sind nur «Datum
(Valuta)» und «Text» änderbar (A-KL-09).

---

## 3. Datenmodell für den Nachbau

### 3.1 Zielmodul und Abgrenzung

**`Helios.Modules.Warehouse`**, Unterbereich **`CustomerStorage`**. Gründe:

1. Kundenlager, Artikellager, Mietkonto und WMS teilen den Lagerortbaum (`tblWarehouseMapping` mit
   Lager, Stockwerk, Regal, Platz, Container, Liftvan; laut A08 2.1) und das Mietkonto (Kundenlager
   Art 2, Artikel-Auslagerung Art 1: `P/usp_WARE_SaveSimpleRemoval.sql:159`). Die WMS-Datenbank ist eine
   Kopie des ERP-Schemas mit denselben Lagertabellen (laut A25 4.1, 4.2 letzter Punkt). `LE` und `ME`
   haben dasselbe Modul gewählt (`LE` 3, `ME` 3.0); im selben Modul liegen Gut, Lagermiete-Zeile und
   Belegung in einer Speicherung (R-KL-16, R-KL-19).
2. Nicht im Auftrag: Das Kundenlager schreibt keine Auftragsdaten (keine Prozedur der Masken schreibt
   `tblOrder*`; Köpfe in 2.2 bis 2.4) und liest nur Lagermiete-Positionen. Nicht beim Kunden: Güter
   hängen an Mietkonto-Zeilen und Lagerorten.
3. Wer was baut (verbindlich; Abgleich der Pakete in 8.0):

| Gegenstand | Tabellen | gebaut von | hier |
|---|---|---|---|
| Lagerort, Freigaben, Baum, Pfad, Sichtbereich, Ortsauswahl | `storage_locations`, `storage_location_shares` | `LE` 3.1, 8.3 (L1); `SearchLocationOptions` (L2); Übernahme `warehouse-locations` (L6) | benutzt (3.4) |
| Belegung der Orte durch Kundengüter | `location_occupancies` | `LE` 3.5, 8.3 (L1; (Gesamtplan) Paket LK); (Gesamtplan G-W04) `warehouse-occupancy` entfällt, der Inhalt kommt nur aus diesem Entwurf | hält sie nach (R-KL-19) und füllt sie in Schritt 3 von `customer-goods` |
| Mietkonto, Zeile, Journal beider Arten, Periodenrechnung, Adapter P-R10 | `rent_accounts`, `rent_account_lines`, `rent_journal_entries` | `ME` 3.1–3.3, 8.3 (M1); Übernahme `rent-accounts`, `rent-journal` (M6) | benutzt (3.5); (Gesamtplan G-W06) VK-1 baut Paket MK |
| Kundengüter, Güterjournal, Zuordnung Position → Zeile, Zähler | `customer_goods`, `customer_goods_journal`, `customer_storage_positions`; (Gesamtplan) Zähler in `warehouse_counters` (Paket LK), Schlüssel `goods-unique` und `goods-label:…` | dieser Entwurf (K1, K6) | baut |

### 3.2 ERP und WMS: was wo liegt und wie es zusammenkommt

| Was | ERP `XS_ERP_V250_Welti` | WMS `XS_WMS_DATA_Welti` |
|---|---|---|
| Kundengüter, Mietkonto | 125'880 Güter, 15'910 Konten | 0 / 0 (`WS/tables/tblCustRentGoods.sql:2`, `WS/tables/tblCustRentAccountDetail.sql:2`) |
| Lagerorte | 17 Lager, 41 Stockwerke, 114 Regale, 756 Plätze (`T/tblWarehouse.sql:2` …) | 6 Lager, 3'393 Plätze (`WS/tables/tblWarehouseBin.sql:2`; laut A25 2.2); Platz zusätzlich mit Länge, Breite, Höhe, Kürzel (`WS/tables/tblWarehouseBin.sql:9-12` gegenüber `T/tblWarehouseBin.sql`) |
| Artikelbestand, Seriennummern | Lagerjournal 1'948'842 (`T/tblWarehouseJournal.sql:2`) | 29'159 Journal, 37'677 Seriennummern (laut A25 2.2) |
| Aufträge | alle (im Nachbau übernommen) | 6'321 Lageraufträge, je mit Gegenstück im ERP (laut A25 5.3) |
| Kundenlager-Masken | benutzt | im WMS-Menü, ohne Daten (laut A25 2.2) |

Das WMS ist ein Kontraktlager für externe Lagerkunden («Mandant» = Bereich im WMS, verknüpft mit dem
ERP-Kunden über die Kundennummer `intSesamID`; laut A25 2.1). Es greift einseitig auf das ERP zu:
sieben Trigger schreiben Auftrag, Etappe, Positionen, Adressen, Funktionen der Etappe und Dokumente
(ändern, löschen) mit dynamischem SQL in die ERP-Datenbank, deren Name in `xst_SystemSettings` steht
(`WS/triggers/utr_ORDE_UpdOrder.sql:52`, `:74-96`; Liste der Trigger `WS/triggers/`); dazu
Schnellerfassung (`usp_WMS_ORDE_CreateOrder`), Portalauftrag (`usp_WMS_ORDE_SaveOrder`, legt Dossiers
mit `IsWMS` an), Lieferschein-PDF über `usp_COMM_SaveDocument` und 13 lesende ERP-Prozeduren über die
Verbindung «ERP» (laut A25 5.1 bis 5.5, A24 5). Scanner-App und Portal sprechen nur die WMS-Datenbank
an (laut A27 Kurzfassung, A24 Kurzfassung).

**Vorschlag, wie ERP-Masken und WMS im Nachbau zusammenkommen:**

1. **Ein Modul, getrennte Bereiche.** Lagerorte und Artikellager (`LE`; Masken «Lager», «Lager Inventur»;
   «Materialschein bearbeiten» und ERP-Scanner `SDsp_*` folgen), `Rental` (`ME`), `CustomerStorage`
   (dieser Entwurf) und `Wms` (Mandanten, Mandantenartikel mit Bildern, Seriennummern und Tracking, Lageraufträge,
   Preismodell, tägliche Bestandshistorie, Scanner- und Portal-Schnittstelle). Jeder Bereich hat eigene
   Rechte-Präfixe und eigene Tabellen im Schema `warehouse`; gemeinsam sind nur Lagerorte und, für
   Artikellager und Kundenlager, das Mietkonto.
2. **Ein Lagerortbaum.** WMS-Lager werden Lager im selben Baum (eigener Bereich, Kürzel und Masse am
   Platz). `LE` 3.1 trägt Masse an Container und Liftvan; Kürzel und Masse am Platz ergänzt der Entwurf
   WMS dort.
3. **Trigger werden Befehle.** Was das WMS heute direkt in ERP-Tabellen schreibt, ruft der Bereich `Wms`
   über einen eigenen Port beim Modul Auftrag auf (Auftrag anlegen, ändern, löschen; Positionen,
   Adressen, Dokumente), wiederholbar und mit Verweis `OrderId` statt `intReferenceOrderID`. Mandant →
   Kunde über `CustomerId` (heute `intSesamID`, im Nachbau Kundennummer: `H/tools/Helios.LegacyImport/CustomerImport.cs:38`);
   Monatsdossiers über die Befehle des Dossiers (Kennzeichen `IsWarehouseDossier` besteht:
   `H/src/Modules/Helios.Modules.Project/Helios.Modules.Project.Domain/Dossiers/Dossier.cs:201`).
4. **Kein Abgleich Kundenlager ↔ WMS nötig**, weil sie keine gemeinsamen Daten haben (Tabelle oben).
5. **Zeitpunkt:** Wird das ERP auf Helios umgestellt, brechen alle WMS-Zugriffe auf die ERP-Datenbank
   (laut A25 6, Variante D). Helios ersetzt XS:Dispo an einem Stichtag ohne Parallelbetrieb (Entscheid
   26.11.2026); das WMS muss also bis dahin umgestellt sein und braucht seinen Entwurf vor der
   Einführung. Offen ist nur, ob Portal und Scanner ihre heutige Schnittstelle behalten müssen (Frage 1).

### 3.3 Aggregate dieses Entwurfs

| Aggregat / Tabelle | Altsystem | Zeilen (Altsystem) |
|---|---|---|
| `CustomerGood` · `warehouse.customer_goods` | `tblCustRentGoods` | 125'880 |
| `GoodsJournalEntry` · `warehouse.customer_goods_journal` (nur anhängen; Valuta und Text korrigierbar, R-KL-42) | `tblCustRentGoodsJournal` | 117'529 |
| `CustomerStoragePosition` · `warehouse.customer_storage_positions` (Lagermiete-Position → Mietkonto-Zeile) | `tblCustRentAccountDetail` der Art 2 mit `intOrderDID` | höchstens 74'965 (den Anteil der Art 2 nennt erst der Bericht, `ME` 7.1) |
| Zähler · (Gesamtplan) `warehouse.warehouse_counters` (Paket LK; Schlüssel `goods-unique`, `goods-label:<Kunde>:object` bzw. `…:crate`) | `xst_AutoId` Schlüssel `GOODS_UNo`; Etiketten-Nr. je Kunde | – |

Jede Entität ist `AuditableEntity<TId>` (Mandant, Erfasst/Geändert als Name, weiches Löschen;
`H/src/Helios.Shared/Helios.Shared.Domain/Primitives/AuditableEntity.cs:9-60`). Die Versionsmarke
`Version` (`xmin`) erbt sie von `AggregateRoot` (`H/src/Helios.Shared/Helios.Shared.Domain/Primitives/AggregateRoot.cs:27`);
sie wird in den Entitäten nicht neu erklärt. Das Güterjournal ist ein eigenes Aggregat, damit ein Gut
nie samt Geschichte geladen wird.

### 3.4 Lagerort (aus `LE`, hier nicht gebaut)

Benutzt werden aus `LE` 8.3: `StorageLocationId`, `StorageLocationKind { Warehouse = 1, Floor = 2, Rack = 3,
Bin = 4, Container = 5, Liftvan = 6 }`, der Baum `LocationTree` über `IWarehouseTreeReader.LoadAsync` (eine
Abfrage je Anfrage; `PathOf`, `WarehouseOf`), `LocationRules.SelectionPath` (Zusatz «; (OZL)» bzw.
«; (ZFL)», `LE` R-L10) und der Sichtbereich nach `LE` R-L05 (`WarehouseScope` mit `CanSee`, `LE` 8.3
«…Application/Common/»), dazu `LocationOccupancy` und `ILocationOccupancyRepository` (`LE` 8.3
«Occupancy/»). Begriffe: «eingelagert» eines Containers = `IsCheckedIn`, OZL/ZFL am Fach =
`IsBonded`/`IsFreeZone`. Pfade gelöschter Orte in alten Journalzeilen zeigt das Kundenlager als
«(gelöscht)», weil `LoadAsync` nur nicht gelöschte Orte liefert. Anlegen und Pflegen der Orte baut `LE`
(Paket L2); bis dahin gibt es nur die übernommenen.

### 3.5 Mietkonto (aus `ME`, hier nicht gebaut)

Benutzt werden aus `ME` 8.3 (Namensraum `Helios.Modules.Warehouse.Domain.Rental`): `RentAccount` (eines je
Kunde und Art, `ME` 3.1), `RentAccountLine` mit den Unterzeilen `RentJournalEntry`, `RentAccountId`,
`RentAccountLineId`, `RentJournalEntryId`, `RentAccountKind.CustomerStorage` (= Art 2),
`RentMoveType { Delivery = 1, Return = 2 }` (hier «Einlagerung» / «Auslagerung»), `RentEntrySource.Manual`,
`RentCloseReason.Manual`, `RentLineReference`, `RentItemSnapshot`, `IRentAccountRepository`,
`IRentAccountLineRepository`.

| Kundenlager | Aufruf in `ME` M1 |
|---|---|
| Konto zum Auftrag (R-KL-11) | `IRentAccountRepository.FindAsync(customerId, RentAccountKind.CustomerStorage)`, sonst `RentAccount.Create(customerId, RentAccountKind.CustomerStorage, departmentId)` |
| neue Lagermiete-Zeile (R-KL-12) | `RentAccountLine.Create(accountId, reference, item, enteredAt: jetzt)`; `reference` aus Auftrag, Etappe und Dossier (P-W1, P-W2), `item` aus der Position (`GroupTypeNumber`, `IsWarehouseRent`) und dem Artikel (`HasSerialNumbers`, P-W2) |
| Einlagerung / Auslagerung (R-KL-13, R-KL-14) | `line.Deliver(entryId, m, valuta, text, RentEntrySource.Manual, positionId, movementId: null, now)` bzw. `line.Return(entryId, m, valuta, text, RentEntrySource.Manual, movementId: null, now)` ((Gesamtplan G-W19) Signatur `ME` 8.3); Text nach R-KL-15 |
| Konto schliessen / öffnen (R-KL-18) | `line.Close(RentCloseReason.Manual, now)` bzw. `line.Reopen()` |
| Zeilen und Journal laden | `IRentAccountLineRepository.ListByOrdersAsync(orderIds, openOnly: false)`, `GetWithEntriesAsync(id)`; Journal-Seiten über den Lesezugriff von K3 (8.4) |

**VK-1 (Ergänzung am Mietkonto-Kern; (Gesamtplan G-W06) gebaut von Paket MK in Welle W1, nicht von K1; Datei
`W/Domain/Rental/RentAccountLine.cs`):** Hat die Zeile das Kennzeichen `IsWarehouseRent` und noch
kein Journal, setzt `Deliver` `EnteredAt` auf die Valuta (00:00 Schweizer Zeit) – Beginn der
Lagermiete wie im Original (`P/usp_CUST_SaveCustRentAccountDetail.sql:120`; R-KL-13). Zeilen der Art 1
haben nie `IsWarehouseRent` (`ME` R-01) und bleiben unberührt. Test in `TW/Rental/Domain/` (Gesamtplan).
«Datum (Valuta)» einer Zeile ohne Journal zeigt das Kundenlager leer (Original 01.01.1900).

Nicht übernommen (wie `ME` W-Mk-03, W-Mk-04): Versicherung, Kommission, Prozentsatz und Verantwortlich
des Kontos (vom Kundenlager stets mit 0 bzw. leer angelegt, `P/usp_CUST_InitRentAccountCustWarehouse.sql:362-366`;
W-KL-12) und die Journalspalten `intPostOrderTaskID` (F-KL-07), `intUserID`, `intCustomerID`, Bereich,
Sparte.

### 3.6 Kundengüter: `CustomerGood`, `GoodsJournalEntry`, `CustomerStoragePosition`

**`CustomerGood`**

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `CustomerId` | `Guid` | ja | `intCustomerID` |
| `UniqueNumber` | `int` | ja | `intUniqueNo` («Nr.», Zähler `GOODS_UNo`: `P/usp_CUST_NewCustRentGoods.sql:125`) |
| `LabelNumber` | `int?` | nein | `intLabelNo` («Etiketten-Nr.») |
| `IsCrate` | `bool` | ja | «Ist Kiste»: `intObjectType = 12` oder `intLabelNo ≥ 600'000` (`:40-47`, `:145`) |
| `Description`, `Remarks`, `Owner` | `string` | nein | `strDescription`, `strRemarks`, `strOwner` |
| `Quantity`, `ReturnedQuantity` | `decimal(10,2)` | ja | `decQty`, `decQtyReturned` |
| `NetWeight` | `decimal(18,2)` | ja (0) | `decWeightNet` |
| `StoredSince` | `DateOnly?` | nein | `dtmDateEntered` («Ersteinlagerung»; 01.01.1900 → leer) |
| `LocationId` | `StorageLocationId?` (`LE`) | nein | `intMappingID` über `StorageLocation.LegacyMappingId` (0 → leer) |
| `RentAccountLineId` | `RentAccountLineId?` (`ME`) | nein | `intRentAccountDID` über `RentAccountLine.LegacyId` (0 → leer) |
| `FineArtDetails` | `string?` (`jsonb`) | nein | alle Fine-Art- und Zollfelder: `strArtist` … `dtmOZLZFLvalDate`, `intStatus`, `intOrderTaskID`, `intCustomsID`, `strReserve1-5` (`T/tblCustRentGoods.sql:8-66`); nur aufbewahrt, keine Oberfläche, keine Regel |
| `LegacyId` | `int?` | – | `intCustGoodsID` |

Abgeleitet: `IsStored` = `LocationId` gesetzt; `Balance` = `IsStored ? Quantity − ReturnedQuantity : 0`
(`P/usp_CUST_GetCustRentGoods.sql:47`).

**`GoodsJournalEntry`**

| Feld | Typ | Herkunft |
|---|---|---|
| `GoodId` | `CustomerGoodId` | `intCustGoodsID` |
| `OrderId`, `CustomerId`, `UserId` | `Guid?` | `intOrderID`, `intCustomerID`, `intUserID` |
| `Movement` | `int` (`GoodsMovement { StoreIn = 1, Remove = 2, Relocate = 3 }`; 5–7 unverändert, laut A08 2.3 Bedeutung unbekannt, in Liste 1009 nicht vorhanden: `TM`) | `intMoveType` |
| `Quantity` | `decimal(10,2)` | `decQty` |
| `Text` | `string` | `strText` |
| `ValueDate`, `MovedAt` | `DateOnly`, `DateTimeOffset` | `dtmValDate`, `dtmMoveDate` + `dtmMoveTime` |
| `FromLocationId`, `ToLocationId` | `StorageLocationId?` | `intMappingIDFrom`, `intMappingIDTo` (0 → leer) |
| `FineArtDetails` | `string?` (`jsonb`) | `strCustomsNo`, `decValueCustom`, `strCustomRemark`, `decWeight`, `intCountryID`, `strPackageType`, `strCustomOffice`, `dtmCustomsNo`, `decWeightNet`, `intOZLorZFLIN/OUT`, `intStatus`, `intOrderTaskID` (`T/tblCustRentGoodsJournal.sql:8-40`) |
| `LegacyId` | `int?` | `intGoodsJournalID` |

**`CustomerStoragePosition`** (eine Zeile je Lagermiete-Position, die eine Mietkonto-Zeile hat)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `PositionId` | `Guid` | ja | Auftragsposition (`intOrderDID` der Zeile Art 2) |
| `OrderId` | `Guid` | ja | Auftrag der Position (`intOrderID`) |
| `LineId` | `RentAccountLineId` | ja | Mietkonto-Zeile (`intRentAccountDID`) |

### 3.7 Eindeutige Regeln und Indizes

| Tabelle | Index |
|---|---|
| `customer_goods` | eindeutig `(tenant_id, unique_number)`; `(tenant_id, customer_id, label_number)`; `(rent_account_line_id)`; `(location_id)` wo gesetzt; eindeutig `(tenant_id, legacy_id)` |
| `customer_goods_journal` | `(good_id, moved_at DESC)`; `(order_id)`; eindeutig `(tenant_id, legacy_id)` |
| `customer_storage_positions` | **eindeutig `(tenant_id, position_id)` unter nicht gelöschten** (eine Lagermiete-Zeile je Position: `P/usp_CUST_InitRentAccountCustWarehouse.sql:400`); `(tenant_id, order_id)`; `(line_id)` |
| (Gesamtplan: entfällt) `customer_goods_counters` – Zähler in `warehouse_counters` (Paket LK) | – |

Die Etiketten-Nr. ist je Kunde eindeutig unter den nicht gelöschten Gütern; geprüft wird beim Anlegen
und Ändern im Handler, nicht als Index, weil übernommene Doppel bleiben dürfen (7; A-KL-16).

### 3.8 Nummernvergabe

- **Nr.** (`UniqueNumber`): Zähler ((Gesamtplan) `warehouse_counters` Schlüssel `goods-unique` über
  `WarehouseCounterStore`, Gesamtplan 3.3), eine Anweisung mit
  `ON CONFLICT … DO UPDATE`, neue Nummer = grösser aus «Zähler + 1» und «höchste Nummer + 1» (Muster
  `O/Infrastructure/Persistence/Orders/OrderNumberAllocator.cs`). Start = grösser aus Stand
  `GOODS_UNo` und höchster übernommener Nummer.
- **Etiketten-Nr.**: je Kunde und Bereich (Objekt < 600'000, Kiste ab 600'000) die nächste freie
  Nummer über Zähler `label:<Kunde>:<object|crate>` ((Gesamtplan) Schlüssel `goods-label:<Kunde>:<object|crate>` in
  `warehouse_counters`), Start = höchste vorhandene Nummer im Bereich (auch
  gelöschter Güter) + 1 (Original `MAX + 1` ohne Sperre und ohne Löschfilter:
  `P/usp_CUST_NewCustRentGoods.sql:40-47`, `:126`; F-KL-14).
- Mietkonten und Lagerorte haben keine Nummer.

### 3.9 Zustände

| Gegenstand | Zustand | Bedingung |
|---|---|---|
| Gut | «nicht an Lager» | `LocationId` leer (neu oder ausgelagert); `Balance` 0 |
| Gut | «an Lager» | `LocationId` gesetzt, `Quantity − ReturnedQuantity > 0` |
| Lagermiete-Zeile | offen / geschlossen | `IsClosed` |
| Lagermiete-Zeile | ganz zurückgebucht | `ReturnedQuantity ≥ Quantity` (`P/usp_CUST_SaveCustRentAccountDetail.sql:174`) |

Der Status 0 bis 6 des Originals (`intStatus`) ist für Firma 1 ohne Bedeutung (`P/usp_CUST_SaveCustRentGoods.sql:262`, `:299`, `:390-402`) und entfällt (A-KL-04).

### 3.10 Verweise über Modulgrenzen (nur Ids)

`CustomerId` (Kunde) · `OrderId`, `PositionId` (Auftrag) · `UserId` (Systemverwaltung) in den Tabellen
dieses Entwurfs; Artikel, Etappe, Bereich und Sparte stehen an der Mietkonto-Zeile (`ME`), Bereich, Land
und Kunde des Lagerhauses am Lagerort (`LE`). Dossier- und Rechnungs-Ids kommen nur in Suchen vor und
werden nicht gespeichert.

---

## 4. Regeln und Rechnungen

### 4.1 Lagerorte (Regeln aus `LE`) und Belegung

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-KL-01 | Wählbar für Güter sind Fächer, Container und Liftvans (Arten 4 bis 6), eingelagert, nicht gelöscht, im Sichtbereich – dieselbe Auswahl wie Quelle und Ziel im Lager (`LE` R-L21). Die Oberfläche ruft `SearchLocationOptions(Kinds: [Bin, Container, Liftvan], …)` (`LE` 6.5). | `XW:179-190` (`@intType` 4, `@intType2` 6); `P/usp_WARE_GetWarehouseMappingPath.sql:132-134` |
| R-KL-02 | Pfad nach `LE` R-L10: Namen von der Wurzel her mit «/», je Ebene nach Namen sortiert, bei Fächern «; (OZL)» bzw. «; (ZFL)». | `P/usp_WARE_GetRecursiveWarehouseMapping.sql:154`, `:163`, `:171`; `P/usp_WARE_GetWarehouseMappingPath.sql:128-130` |
| R-KL-03 | Sichtbereich nach `LE` R-L05: Nicht-Administratoren sehen nur Orte unter Lagerhäusern ihres Bereichs. Gilt für die Auswahl und für jeden Ort, den «Speichern» setzt (auf dem Server geprüft; Original nur über die Auswahlliste). | `XW:188`, `:370`; `P/usp_WARE_GetRecursiveWarehouseMapping.sql:143` |
| R-KL-19 | Belegung (neu, `LE` 3.5): Jeder Befehl, der Güter ein-, um- oder auslagert (R-KL-16, R-KL-23 bis R-KL-29), ersetzt in derselben Speicherung die Belegung jedes betroffenen Orts (alter und neuer) über `ILocationOccupancyRepository.ReplaceAsync`: je Gut an diesem Ort eine Zeile mit Kunde, Auftrag und Auftrags-Nr. der Zeile, Artikel der Zeile, Menge = `Balance`, Quelle 2 (Kundenlager), `LegacyGoodsId`. | `LE` 3.5, 8.3 «Occupancy/» |

### 4.2 Mietkonto «Lagermiete»

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-KL-10 | Kundenlager-Aufträge sind nicht gelöschte Aufträge in nicht gelöschten Dossiers mit mindestens einer nicht gelöschten Position der Art «Lagermiete» (`PriceLineKind.WarehouseRent`: Gruppenart 3 mit Kennzeichen). Das Original zeigt nur Aufträge **aktiver** Dossiers (Vorgabe `@IsActive = 1`); der Nachbau zeigt alle und kennzeichnet inaktive Dossiers (A-KL-23). | `P/usp_ORDE_GetOrderListWarehouse.sql:49`, `:154-159`, `:190-193`; `H/src/Helios.Shared/Helios.Shared.Domain/Pricing/PriceLineKind.cs`; `O/Domain/Orders/OrderPosition.cs:53-54` |
| R-KL-11 | Konto zum Auftrag: das Lagermiete-Konto (Art 2) des Kunden des Auftrags; fehlt es, entsteht es mit dem Bereich des Auftrags (Original leer, weil der Kontext keinen Bereich übergibt; Annahme). `ME` führt je Kunde und Art genau ein Konto (`ME` 3.1); das Original sucht das Konto, das schon eine Zeile dieses Auftrags hat, und legt sonst bei jedem Öffnen ein neues an (F-KL-03). | `P/usp_CUST_InitRentAccountCustWarehouse.sql:36`, `:303-312`, `:355-375`; `XW:202-214` |
| R-KL-12 | Je Lagermiete-Position ohne Eintrag in `customer_storage_positions` entstehen eine Mietkonto-Zeile (Menge 0, Rücknahme 0, offen; Artikel, Auftrag, Etappe, Position; Bereich und Sparte des Auftrags, Annahme: die Position führt im Nachbau keinen eigenen Bereich) und der Eintrag Position → Zeile, beide in derselben Speicherung. | `:392-465` |
| R-KL-13 | Buchung «Einlagerung» mit Menge m > 0 (zwei Stellen): `Quantity += m` (`ME` `Deliver`); die erste Buchung setzt den Beginn der Lagermiete auf die Valuta (VK-1). | `P/usp_CUST_SaveCustRentAccountDetail.sql:116-126` |
| R-KL-14 | Buchung «Auslagerung» mit Menge m: erlaubt, wenn 0 < m ≤ `Balance` (`ME` `Return`, Regel `warehouse.rent.quantity_exceeds_balance`); `ReturnedQuantity += m`. Original kappt still auf den Saldo und bucht auch auf einer leeren Zeile (F-KL-05). | `:128-139` |
| R-KL-15 | Jede Buchung schreibt eine Journalzeile der Zeile (Typ, Menge, Valuta, Zeitpunkt, Artikel, Position, Quelle «von Hand») mit dem Text «Einlagerung für Kunde: ‹Kundenname› ‹Buchungstext›» bzw. «Auslagerung für Kunde: …»; ohne Buchungstext ohne Leerzeichen am Ende. | `:112-113`, `:140-172`, `:153` |
| R-KL-16 | Ist die Zeile nach einer Auslagerung ganz zurückgebucht (`ReturnedQuantity ≥ Quantity`), werden alle Güter an Lager, die dieser Zeile zugeordnet sind, ganz ausgelagert – in derselben Speicherung: je Gut eine Journalzeile Typ 2, Menge = `Balance`, von = Lagerort, Valuta der Buchung, Auftrag der Zeile (Original 0), Text «Auslagerung für Kunde: ‹Beschreibung› ‹Buchungstext›» (Original zusätzlich Künstler und Titel); danach Lagerort leer, `ReturnedQuantity` = 0 (R-KL-28); Belegung nach R-KL-19. | `:174-266`, Text `:213` |
| R-KL-17 | Auf geschlossenen Zeilen wird nicht gebucht und nicht eingelagert (`ME` R-07, Regel `warehouse.rent.line_closed`; F-KL-06). | – |
| R-KL-18 | «Konto schliessen» nur für eine offene, «Konto öffnen» nur für eine geschlossene Zeile; der Saldo spielt keine Rolle (Original ohne Bedingung; `ME` R-11 verlangt in der Maske «Mietkonto» Saldo > 0 – Annahme: im Kundenlager wie im Original). In Rechnungen schreibt das Lager nicht (F-KL-20; wie `ME` R-11, R-12). (Gesamtplan G-W07) `RentAccountLine.Close` prüft keinen Saldo; die Bedingung Saldo > 0 prüft nur der Befehl der Maske «Mietkonto». | `XW:964-965`; `P/usp_CUST_RENT_OpenCloseRentAccountDetail.sql:31-88`; `BR:28`, `:70` |

### 4.3 Güter ein-, um- und auslagern (Kundenlager)

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-KL-20 | «Auswahl» bietet die Güter des Kunden des Auftrags an, die nicht an Lager sind, nicht gelöscht, mit Menge > 0; nach Etiketten-Nr. | `P/usp_CUST_GetCustRentGoodsList.sql:114-124`; `XW:296-304` |
| R-KL-21 | «Speichern» verlangt für jede geänderte Zeile einen Lagerort; fehlt einer, wird nichts gespeichert und die Meldung nennt Etiketten-Nr. und Beschreibung. | `BW:557-563` (Meldung «Bei einem oder mehreren Gütern wurde kein Lagerort angegeben …») |
| R-KL-22 | Valuta fragt «Speichern» einmal ab (Vorgabe heute). | `BW:499-508` |
| R-KL-23 | Gut nicht an Lager, Ziel gesetzt → **Einlagerung**: Lagerort = Ziel, Zeile = die gewählte Lagermiete-Zeile, `ReturnedQuantity` = 0, `StoredSince` beim ersten Mal = heute; Journal Typ 1, Menge = `Quantity`, nach = Ziel, Text «Einlagerung: ‹Beschreibung›». | `P/usp_CUST_SaveCustRentGoodsAll.sql:403-471`, `:437`, `:552-605` |
| R-KL-24 | Gut an Lager, Ziel ≠ bisheriger Ort → **Umlagerung**: Lagerort = Ziel; Zeile bleibt; Journal Typ 3, Menge = `Balance` (Original ganze Menge, F-KL-09), von/nach, Text «Umlagerung: ‹Beschreibung›». | `:381-399` |
| R-KL-25 | Gut an Lager, Ziel = bisheriger Ort → keine Bewegung; geändertes Nettogewicht wird nur gespeichert (Original bucht eine zweite Einlagerung, F-KL-08). | `:552-605` |
| R-KL-26 | Nur Güter des Kunden des Auftrags (neu: das Original prüft nicht). | – |
| R-KL-27 | «Buchung» am Gut (nur an Lager; Original auch ohne Lagerort mit Journal ohne Ort, A-KL-22): Menge ganzzahlig (`XW:743`); «Einlagerung» m > 0 → `Quantity += m`, Journal Typ 1 nach = Ort; «Auslagerung» 0 < m ≤ `Balance` → `ReturnedQuantity += m`, Journal Typ 2 von = Ort (Original kappt still auf den Saldo). Text «Einlagerung: / Auslagerung: ‹Beschreibung› ‹Buchungstext›». Der Dialog bietet die Typen 1 und 2 (Liste 1009, F-KL-10); Belegung R-KL-19. | `P/usp_CUST_SaveCustRentGoods.sql:241-369`, Kappung `:282`; `XW:454-456` |
| R-KL-28 | Ist ein Gut danach ganz ausgelagert (`ReturnedQuantity = Quantity`): Lagerort leer, `ReturnedQuantity` = 0; Menge und Zeile bleiben. | `:390-402`; Zeile bleibt für Firma 1: `P/usp_CUST_SaveCustRentGoodsAll.sql:407` |
| R-KL-29 | «Teilauslagerung»: jedes markierte Gut wird mit seinem `Balance` ausgelagert, Valuta heute, alles in einer Speicherung; Benutzer ist der angemeldete (F-KL-11, F-KL-12). | `MW:148-181`; `BW:728`, `:834-846` |

### 4.4 Güter-Stamm (Maske «Güter»)

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-KL-30 | «Neu»: Anzahl n (1 bis 1000) neue Güter des gewählten Kunden; je Gut neue Nr. und nächste Etiketten-Nr. im Bereich Objekt bzw. Kiste; Menge 0, alles übrige leer; sofort gespeichert (Original: die Zeilen entstehen in der Maske und werden erst mit «Speichern» geschrieben, die Nummern sind dann schon verbraucht). | `XG:7-25`, `:313`; `P/usp_CUST_NewCustRentGoods.sql:40-47`, `:122-200` |
| R-KL-31 | Ändern: Beschreibung, Bemerkungen, Eigentümer, Etiketten-Nr., Nettogewicht, Ersteinlagerung jederzeit; **Menge nur, solange das Gut nicht an Lager ist** (Original: solange keine Rücknahme, F-KL-15). | `XG:250-255` |
| R-KL-32 | Löschen (weich) nur, wenn `Balance` = 0; sonst Meldung «Eintrag ist gesperrt!» mit Etiketten-Nr. und Beschreibung. | `MG:317-363` (Prüfung `decSaldo > 0`); `XG:372-374` |
| R-KL-33 | Transfer zu neuem Kunden: nur Güter mit `Balance` = 0; Kunde = Ziel, Zeile leer, Rücknahme 0; die übrigen werden gemeldet (Original übergeht sie still, F-KL-21). | `MG:206-253`, `:230-238` |
| R-KL-34 | Liste je Kunde, auf dem Server gesucht (Etiketten-Nr., Nr., Beschreibung, Eigentümer) und geblättert; sortiert nach Etiketten-Nr., dann Nr. (Annahme). Das Original lädt beim Aktualisieren alle Güter aller Kunden. | `XG:201-208`, `:225-231` |

### 4.5 Korrektur

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-KL-40 | Suche: Güter mit Lagermiete-Zeile; Auftr.-Nr. bestimmt Auftrag und Kunde; Kunde, Bereich und Sparte (der Zeile) schränken ein (im Original wirken Bereich und Sparte nicht, F-KL-16). | `P/usp_CUST_CorrBooking_GetCustRentGoodsList.sql:22-26`, `:44-53`, `:68-76` |
| R-KL-41 | Laden: je Auftrag und Artikel der Zeilen der gewählten Güter Menge, Rücknahme, Saldo; die Güter; je Gut sein Journal. | `P/usp_CUST_CorrBooking_InitRentAccount.sql:103-112`, `:141-283` |
| R-KL-42 | Speichern: nur geänderte Journalzeilen; geändert werden Valuta und Text; Mengen, Orte und Typ nie. Das Gut wird nicht verändert (F-KL-17). | `P/usp_CUST_CorrBooking_SaveCustRentGoodsJournal.sql:155-218` |

### 4.6 Bestand am Stichtag (Druck 1 und 2)

`GoodsStockAtDate.Compute(entries, cutoff)`: Journalzeilen des Guts mit `ValueDate ≤ cutoff`, Menge = Σ(Typ 1: +q;
Typ 2: −q; Typ 3: 0); an Lager, wenn > 0; Lagerort = «nach» bzw. bei Typ 2 «von» der zeitlich letzten
Zeile (`P/usp_CUST_LL_InitRentAccountCustWarehouseByDate.sql:446-500`). Das Original zählt Typ 3 als
Zugang (`:475-478`; F-KL-13). Ohne Stichtag gilt heute (`:47-49`). In den Altdaten steht nach jedem
«Speichern» ohne Ortswechsel eine zweite Einlagerung mit «von» = «nach» (F-KL-08); solche Zeilen (Typ 1
mit gesetztem «von») zählen 0 – das Original zählt sie als Zugang (vermutet, nicht an Daten geprüft;
die Übernahme zählt sie, 7.3).

### 4.7 Rechte und Bereich

| Recht | erlaubt |
|---|---|
| `warehouse.customerstorage.view` | Kundenlager suchen, ansehen, drucken (die Ortsauswahl von `LE` verlangt nur die Anmeldung, `LE` 6.5) |
| `warehouse.customerstorage.edit` | Neu (Konto eröffnen), Buchungen, Auswahl, Speichern, Teilauslagerung, Konto schliessen/öffnen |
| `warehouse.goods.view` · `.edit` · `.delete` | Güter ansehen und drucken · anlegen, ändern, transferieren · löschen |
| `warehouse.goodscorrections.view` · `.edit` | Korrektur laden · speichern |
| `system.administrator` | alle Bereiche (Suche, Lagerorte, Lagerliste); sonst nur der eigene Bereich, auf dem Server geprüft (A-KL-12; Original nur in der Oberfläche: `XW:42`) |

Fehlt `.edit`, ist die Maske lesbar (Original: `getReadonly{Context}` in `XW:448-459`).

### 4.8 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-KL-01 | Das Laden eines Auftrags schreibt: Konto und Zeilen entstehen beim Öffnen, auch beim reinen Ansehen. | `P/usp_CUST_InitRentAccountCustWarehouse.sql:355-375`, `:444-465` | eigener, wiederholbarer Befehl `OpenStorageAccount`; Abfragen schreiben nie |
| F-KL-02 | Eine neue Zeile zeigt beim ersten Laden die Menge der Position, gespeichert wird 0. | `:420` gegenüber `:452-453` | gezeigt wird der gespeicherte Wert |
| F-KL-03 | Ohne Zeile dieses Auftrags entsteht bei jedem Öffnen ein neues, gegebenenfalls leeres Konto. | `:304-312`, `:355-375` | ein Konto je Kunde und Art (`ME` 3.1), angelegt nur, wenn eine Zeile entsteht |
| F-KL-04 | Volles Zurückbuchen der Zeile setzt die Güter auch für Firma 1 auf Status 1 bzw. 3; solche Güter bleiben ohne Lagerort in der Liste, «Buchung» ist für sie gesperrt, und das Speichern setzt den Status nie zurück. | `P/usp_CUST_SaveCustRentAccountDetail.sql:188-193`, `:255-263`, `:567-568`; `XW:454-456`; `P/usp_CUST_SaveCustRentGoodsAll.sql:403-471` | kein Status; Zustand aus Lagerort (3.9) |
| F-KL-05 | «Auslagerung» auf einer Zeile ohne Saldo schreibt eine Journalzeile mit Menge 0 und lagert alle Güter der Zeile aus. | `P/usp_CUST_SaveCustRentAccountDetail.sql:128-139`, `:140`, `:174` | abgelehnt, wenn m > `Balance` (R-KL-14) |
| F-KL-06 | Geschlossene Zeilen nehmen Buchungen an. | `:116-172` (keine Prüfung `IsClosed`) | abgelehnt (R-KL-17) |
| F-KL-07 | Die Etappe steht in der Spalte `intPostOrderTaskID`. | `:149`; `P/usp_WARE_SaveSimpleRemoval.sql:228` | `ME` übernimmt die Spalte nicht (W-Mk-04); die Etappe steht an der Zeile (`TaskId`) |
| F-KL-08 | «Speichern» bucht für jede geänderte Zeile eine Einlagerung, auch wenn nur das Gewicht geändert wurde. | `P/usp_CUST_SaveCustRentGoodsAll.sql:381-399`, `:552-605` | Bewegung nur bei Wechsel des Lagerorts (R-KL-25) |
| F-KL-09 | Umlagerung bucht die ganze Menge statt des Bestands. | `:563` | `Balance` |
| F-KL-10 | Die Typliste 1009 kennt nur 1 und 2; Umlagerungen (Typ 3) zeigen die Journale ohne Text. Die Einzelbuchung würde Typ 3 als Journalzeile ohne Wirkung schreiben, er ist im Dialog aber nicht wählbar (berichtigt: kein Fehler der Buchung). | `TM` (1010, 1011); `XW:972`, `:1064`; `P/usp_CUST_SaveCustRentGoods.sql:317-369` | Journale zeigen «Umlagerung»; Dialog bietet 1 und 2 |
| F-KL-11 | Teilauslagerung bucht mit dem letzten Bearbeiter der Zeile, Sprache fest 2, schreibt die Bemerkungen in den Buchungstext und speichert je Gut einzeln. | `BW:836`, `:844-845`; laut A08 3.2 (`:854-858`) | angemeldeter Benutzer, ohne Bemerkungen, eine Speicherung |
| F-KL-12 | Teilauslagerung findet die Güter über die Etiketten-Nr.; Güter mit gleicher Nummer werden mitgebucht. | `MW:166-173` | über die Id |
| F-KL-13 | Bestand am Stichtag zählt Umlagerungen als Zugang. | `P/usp_CUST_LL_InitRentAccountCustWarehouseByDate.sql:475-478` | Typ 3 zählt 0 (4.6) |
| F-KL-14 | Etiketten-Nr. als `MAX + 1` ohne Sperre: gleichzeitiges Anlegen ergibt doppelte Nummern. | `P/usp_CUST_NewCustRentGoods.sql:40-47`, `:126` | Zähler (3.8) |
| F-KL-15 | Die Menge eines eingelagerten Guts lässt sich in «Güter» ohne Bewegung ändern. | `XG:250-252` | nur ohne Lagerort (R-KL-31) |
| F-KL-16 | Korrektur: Bereich und Sparte werden übergeben, aber nicht ausgewertet. | `P/usp_CUST_CorrBooking_GetCustRentGoodsList.sql:24-25`, `:71-75` | wirken |
| F-KL-17 | Korrektur speichert alle geladenen Journalzeilen und überschreibt die Zollfelder des Guts mit der zuletzt verarbeiteten Zeile. | `XK:109` (`mode="All"`); `P/usp_CUST_CorrBooking_SaveCustRentGoodsJournal.sql:180-218` | nur geänderte Zeilen; Gut unverändert |
| F-KL-18 | Suchfeld «Auftragsdatum» filtert das Datum der Etappe. | `P/usp_ORDE_GetOrderListWarehouse.sql:220-228` (Treffer zeigen `dtmOrderDate`, `:121`) | Verhalten bleibt, Beschriftung «Etappendatum» |
| F-KL-19 | Freitexte der Suche werden ungeprüft in SQL eingesetzt. | `:198`, `:247-274` | parametrisiert (Grundsatz) |
| F-KL-20 | «Konto schliessen» schreibt in Rechnungsperioden und Rechnungspositionen. | `P/usp_CUST_RENT_OpenCloseRentAccountDetail.sql:41-60`, `:73-87` | das Lager schreibt nur sich selbst (Vertrag S-4) |
| F-KL-21 | Transfer übergeht Güter mit Bestand ohne Meldung. | `MG:230` | Meldung |
| F-KL-22 | Güter mit leerem (`NULL`) Verweis auf Zeile oder Zollpapier erscheinen in «Güter» nie (`= ISNULL(@x, Spalte)` ist für `NULL` falsch). | `P/usp_CUST_GetCustRentGoods.sql:122-123` | alle Güter des Kunden; die Übernahme zählt sie |
| F-KL-23 | Liste 12: Der im Dialog gewählte Bereich wird übergeben, aber nicht ausgewertet (Filter auskommentiert); die Liste zeigt immer alle Bereiche. | `BW:3260-3300`; `P/usp_CUST_LL_GetCustomerInWarehouse.sql:60`, `:91-99` | der Bereich filtert, «alle» ohne Filter (A-KL-24) |

### 4.9 Reine, getestete Funktionen (Paket K1, `W/Domain/CustomerStorage/Rules/`)

Namensraum `Helios.Modules.Warehouse.Domain.CustomerStorage.Rules` – getrennt von `LE` (`…Domain.Rules`
mit eigenem `StockAtDate` für den Artikelbestand).

| Funktion | Inhalt | Pflichttests |
|---|---|---|
| `GoodsRules.Place/AddQuantity/Remove` (auf `GoodState`) | R-KL-23 bis R-KL-28 | F-KL-08, F-KL-09, Rest nach Teilmenge, volle Auslagerung setzt Rücknahme 0 |
| `GoodsRules.CanDelete/CanTransfer/CanChangeQuantity` | R-KL-31 bis R-KL-33 | F-KL-15, F-KL-21 |
| `GoodsStockAtDate.Compute(entries, cutoff)` | 4.6 | F-KL-13, Doppel-Einlagerung der Altdaten zählt 0, Stichtag vor erster Buchung, letzte Bewegung bestimmt den Ort |
| `StorageTexts.RentJournal / GoodsJournal` | Texte R-KL-15, R-KL-16, R-KL-23, R-KL-24, R-KL-27 | leerer Buchungstext ohne Leerzeichen am Ende |
| `LabelNumbers.Range(isCrate)` | 1–599'999 bzw. ab 600'000 | Grenzen |

Pfad und Sichtbereich der Orte (R-KL-01 bis R-KL-03) und die Mengenregeln der Lagermiete-Zeile
(R-KL-13, R-KL-14, R-KL-17) prüfen `LE` und `ME` mit ihren Tests; K1 testet zusätzlich VK-1.

---

## 5. Abläufe und Aktionen

Jeder Befehl prüft zuerst Recht und Bereich, liest über Ports, ändert dann nur Daten des Lagers
(Vertrag S-1). Das Lager schreibt in kein anderes Modul.

### 5.1 Kundenlager: Suchen, Öffnen, Neu

- **Suchen** (`SearchStorageOrders`): Felder wie das Original mit drei Änderungen (A-KL-10): «Dossier»
  und «Dossier-Bezeichnung» werden **ein** Auswahlfeld (Suche über `GET project/dossiers/options`),
  Sachbearbeiter und Berater/Vermittler filtern die Zuständigen **des Auftrags** (vom Dossier
  übernommen), Künstler, Objekttitel und Kunden-Referenz entfallen (Fine-Art-Felder; W-KL-09). Ablauf
  im Server: (a) Re.-Nr. → Dossier-Ids über P-W4; (b) Eigentümer und Objekt-Nr. (= Nr. des Guts,
  `:265-270`) → Auftrags-Ids aus den eigenen Gütern über deren Zeilen (höchstens 500, sonst Meldung
  «Zu viele Treffer, bitte einschränken»); (c) P-W1 `SearchRentOrdersAsync` mit allem Übrigen;
  (d) Kundennamen, Dossier-Nummern und «Dossier inaktiv» (A-KL-23) gebündelt über P-W2. Sortiert nach Auftragsdatum absteigend,
  dann Auftrags-Nr. (`:355`); geblättert.
- **Öffnen** (Treffer, Schnellsuche, Sprung mit `recordId` = Auftrag wie `XW:386-410`): die Oberfläche
  ruft `GetStorageOrder`. Meldet die Antwort `MissingLineCount > 0` und hat der Benutzer `.edit`, ruft
  sie `OpenStorageAccount` und lädt neu (Verhalten des Originals ohne F-KL-01). Ohne `.edit` zeigt sie,
  was besteht, mit dem Hinweis «Lagermiete-Konto noch nicht eröffnet».
- **Neu**: derselbe Suchdialog mit dem Titel «Neu – Auftrag wählen», danach `OpenStorageAccount`
  (Original: Auswahlliste aller Lagermiete-Aufträge ohne Filter, `XW:7-13`, `:652`; A-KL-21).
- `OpenStorageAccount(orderId)`: Auftrag über P-W1 (vorhanden, nicht gelöscht, Kunde gesetzt, Bereich
  erlaubt), Lagermiete-Positionen über P-W1, Dossier-Nr. und Artikel (`HasSerialNumbers`) über P-W2;
  ohne Lagermiete-Position Fehler `warehouse.customerstorage.no_warehouse_rent_positions`; dann
  R-KL-11, R-KL-12 mit `RentLineReference` (Auftrag, Etappe, Dossier) und `RentItemSnapshot` (Position,
  Artikel) nach 3.5. Wiederholbar: verletzt eine gleichzeitige Anlage den eindeutigen Index von
  `customer_storage_positions`, scheitert die ganze Speicherung (auch die neue Mietkonto-Zeile); der
  Befehl liest neu und meldet Erfolg.

### 5.2 Buchung Artikel (Lagermiete)

Vorbedingung: Zeile gewählt, `.edit`. Dialog: Menge (Vorgabe 1), Datum (Valuta, Vorgabe heute), Typ
(Einlagerung, Auslagerung), Buchungstext; OK erst mit Typ (`XW:442-444`). Wirkung: R-KL-13 bis
R-KL-17 in einer Speicherung (Zeile nach `ME` 3.5); der Kundenname für den Text kommt über P-W2. Danach lädt die Maske
Zeilen, Güter und Journale neu.

### 5.3 Konto schliessen / öffnen

`SetRentLineClosed(lineId, version, isClosed)` für die gewählte Zeile über `line.Close(RentCloseReason.Manual, now)`
bzw. `line.Reopen()` (`ME` M1); keine weitere Wirkung (R-KL-18).

### 5.4 Auswahl, Lagerort übernehmen, Speichern

1. «Auswahl» öffnet die Tabelle aus `ListSelectableGoods` (R-KL-20); markierte Güter erscheinen in der
   Gütertabelle als «neu», ohne Lagerort (`XW:776-826`). Aktiv, sobald ein Auftrag geladen ist
   (`XW:451-453`).
2. «Lagerort» (Picker über `SearchLocationOptions` aus `LE` 6.5, R-KL-01 bis R-KL-03) und «Übernehmen»
   setzen den Ort aller markierten Zeilen in der Oberfläche (`XW:1052-1054`); einzeln auch in der Zelle.
3. «Speichern» (aktiv mit mindestens einem Gut, `XW:457-459`): Dialog «Datum (Valuta)», dann
   `StoreGoods(orderId, lineId, valueDate, rows)` mit den geänderten und neuen Zeilen. `lineId` ist die
   gewählte Zeile im Reiter «Artikel»; hat der Auftrag nur eine offene Zeile, ist sie vorgewählt; ohne
   Wahl meldet die Oberfläche «Bitte die Lagermiete-Zeile wählen». Wirkung R-KL-21 bis R-KL-26 und
   R-KL-19, alles oder nichts. Bricht der Benutzer den Dialog «Datum (Valuta)» ab, wird nicht
   gespeichert (Original speichert dann mit dem Tagesdatum, `BW:499-508`).

### 5.5 Buchung am Gut

`BookGood(goodId, version, kind, quantity, valueDate, bookingText)`; Dialog Menge (Vorgabe 1), Datum
(Valuta), Typ, Buchungstext; nur für Güter an Lager (R-KL-27, R-KL-28).

### 5.6 Teilauslagerung

Markierte Güter an Lager → `RemoveGoods(orderId, goods)` (R-KL-29, Belegung R-KL-19). Rückfrage
«‹n› Güter auslagern?» (neu). Ungespeicherte Änderungen der Gütertabelle verwirft das Original dabei
still (`MW:161-164`); der Nachbau fragt vorher «Änderungen zuerst speichern?» (A-KL-20).

### 5.7 Drucken (Kundenlager)

Dialog «Liste wählen» mit den vier Listen der Firma 1 (`RD:89-158`), PDF über die Druckgrundlage
(`H/docs/druck/druckgrundlage.md`), Briefkopf über P-W5 mit dem Bereich des Auftrags. Die alten
Berichtsdateien liegen nicht vor; Aufbau aus den Datensätzen der Prozeduren (Annahme, offen 10):

| Nr. | Liste | Inhalt | Original |
|---|---|---|---|
| 1 | Inventarliste ohne Lagerort | Kopf: Dossier, Auftrag, Kunde, Adresse, Stichtag; Lagermiete-Zeilen (Artikel, Saldo); Güter an Lager am Stichtag (Nr., Etiketten-Nr., Beschreibung, Eigentümer, Menge); Anzahl | `BW:2255-2270`, `:2396-2416`; `P/usp_CUST_LL_InitRentAccountCustWarehouse(ByDate).sql` |
| 2 | Inventarliste mit Lagerort | wie 1, dazu Lagerort | `BW:2273-2290` |
| 3 | Kundenlager Lagerjournal und Inventar | wie 2 ohne Stichtag, dazu Journal der Lagermiete und der Güter | `BW:2291-2303` |
| 12 | Kundenlager Lagerliste | Dialog Bereich (Vorgabe eigener) und Lager; gruppiert nach Bereich des Auftrags, sortiert nach Kunde: Lagermiete-Zeilen mit Saldo ≠ 0 (auch geschlossene), ohne Artikel mit Kennzeichen «Lagerbox» (`StorageItem.IsWarehouseBox`): Dossier, Auftrag, Kunde, Artikel, Lagerort (erster Ort eines Guts der Zeile), Menge, Rücknahme, Saldo; mit Lager nur offene Zeilen mit Gütern in diesem Lager. Der gewählte Bereich filtert (im Original wirkungslos, F-KL-23). | `BW:3260-3300`; `P/usp_CUST_LL_GetCustomerInWarehouse.sql:46-149`, `:87-90`, `:101`, `:130` |

### 5.8 Güter

- Kunde wählen (`GET customer/customers/options`); «…» → `openScreen('Customer', { recordId })`
  (`XG:362-366`).
- **Neu** → Dialog Anzahl, «Ist Kiste» → `CreateCustomerGoods` (R-KL-30); die neuen Güter stehen oben
  in der Liste, bereit zum Ausfüllen.
- **Speichern** → `UpdateCustomerGoods` mit allen geänderten Zeilen (R-KL-31; Etiketten-Nr. eindeutig
  je Kunde).
- **Löschen** → `DeleteCustomerGoods` (R-KL-32).
- **Transfer** → Dialog Kunde → `TransferCustomerGoods` (R-KL-33).
- **Drucken** → Güterliste des Kunden in der Sprache seiner Adresse
  (`P/usp_CUST_LL_GetCustRentGoods.sql:32`; Original `KundenGueterListeWF.lst`, `BW:2104-2160`):
  Nr., Etiketten-Nr., Auftrag, Beschreibung, Eigentümer, Menge, Rücknahme, Saldo, Lagerort,
  Ersteinlagerung.

### 5.9 Korrektur

Suchen (Dialog, R-KL-40; Treffer mit Häkchen: Etiketten-Nr., Beschreibung, Saldo – A-KL-19) →
`LoadGoodsCorrection(goodIds)` (R-KL-41) → Valuta oder Text ändern → «Speichern» →
`CorrectGoodsJournal(rows)` (R-KL-42).

### 5.10 Löschen

Im Kundenlager und in der Korrektur gibt es kein Löschen (wie Original, 2.6). Journale werden nie
gelöscht.

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Ports des Kundenlagers (`W/Application/CustomerStorage/Common/Ports/`, Paket K1; Adapter Paket K2)

(Gesamtplan 3.1, 3.2) Es bleiben P-W1 (Kurzname `customer_storage_order_directory`) und P-W4. P-W2 und P-W3 gehen
in den modulweiten Port `IWarehouseNames` auf (Kunden mit `AddressId`, Adressen, Dossiers, Bereich des Benutzers)
und in `IWarehouseItemCatalog` (Artikel mit `HasSerialNumbers`, `IsWarehouseBox`), P-W5 in
`IWarehousePrintLayoutSource`; deren Adapter baut Paket LK. Der Sichtbereich kommt aus `WarehouseAccess.GetScopeAsync`
des Lagers (`ICustomerStorageAccess` entfällt); ohne bekannten Bereich gilt wie im Lager LE R-L05 «nur das Recht
entscheidet» (G-W09).

Eigene Ports mit dem Vorsatz `CustomerStorage` und eigenem Namensraum
`Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports`, damit sie nicht mit den Ports von
`LE` (`IWarehouseNames`, `IWarehouseItemCatalog`, … in `…Application/Common/Ports/`) und `ME` (`IRent…`)
zusammenstossen; die Datensätze heissen `Storage…`.

| Nr. | Port, Datei | Anbieter | Methoden | Adapter ruft | Ersatz-Umsetzung |
|---|---|---|---|---|---|
| P-W1 | `ICustomerStorageOrderDirectory`, `CustomerStorageOrderDirectory.cs` | Auftrag | `SearchRentOrdersAsync(StorageRentOrderCriteria, int page, int pageSize) : Task<Result<PagedResult<StorageRentOrder>>>` · `GetRentOrdersAsync(IReadOnlyCollection<Guid> orderIds) : Task<IReadOnlyList<StorageRentOrder>>` · `ListRentPositionsAsync(IReadOnlyCollection<Guid> orderIds) : Task<IReadOnlyList<StorageRentPosition>>` | `SearchStorageRentOrders`, `ListStorageRentOrders`, `ListStorageRentPositions` (6.2) | Suche: Fehler `integration.customer_storage_order_directory.unavailable` ((Gesamtplan) G-W18); Lesen: leer. Kundenlager nicht benutzbar; Güter und Korrektur schon (ohne Auftrags-Nr.) |
| P-W2 | `ICustomerStorageNames`, `CustomerStorageNames.cs` | Kunde, Adresse, Dossier, Artikel | `GetCustomersAsync(ids) : Task<IReadOnlyList<StorageCustomer>>` · `GetAddressesAsync(ids) : Task<IReadOnlyList<StorageAddress>>` · `GetDossiersAsync(ids) : Task<IReadOnlyList<StorageDossier>>` · `GetItemsAsync(ids, string language) : Task<IReadOnlyList<StorageItem>>` | `ListCustomerOptionsByIds`, `ListAddressOptionsByIds`, `GetDossierSummaries`, `ListItemOptionsByIds` (je höchstens 200 Ids, K-6) | leer: Namen und Nummern leer |
| P-W3 | `ICustomerStorageUserContext`, `CustomerStorageUserContext.cs` | Systemverwaltung | `GetDepartmentIdAsync(Guid userId) : Task<Guid?>` | `GetUserOption` (`UserOptionDto.DepartmentId`; Muster `H/src/Helios.Api/Integration/Quotation/Offers/OfferUserContextAdapter.cs`) | `null`: Nicht-Administratoren sehen nichts |
| P-W4 | `ICustomerStorageInvoiceLookup`, `CustomerStorageInvoiceLookup.cs` | Rechnung | `FindDossierIdsByInvoiceNumberAsync(long? from, long? to, int limit) : Task<Result<IReadOnlyList<Guid>>>` | `FindDossierIdsByInvoiceNumber` (`H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Application/Invoices/InvoiceQueries.cs:41`) | `IsAvailable = false`; Feld «Re.-Nr.» ausgeblendet |
| P-W5 | `ICustomerStoragePrintLayoutSource`, `CustomerStoragePrintLayoutSource.cs` | Dokumente | `GetAsync(Guid? departmentId) : Task<Result<StoragePrintLayout?>>` | `GetEffectivePrintLayout(TemplateId: null, DepartmentId: departmentId)` (Muster `H/src/Helios.Api/Integration/Disposition/AgencyOrderPrintLayoutSourceAdapter.cs`) | `null`: ohne Briefkopf |

Jeder Port trägt zuerst `bool IsAvailable { get; }`, zuletzt `CancellationToken`, und seine
Ersatz-Umsetzung `Unavailable<Port>` in derselben Datei (Vertrag M-2, M-5).

### 6.2 Neue Abfragen im Auftrag (Paket K2, `O/Application/Integration/CustomerStorage/`)

Nur lesen, Anmeldung genügt (keine Beträge, Vertrag M-9), höchstens 200 Ids je Liste. Muster
`O/Application/Integration/Invoicing/OrderInvoicingStore.cs` (Datenzugriff als Schnittstelle in der
Anwendung, Umsetzung in `O/Infrastructure/Persistence/CustomerStorage/`, Registrierung wie
`O/Infrastructure/Persistence/Invoicing/OrderInvoicingRegistration.cs`). Die Ordner `…/Warehouse/` im
Auftrag gehören `LE` (Paket L4). Vorhandenes reicht nicht: `SearchOrders` kennt weder «hat
Lagermiete-Position» noch Nummernbereich, Dossier- oder Kundenlisten (`O/Application/Orders/OrderQueries.cs:21-63`),
`OrderOptionDto` hat keine Adresse und keine Erfassungsangaben (`O/Application/Orders/OrderDtos.cs:126-134`).
Signaturen in 8.3. Nötiger Index: `orders.order_positions (order_id)` gefiltert
`is_warehouse_rent AND NOT is_deleted` (eigene Migration im Schema `orders`).

### 6.3 Vorhandene Abfragen anderer Module (im Code nachgelesen)

| Modul | Abfrage | Wofür |
|---|---|---|
| Kunde | `ListCustomerOptionsByIds` (`…Customer.Application/Customers/CustomerOptionQueries.cs:136`), Oberfläche `GET customer/customers/options` | Name, Nummer (= `intSesamID`), Adresse |
| Adresse | `ListAddressOptionsByIds` (`…Address.Application/Addresses/AddressOptionQueries.cs:142`) | Adresszeile im Kopf (Name, Vorname, Strasse, PLZ, Ort wie `P/usp_CUST_InitRentAccountCustWarehouse.sql:288`) |
| Artikel | `ListItemOptionsByIds(Ids, Language)` (`…Item.Application/Items/ItemBatchQueries.cs:70`) | Bezeichnung, `HasSerialNumbers` (3.5), `IsWarehouseBox` (Liste 12) |
| Dossier | `GetDossierSummaries` (`…Project.Application/DossierIntegration/DossierIntegrationQueries.cs:75`; mit `IsActive`, `IsDeleted`); Oberfläche `GET project/dossiers/options` (`SearchDossierOptions`, `…Project.Application/Dossiers/DossierQueries.cs:221`) | Dossier-Nr.; Auswahlfeld der Suche |
| Systemverwaltung | `GetUserOption`, `ListUserOptions` (`…SystemAdmin.Application/Users/UserOptionQueries.cs`), `ListDepartmentOptions` (`…/Departments/DepartmentQueries.cs:94`) | Bereich des Benutzers; Suchfelder Sachbearbeiter, Berater, Bereich, Sparte |
| Dokumente | `GetEffectivePrintLayout` (`…Document.Application/PrintLayouts/PrintLayoutOptionQueries.cs:68`) | Briefkopf |
| Rechnung | `FindDossierIdsByInvoiceNumber` | Suchfeld «Re.-Nr.» |

Es fehlt nur 6.2.

### 6.4 Was das Kundenlager anbietet

Keine Angebote an andere Module. Die Lagermiete-Zeilen erreichen Rechnung und Dossier über `ME`
(`ListOpenRentPeriods`, `ConfirmRentInvoiced`, `GetDossierRentFacts`; `ME` 6.2), die Ortsauswahl bietet
`LE` (`SearchLocationOptions`, Route `GET api/v1/warehouse/locations/options`; `LE` 6.5). Eine eigene
Ortsauswahl und ein eigenes Angebot «Zeilen der Aufträge» entfallen (sie wären doppelt).

### 6.5 Sprünge

`openScreen('Customer', { recordId })` aus «Güter». Die Maske «Kundenlager» nimmt
`openScreen('CustomerWarehouse', { recordId: orderId })` an (für das Adress-Cockpit, das im Original
die Lagermiete-Aufträge einer Adresse zeigt: `output/sys/XS_SYS_V250_Welti/contexts/Address.resolved.xml:315-321`; dort später).

### 6.6 Andockstellen für WMS, Lager und Mietkonto (nur Beschreibung)

- **Lager (`LE`)**: liefert Orte, Baum, Pfad, Sichtbereich und Ortsauswahl; die Belegung
  `location_occupancies`, aus der `LE` die Kundengüter im Lagerbaum zeigt, hält dieses Kundenlager nach
  (R-KL-19).
- **Mietkonto (`ME`)**: führt Konto, Zeile, Journal, Periodenrechnung (Monatsraster bei `IsWarehouseRent`,
  `ME` 8.3 `RentItemSnapshot.Grid`) und den Adapter P-R10; die Lagermiete-Zeilen dieses Entwurfs sind
  gewöhnliche Zeilen der Art 2 dort.
- **WMS**: 3.2 Punkte 1 bis 5. Der Bereich `Wms` erhält eigene Ports zum Auftrag (Anlegen, Ändern,
  Löschen eines Lagerauftrags samt Positionen, Adressen, Dokumenten), zum Dossier (Monatsdossier) und
  zu den Dokumenten (Lieferschein); Scanner und Portal sprechen eine HTTP-Schnittstelle des Bereichs.

### 6.7 Auswertungen

Die Excel-Mappe «WF, Kunden an Lager» liest `Esp_EXCEL_KundeAnLagerEmail`
(`output/analysis/excel_connections.json:56-61`); Auswertungen folgen eigenem Paket, nicht hier.

---

## 7. Übernahme der Altdaten

### 7.1 Tabellen, Mengen, Befehle

Lagerorte übernimmt `LE` (Befehl `warehouse-locations`, `LE` 7), Konten, Zeilen und Journal des Mietkontos
beider Arten `ME` (Befehle `rent-accounts`, `rent-journal`; Doppelkonten je Kunde und Art legt `ME`
zusammen, `ME` 7.2, 7.4). Dieser Entwurf übernimmt nur die Kundengüter.

| Alt-Tabelle | Zeilen | Ziel | Befehl | Export (`H/tools/Helios.LegacyImport/exports/`) |
|---|---|---|---|---|
| `tblCustRentGoods` | 125'880 (41.9 MB) | `customer_goods` | `customer-goods` | `customer-goods.tblCustRentGoods.sql` |
| `tblCustRentGoodsJournal` | 117'529 (35.4 MB) | `customer_goods_journal` | `customer-goods` | `customer-goods.tblCustRentGoodsJournal.sql` |
| `xst_AutoId` (`GOODS_UNo`) | – | (Gesamtplan) `warehouse_counters`, Schlüssel `goods-unique` | `customer-goods` | `customer-goods.xst_AutoId.sql` (wörtlich dieselbe Abfrage wie `exports/order-number-counters.xst_AutoId.sql`: alle Zeilen, damit jede Fassung von `xst_AutoId.json` gleich ist) |
| Zeilen der Art 2 mit Position (im Nachbau, aus `rent-accounts`) | – | `customer_storage_positions` | `customer-goods` (zweiter Schritt) | – |
| Güter an Lager (im Nachbau, eben übernommen) | – | `location_occupancies` (`LE` 3.5, je Ort ersetzt) | `customer-goods` (dritter Schritt) | – |

**Reihenfolge:** nach `departments`, `countries`, `customers`, `items`, `identity`, `orders`,
`order-tasks`, `order-positions`, `warehouse-locations` (`LE`), `rent-accounts` (`ME`); dann
`customer-goods`. Der dritte Schritt ersetzt die Belegung aus `warehouse-occupancy` (`LE` 7; (Gesamtplan) entfällt, dieser Schritt ist
die einzige Quelle) durch die
aus den übernommenen Gütern (R-KL-19). Der Befehl kennt `--dry-run` und schreibt
`customer-goods-report.json` wie die übrigen (`H/tools/Helios.LegacyImport/Program.cs:62-73`); die
Dateien werden gestreamt (`JsonSerializer.DeserializeAsyncEnumerable`, wie
`H/tools/Helios.LegacyImport/OrderImportSupport.cs:917`). Wiederholbar: ein zweiter Lauf ändert keine
schon übernommene Zeile (Schlüssel `LegacyId`), übernimmt nur fehlende. Umfang: alle Güter und das
ganze Güterjournal (zusammen 77 MB; Bestände am Stichtag und Ersteinlagerung brauchen die ganze
Geschichte; Annahme, 10).

**Dateinamen der Exporte:** `scripts/20_export_masterdata.py` schreibt jede Abfrage nach
`output/export/masterdata/<Tabelle>.json` – nach der Tabelle, nicht nach dem Befehl
(`scripts/20_export_masterdata.py:4-8`, `:98`). `LE` exportiert für `warehouse-occupancy` ebenfalls
`tblCustRentGoods` in dieselbe Datei. Damit sich die Exporte nicht gegenseitig verderben, muss
`warehouse-occupancy.tblCustRentGoods.sql` entfallen (seine Belegung entsteht hier neu) oder wörtlich
die Abfrage aus 7.2 sein (Koordinator); (Gesamtplan G-W04) entschieden: `warehouse-occupancy` entfällt samt Export.
`customer-goods` prüft beim Lesen, ob alle Spalten aus 7.2
vorhanden sind, und bricht sonst mit «tblCustRentGoods.json stammt nicht aus dem Export customer-goods» ab.

### 7.2 Export-Abfragen (nur lesend; feste Spaltenliste – das Export-Script lehnt `SELECT *` ab, `scripts/20_export_masterdata.py:40-41`)

Die Abfragen liefern auch gelöschte Zeilen (`dbStatus = 'D'`) und die Firma; die Übernahme wählt die
Firma des Mandanten. Erfasser und Bearbeiter mit Namen wie `exports/order-position-reports.tblPostOrderDetail.sql`.

```sql
-- customer-goods.tblCustRentGoods.sql: alle Spalten der Tabelle (T/tblCustRentGoods.sql:8-66).
SELECT G.intCustGoodsID, G.intRentAccountDID, G.intMappingID, G.intStatus, G.intCustomerID, G.intCustomsID,
    G.intUniqueNo, G.intLabelNo, G.strDescription, G.strRemarks, G.decQty, G.decQtyReturned, G.strOwner,
    G.strArtist, G.strObjectTitle, G.intObjectType, G.intFinishingType, G.decValue, G.decValueCustom,
    G.intCurrencyID, G.IsInsuranceInternal, G.decHeight, G.decWidth, G.decDepth, G.strCustomerRef,
    G.strTransportRef, G.strOldStockNo, G.strOldLabelNo, G.strPackageType, G.strCreationYear, G.strOldMeasure,
    G.strFinishingType, G.dtmDateEntered, G.strCustomsNoIN, G.strCustomsNoOUT, G.decWeight, G.intCountryIDIN,
    G.intCountryIDOUT, G.intOrderTaskID, G.strCustomOfficeIN, G.strCustomOfficeOUT, G.dtmCustomsNoIN,
    G.dtmCustomsNoOUT, G.IsSwissExportGoods, G.decWeightNet, G.strReserve1, G.strReserve2, G.strReserve3,
    G.strReserve4, G.strReserve5, G.intOZLorZFL, G.dtmOZLZFLvalDate, G.intCompanyID, G.dbStatus,
    G.intCreatedBy, CU.strUserName AS strCreatedByName, G.dtmCreatedDate,
    G.intUpdatedBy, UU.strUserName AS strUpdatedByName, G.dtmUpdatedDate
FROM dbo.tblCustRentGoods AS G
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = G.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = G.intUpdatedBy
ORDER BY G.intCustGoodsID;

-- customer-goods.tblCustRentGoodsJournal.sql: alle Spalten (T/tblCustRentGoodsJournal.sql:8-40).
SELECT J.intGoodsJournalID, J.intCustGoodsID, J.intOrderID, J.intOrderTaskID, J.intMoveType, J.intStatus,
    J.decQty, J.strText, J.dtmValDate, J.dtmMoveDate, J.dtmMoveTime, J.intMappingIDFrom, J.intMappingIDTo,
    J.intUserID, J.intCustomerID, J.strCustomsNo, J.decValueCustom, J.strCustomRemark, J.decWeight,
    J.intCountryID, J.strPackageType, J.strCustomOffice, J.dtmCustomsNo, J.decWeightNet, J.intOZLorZFLIN,
    J.intOZLorZFLOUT, J.intCompanyID, J.dbStatus,
    J.intCreatedBy, CU.strUserName AS strCreatedByName, J.dtmCreatedDate,
    J.intUpdatedBy, UU.strUserName AS strUpdatedByName, J.dtmUpdatedDate
FROM dbo.tblCustRentGoodsJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intCustGoodsID, J.intGoodsJournalID;

-- customer-goods.xst_AutoId.sql (alle Zeilen; gelesen wird GOODS_UNo, P/usp_CUST_NewCustRentGoods.sql:125)
SELECT A.strTableName, A.intTableId FROM dbo.xst_AutoId AS A ORDER BY A.strTableName;
```

### 7.3 Zuordnung der alten Schlüssel und Umsetzungen

| Alt | Neu | Regel |
|---|---|---|
| `intCompanyID` | – | nur die Firma des Mandanten; andere gezählt |
| `dbStatus = 'D'` | `IsDeleted = true` | übernommen, damit Nummern und Journale erhalten bleiben |
| `intCustomerID` | Kunde (`LegacyId`) | fehlt der Kunde: Gut samt Journal nicht übernommen, Bericht mit altem Schlüssel |
| `intMappingID` des Guts, `intMappingIDFrom/To` | `LocationId`, `FromLocationId`, `ToLocationId` über `StorageLocation.LegacyMappingId` (`LE`) | 0 → leer; unbekannt → leer, Bericht; ein Gut mit Saldo > 0 ohne gültigen Ort wird als «an Lager ohne Lagerort» gemeldet |
| `intRentAccountDID` des Guts | `RentAccountLineId` über `RentAccountLine.LegacyId` (`ME`) | 0, `NULL` oder unbekannt → leer; Bericht zählt |
| `intOrderID` der Journalzeile | `OrderId` (`LegacyId` des Auftrags) | 0, gelöscht oder nicht übernommen → leer; Bericht zählt |
| `dtmDateEntered`, `dtmValDate` = 01.01.1900 | leer bzw. Datum von `dtmMoveDate` | Bericht zählt |
| `dtmMoveDate` + `dtmMoveTime` | `MovedAt` | Ortszeit Schweiz |
| `intUserID` | Benutzer (`LegacyId`) | unbekannt → leer |
| Fine-Art- und Zollfelder | `FineArtDetails` (`jsonb`, nur nicht leere Werte) | Bericht: Anzahl Güter und Journalzeilen mit Werten je Feld (Entscheidgrundlage W-KL-02, W-KL-09) |
| `intStatus` 1/3 bei leerem Lagerort (F-KL-04) | Gut «nicht an Lager», `ReturnedQuantity` = 0 | Bericht zählt |
| `intMoveType` 1 mit `intMappingIDFrom` ≠ 0 (Doppel-Einlagerung, F-KL-08) | übernommen wie gespeichert | Bericht zählt (4.6 wertet sie mit 0) |
| `intMoveType` 5–7 | übernommen wie gespeichert | Bericht zählt |
| `intUniqueNo` doppelt | erste Zeile behält die Nummer, weitere erhalten neue | Bericht nennt alt und neu |
| `intLabelNo` doppelt je Kunde | bleibt | Bericht |
| `intCustomsID` ≠ 0 | verworfen (keine Zollpapiere) | Bericht zählt (erwartet 0) |
| `intRentAccountDID` oder `intCustomsID` = `NULL` | übernommen (F-KL-22) | Bericht zählt |
| Zeilen der Art 2 mit `PositionId` (`rent_account_lines`) | `CustomerStoragePosition` | je Position die Zeile mit dem höchsten `LegacyId`; die übrigen bleiben ohne Eintrag und behalten ihre Werte; Bericht |

Berichte nennen nur alte Schlüssel, keine Namen.

### 7.4 Nicht übernommen

| Was | Grund |
|---|---|
| `tblCustoms`, `tblCustRentGoodsInventory`, `…Detail`, `…Journal`, `tblCustRentGoodsJournalFailure`, `tblCustRentGoods_Audit`, `tblWarehouseBox`, `tblWarehouseBoxJournal` | 0 Zeilen (Befundlage) |
| Lagerorte, Artikelbestand | `LE` 7 ((Gesamtplan G-W04) die Belegung entsteht nur hier, Schritt 3 von `customer-goods`) |
| Mietkonto beider Arten, `tblCustRentAccountJournal_Tmp`, `xst_trtCustRentHistory*` | `ME` 7.1, 7.5 |
| Belegungsfelder `decVolumeOccupied`, `decTotalOccupied`, `decTotalAvailable`, `intTotalBins`, `intTotalRacks` | ohne Schreiber (laut A16 2.10; `LE` R-L08) |
| alle Daten der WMS-Datenbank | Entwurf WMS |

---

## 8. Baupakete

### 8.0 Abgleich mit `LE` und `ME` (verbindlich)

(Gesamtplan 4) Der Hinweis an den Koordinator unten ist im Gesamtplan entschieden: Ordner je Bereich und Teil
(Gesamtplan 1.2); Pakete neu geschnitten: K1 → KK (W2, ohne VK-1, ohne P-W2, P-W3, P-W5, ohne eigene Zählertabelle),
Auftragsteil von K2 → LZ (W2, zusammen mit dem Lager, weil beide Indizes in `OrderTaskConfigurations.cs` stehen),
Adapter von K2 und K6 → KV (W3), K3 → KS (W3), K4 → KG (W3), K5 → KO (W4). Lesespeicher in
`W/Infrastructure/CustomerStorage/<Teil>/` statt `…/Persistence/CustomerStorage/Reads/`, Controller in
`W/Api/CustomerStorage/<Teil>/`; der Host ruft `AddWarehouseCustomerStorageIntegration()` aus
`WarehouseIntegrationRegistration.cs` auf, nicht aus `IntegrationRegistration.cs`.

- **Voraussetzung:** Alle Pakete programmieren gegen die Signaturen von `LE` 8.3 (Paket L1:
  `StorageLocationId`, `StorageLocationKind`, `LocationTree`, `IWarehouseTreeReader`, `LocationRules`,
  `WarehouseScope`, `LocationOccupancy`, `ILocationOccupancyRepository`) und `ME` 8.3 (Paket M1:
  Rental-Domäne und Repositories, 3.5). Zusammengeführt wird dieser Entwurf **nach** L1 und M1. Die
  Ortsauswahl der Oberfläche braucht `SearchLocationOptions` (L2), die Übernahme die Befehle
  `warehouse-locations` (L6) und `rent-accounts` (M6).
- **Keine Datei von `LE` oder `ME`** wird angelegt oder geändert, ausser der benannten Änderung VK-1 in
  `W/Domain/Rental/RentAccountLine.cs` (Paket K1, nach dem Zusammenführen von M1).
- **Hinweis an den Koordinator** (Überschneidungen zwischen den drei Entwürfen, hier nicht lösbar):
  `LE` L1 beansprucht ganz `…Domain/**`, `…Infrastructure/Persistence/**` und `…Application/Common/**`,
  `ME` M1 darin `…/Rental/**` und `…/Common/Ports/Rent*.cs`, `ME` M5 ganz
  `H/src/Helios.Api/Integration/Warehouse/**` (wo `LE` `Core/`, `Orders/`, `Printing/` anlegt). Die
  Ansprüche sind auf Unterordner zu verengen; dieser Entwurf bleibt ganz in Ordnern `CustomerStorage`
  (8.1). Dazu die Exportdatei `tblCustRentGoods.json` (7.1).

### 8.1 Übersicht

Sechs Pakete; alle beginnen gleichzeitig und programmieren gegen die Signaturen in 8.2 bis 8.7.

| Nr. | Paket | Eigene Ordner und Dateien | Voraussetzung |
|---|---|---|---|
| K1 | **Fundament:** Domäne `CustomerStorage` (Ids, Aufzählungen, `CustomerGood`, `GoodsJournalEntry`, `CustomerStoragePosition`, Regeln 4.9, Repository-Schnittstellen), VK-1, Ports P-W1 bis P-W5 mit Ersatz, Rechte, Fehler, Sichtbereich, Persistenz (Konfigurationen, Repositories, Zähler), Migration | `W/Domain/CustomerStorage/**`, `W/Application/CustomerStorage/Common/**`, `W/Infrastructure/Persistence/CustomerStorage/**` ohne `Reads/`, `TW/CustomerStorage/Domain/**`, `TW/CustomerStorage/Persistence/**`; benannt `W/Domain/Rental/RentAccountLine.cs` (nur VK-1) | L1, M1 zusammengeführt |
| K2 | **Zulieferung Auftrag und Adapter:** Abfragen 6.2 im Auftrag; Adapter P-W1 bis P-W5 im Host | `O/Application/Integration/CustomerStorage/**`, `O/Infrastructure/Persistence/CustomerStorage/**`, `H/tests/Helios.Modules.Order.Tests/Integration/CustomerStorage/**`, `H/src/Helios.Api/Integration/Warehouse/CustomerStorage/**`, `H/tests/Helios.Api.Tests/Integration/Warehouse/CustomerStorage/**` | Signaturen K1 (Ports) |
| K3 | **Kundenlager (Server):** Suche, Öffnen, Laden, Buchungen, Schliessen, Speichern, Teilauslagerung, Belegung, Listen 1–3 und 12 | `W/Application/CustomerStorage/Storage/**`, `W/Infrastructure/Persistence/CustomerStorage/Reads/StorageReadStore.cs`, `…/Reads/StorageReadsRegistration.cs`, `W/Api/CustomerStorageController.cs`, `TW/CustomerStorage/Storage/**` | Signaturen K1, `LE` L1, `ME` M1 |
| K4 | **Güter und Korrektur (Server):** Liste, Neu, Ändern, Löschen, Transfer, Güterliste; Korrektur | `W/Application/CustomerStorage/Goods/**`, `W/Application/CustomerStorage/Corrections/**`, `…/Reads/GoodsReadStore.cs`, `…/Reads/CorrectionReadStore.cs`, `…/Reads/GoodsReadsRegistration.cs`, `W/Api/CustomerGoodsController.cs`, `W/Api/GoodsCorrectionsController.cs`, `TW/CustomerStorage/Goods/**`, `TW/CustomerStorage/Corrections/**` | Signaturen K1 |
| K5 | **Oberfläche** der drei Masken | `H/web/src/features/warehouse/customer-storage/**` | Routen und Datensätze 8.4, 8.5; Route `LE` 6.5 |
| K6 | **Übernahme:** ein Befehl, drei Exporte | `H/tools/Helios.LegacyImport/CustomerGoodsImport.cs`, `CustomerGoodsImportSupport.cs`, `H/tools/Helios.LegacyImport/exports/customer-goods.{tblCustRentGoods,tblCustRentGoodsJournal,xst_AutoId}.sql` | Signaturen K1; Befehle `warehouse-locations`, `rent-accounts` |

`…/Reads/` steht für `W/Infrastructure/Persistence/CustomerStorage/Reads/`. Bei weniger Agenten:
5 → K1 · K2+K6 · K3 · K4 · K5; 4 → K1+K2 · K3 · K4+K6 · K5; 3 → K1+K2+K6 · K3+K4 · K5.

**Zuerst** zusammengeführt wird K1 (mit der Migration), dann K2 und K6. **Erster nutzbarer Stand:**
K1 + K2 + K3 + K5 (Kundenlager) mit den Altdaten aus `warehouse-locations`, `rent-accounts`,
`customer-goods`. **Zweiter Stand:** + K4 + K5 (Güter, Korrektur) und die Listen. Hinweis aus
`_auftrag-bau.md` (Welle 2): beim ersten Controller des Moduls antwortet der Host 404, bis die
Anwendungsteile neu erzeugt sind.

**Gemeinsame Dateien** ändert kein Paket; die Zeilen stehen im Bericht:

| Datei | Zeile | Paket |
|---|---|---|
| `W/Infrastructure/DependencyInjection.cs` | `services.AddCustomerStorageFoundation();` · `services.AddCustomerStorageScreenReads();` · `services.AddCustomerGoodsReads();` | K1 · K3 · K4 |
| `O/Infrastructure/DependencyInjection.cs` | `services.AddOrderCustomerStorage();` | K2 |
| (Gesamtplan) `H/src/Helios.Api/Integration/Warehouse/WarehouseIntegrationRegistration.cs` | `services.AddWarehouseCustomerStorageIntegration();` | K2 → KV |
| `…SystemAdmin.Application/Navigation/MenuCatalog.cs` (`PermissionPrefixes`, `:35-77`) | `["CustomerWarehouse"] = "warehouse.customerstorage",` · `["CustomerGoods"] = "warehouse.goods",` · `["CustomerGoodsCorrBooking"] = "warehouse.goodscorrections",` | K1 |
| `H/web/src/app/screens.tsx` | `['CustomerWarehouse', { component: CustomerWarehousePage }],` · `['CustomerGoods', { component: CustomerGoodsPage }],` · `['CustomerGoodsCorrBooking', { component: GoodsCorrectionPage }],` | K5 |
| `H/tools/Helios.LegacyImport/Program.cs` | `[CustomerGoodsImport.Command] = ("customer-goods-report.json", CustomerGoodsImport.RunAsync),` in `tableImports` (`:62-73`) und `customer-goods` in der Befehlsliste der Hilfe (`:55`) | K6 |
| `TW/Helios.Modules.Warehouse.Tests.csproj` | Projektverweis auf `…Warehouse.Infrastructure` (heute nur Domain und Application), falls L1 ihn nicht schon setzt ((Gesamtplan G-W24) setzt der Koordinator vor W1) | K1 |
| Migration Schema `warehouse` | `AddCustomerStorage`: Tabellen 3.3, Indizes 3.7 – nach den Migrationen von L1 und M1 | K1 |
| Migration Schema `orders` | Index 6.2 | K2 |

### 8.2 Signaturen K1 (Fundament)

Namensräume `Helios.Modules.Warehouse.Domain.CustomerStorage(.Rules)`,
`Helios.Modules.Warehouse.Application.CustomerStorage.Common(.Ports)`. Stil der Entitäten wie
`O/Domain/Feedback/OrderPositionReport.cs` (privater Konstruktor, Fabrik, Regeln als `Result`).
`StorageLocationId` kommt aus `LE` (`Helios.Modules.Warehouse.Domain.Locations`), `RentAccountLineId`
aus `ME` (`Helios.Modules.Warehouse.Domain.Rental`).

```csharp
// W/Domain/CustomerStorage/CustomerStorageIds.cs – Muster O/Domain/Orders/OrderIds.cs (IGuidStronglyTypedId, UUID v7)
public readonly record struct CustomerGoodId(Guid Value) : IGuidStronglyTypedId<CustomerGoodId>;
public readonly record struct GoodsJournalEntryId(Guid Value) : IGuidStronglyTypedId<GoodsJournalEntryId>;
public readonly record struct CustomerStoragePositionId(Guid Value) : IGuidStronglyTypedId<CustomerStoragePositionId>;

// W/Domain/CustomerStorage/CustomerStorageValues.cs
public enum GoodsMovement { StoreIn = 1, Remove = 2, Relocate = 3 }
public enum GoodsBookingKind { StoreIn = 1, Remove = 2 }                   // Dialog «Buchung» am Gut

// W/Domain/CustomerStorage/CustomerGood.cs
public sealed class CustomerGood : AuditableEntity<CustomerGoodId>
{
    public Guid CustomerId { get; }  public int UniqueNumber { get; }  public int? LabelNumber { get; }  public bool IsCrate { get; }
    public string Description { get; }  public string Remarks { get; }  public string Owner { get; }
    public decimal Quantity { get; }  public decimal ReturnedQuantity { get; }  public decimal NetWeight { get; }
    public DateOnly? StoredSince { get; }  public StorageLocationId? LocationId { get; }  public RentAccountLineId? RentAccountLineId { get; }
    public string? FineArtDetails { get; }  public int? LegacyId { get; }                       // Version: geerbt (AggregateRoot)
    public bool IsStored => LocationId is not null;
    public decimal Balance => IsStored ? Quantity - ReturnedQuantity : 0m;
    public static CustomerGood Create(Guid customerId, int uniqueNumber, int labelNumber, bool isCrate);                 // R-KL-30
    public Result Update(CustomerGoodData data);                                                                          // R-KL-31
    public Result<GoodsMovementResult> Place(StorageLocationId target, RentAccountLineId line, DateOnly today);          // R-KL-23 bis 25
    public Result<GoodsMovementResult> AddQuantity(decimal quantity);                                                    // R-KL-27
    public Result<GoodsMovementResult> Remove(decimal quantity);                                                         // R-KL-16, R-KL-27 bis 29
    public Result SetNetWeight(decimal netWeight);
    public Result TransferTo(Guid customerId);                                                                           // R-KL-33
    public Result EnsureDeletable();                                                                                     // R-KL-32
    public static CustomerGood Import(CustomerGoodImportData data);
}
public sealed record CustomerGoodData(string Description, string Remarks, string Owner, int? LabelNumber, decimal Quantity,
    decimal NetWeight, DateOnly? StoredSince);
public sealed record GoodsMovementResult(GoodsMovement? Movement, decimal JournalQuantity, StorageLocationId? From,
    StorageLocationId? To, bool IsFullyRemoved);                                    // Movement null = keine Bewegung (R-KL-25)

// W/Domain/CustomerStorage/GoodsJournalEntry.cs
public sealed class GoodsJournalEntry : AuditableEntity<GoodsJournalEntryId>
{
    public CustomerGoodId GoodId { get; }  public Guid? OrderId { get; }  public Guid? CustomerId { get; }  public Guid? UserId { get; }
    public int Movement { get; }  public decimal Quantity { get; }  public string Text { get; }  public DateOnly ValueDate { get; }
    public DateTimeOffset MovedAt { get; }  public StorageLocationId? FromLocationId { get; }  public StorageLocationId? ToLocationId { get; }
    public string? FineArtDetails { get; }  public int? LegacyId { get; }
    public static GoodsJournalEntry Record(CustomerGood good, Guid? orderId, GoodsMovementResult movement, string text,
        DateOnly valueDate, DateTimeOffset movedAt, Guid? userId);
    public Result Correct(DateOnly valueDate, string text);                                                              // R-KL-42
    public static GoodsJournalEntry Import(CustomerGoodId goodId, GoodsJournalImportData data);
}
// CustomerGoodImportData, GoodsJournalImportData: Datensätze mit allen Feldern aus 3.6 (ohne Id und Verweis auf das
// Elternteil), legt K1 fest; K6 füllt sie.

// W/Domain/CustomerStorage/CustomerStoragePosition.cs
public sealed class CustomerStoragePosition : AuditableEntity<CustomerStoragePositionId>
{
    public Guid PositionId { get; }  public Guid OrderId { get; }  public RentAccountLineId LineId { get; }
    public static CustomerStoragePosition Link(Guid positionId, Guid orderId, RentAccountLineId lineId);                 // R-KL-12, Übernahme
}

// W/Domain/CustomerStorage/Rules/*.cs – reine Funktionen 4.9 (static, ohne Abhängigkeiten). Die Zustandstypen
// (GoodState, StoragePosition, GoodsMovementEntry) legt K1 fest; K3 und K4 rufen die Methoden der Entitäten und GoodsStockAtDate.
public static class GoodsRules { /* Place, AddQuantity, Remove, CanDelete, CanTransfer, CanChangeQuantity – auf GoodState */ }
public static class GoodsStockAtDate { public static StoragePosition Compute(IEnumerable<GoodsMovementEntry> entries, DateOnly cutoff); }
public static class StorageTexts { public static string RentJournal(RentMoveType m, string customerName, string? bookingText);
                                   public static string GoodsJournal(GoodsMovement m, string description, string? bookingText, bool forCustomer); }
                                   // forCustomer: «Auslagerung für Kunde: …» bei der Auslagerung über die Zeile (R-KL-16), sonst «Auslagerung: …»
public static class LabelNumbers { public const int CrateStart = 600_000; public static (int From, int To) Range(bool isCrate); }

// Repositories (W/Domain/CustomerStorage/I…Repository.cs); Umsetzung W/Infrastructure/Persistence/CustomerStorage/. Jedes erbt
// IRepository<T, TId> (H/src/Helios.Shared/Helios.Shared.Domain/Abstractions/IRepository.cs: GetByIdAsync, AddAsync, Update,
// Remove = weiches Löschen, ExistsAsync); hier nur, was dazukommt.
public interface ICustomerGoodRepository : IRepository<CustomerGood, CustomerGoodId>
{
    Task<IReadOnlyList<CustomerGood>> FindManyAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct);
    Task<IReadOnlyList<CustomerGood>> ListStoredByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct);
    Task<IReadOnlyList<CustomerGood>> ListStoredAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct);   // R-KL-19
    Task<bool> LabelInUseAsync(Guid customerId, int labelNumber, CustomerGoodId? except, CancellationToken ct);
}
public interface IGoodsJournalRepository : IRepository<GoodsJournalEntry, GoodsJournalEntryId>
{
    Task<IReadOnlyList<GoodsJournalEntry>> FindManyAsync(IReadOnlyCollection<GoodsJournalEntryId> ids, CancellationToken ct);
}
public interface ICustomerStoragePositionRepository : IRepository<CustomerStoragePosition, CustomerStoragePositionId>
{
    Task<IReadOnlyList<CustomerStoragePosition>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
    Task<IReadOnlyList<CustomerStoragePosition>> ListByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct);
}
public interface IGoodsNumberAllocator { Task<IReadOnlyList<int>> NextUniqueNumbersAsync(int count, CancellationToken ct);
                                         Task<IReadOnlyList<int>> NextLabelNumbersAsync(Guid customerId, bool isCrate, int count, CancellationToken ct); }

// VK-1, W/Domain/Rental/RentAccountLine.cs (ME M1; (Gesamtplan) gebaut von Paket MK): in Deliver(…) zusätzlich
//   if (IsWarehouseRent && Entries.Count == 0) EnteredAt = Beginn des Tages valueDate in Europe/Zurich;
```

```csharp
// W/Application/CustomerStorage/Common/CustomerStoragePermissions.cs (Muster …Disposition.Application/Common/DispositionPermissions.cs;
// eigener Name, weil LE L1 WarehousePermissions anlegt)
public static class CustomerStoragePermissions
{
    public const string StoragePrefix = "warehouse.customerstorage", StorageView = StoragePrefix + ".view", StorageEdit = StoragePrefix + ".edit";
    public const string GoodsPrefix = "warehouse.goods", GoodsView = GoodsPrefix + ".view", GoodsEdit = GoodsPrefix + ".edit",
        GoodsDelete = GoodsPrefix + ".delete";
    public const string CorrectionsPrefix = "warehouse.goodscorrections", CorrectionsView = CorrectionsPrefix + ".view",
        CorrectionsEdit = CorrectionsPrefix + ".edit";
    public const string Administrator = "system.administrator";
    public static Result EnsurePermission(ICurrentUser user, string permission);
}
// W/Application/CustomerStorage/Common/CustomerStorageAccess.cs: Sichtbereich nach LE R-L05 aus P-W3 und dem Recht Administrator
// (Gesamtplan G-W09) ICustomerStorageAccess entfällt: WarehouseAccess.GetScopeAsync(ICurrentUser, IWarehouseNames, ct) aus LE L1 (Paket LK)
// W/Application/CustomerStorage/Common/CustomerStorageErrors.cs: Regelnamen «warehouse.customerstorage.<regel>»,
//   «warehouse.goods.<regel>», «warehouse.goodscorrections.<regel>» (4.x, 5.1–5.9), deutsche Meldungen
// W/Application/CustomerStorage/Common/StorageLocations.cs: einmal je Anfrage der Baum (IWarehouseTreeReader, LE L1);
//   Pfad (PathOf + LocationRules.SelectionPath), Sichtbarkeit (scope.CanSee), «(gelöscht)» für unbekannte Ids
public interface IStorageLocations { Task<StorageLocationView> GetAsync(CancellationToken ct); }
public sealed class StorageLocationView { public string PathOf(StorageLocationId? id); public bool IsSelectable(StorageLocationId id, WarehouseScope scope);
                                          public Guid? WarehouseDepartmentOf(StorageLocationId id); }
// W/Application/CustomerStorage/Common/OccupancyWriter.cs: R-KL-19 (ListStoredAtAsync → LocationOccupancy.Create → ReplaceAsync)
public interface IOccupancyWriter { Task ReplaceAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct); }
public sealed record CustomerStoragePdf(byte[] Content, string FileName, int PageCount);   // wie DispositionListPdf
public sealed record GoodVersion(Guid GoodId, uint ExpectedVersion);                       // K3 RemoveGoods, K4 Delete/Transfer

// W/Application/CustomerStorage/Common/Ports/*.cs – Datensätze der Ports (6.1); (Gesamtplan 3.1) StorageCustomer, StorageAddress,
//   StorageDossier, StorageItem und StoragePrintLayout entfallen (WarehouseCustomer, WarehouseAddress, WarehouseDossier,
//   WarehouseItem, WarehousePrintLayout)
public sealed record StorageRentOrderCriteria(Guid? DepartmentId, Guid? BranchId, int? OrderNumberFrom, int? OrderNumberTo,
    DateOnly? TaskDateFrom, DateOnly? TaskDateTo, string? Title, IReadOnlyList<Guid>? DossierIds, IReadOnlyList<Guid>? CustomerIds,
    Guid? ResponsibleUserId, Guid? ExternalUserId, IReadOnlyList<Guid>? OrderIds);
public sealed record StorageRentOrder(Guid Id, int Number, string Title, DateOnly OrderDate, Guid DepartmentId, Guid? BranchId,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? DossierId, string CreatedBy, DateTimeOffset CreatedAt, string? ModifiedBy,
    DateTimeOffset? ModifiedAt, bool IsDeleted);
public sealed record StorageRentPosition(Guid PositionId, Guid OrderId, Guid TaskId, int TaskNumber, Guid? SchedulingDepartmentId,
    Guid ItemId, string ItemNumber, string ItemName, int GroupTypeNumber, bool IsWarehouseRent, decimal Quantity, bool IsDeleted);
public sealed record StorageCustomer(Guid Id, int Number, string Name, Guid? AddressId);
public sealed record StorageAddress(Guid Id, string Line, string Language);        // «Name Vorname Strasse Nr PLZ Ort»
public sealed record StorageDossier(Guid Id, long? Number, bool IsActive, bool IsDeleted);
public sealed record StorageItem(Guid Id, string Number, string Name, bool HasSerialNumbers, bool IsWarehouseBox);
public sealed record StoragePrintLayout(string Name, PrintPageSetup Page, PrintLetterhead Letterhead) { public PrintDocument ApplyTo(PrintDocument d); }

// W/Infrastructure/Persistence/CustomerStorage/CustomerStorageFoundationRegistration.cs
public static IServiceCollection AddCustomerStorageFoundation(this IServiceCollection services); // Repositories, Zähler, IStorageLocations,
//   IOccupancyWriter, TryAddScoped der (Gesamtplan) zwei Ersatz-Umsetzungen (P-W1, P-W4)
```

### 8.3 Signaturen K2 (Auftrag und Adapter)

```csharp
// O/Application/Integration/CustomerStorage/StorageRentOrderQueries.cs – Namensraum Helios.Modules.Order.Application.Integration.CustomerStorage
public sealed record SearchStorageRentOrders : IQuery<PagedResult<StorageRentOrderDto>>
{
    public Guid? DepartmentId { get; init; }  public Guid? BranchId { get; init; }
    public int? OrderNumberFrom { get; init; }  public int? OrderNumberTo { get; init; }   // nur «von» = genau diese Nummer
    public DateOnly? TaskDateFrom { get; init; }  public DateOnly? TaskDateTo { get; init; } // irgendeine Etappe im Zeitraum; nur «von» = genau dieser Tag
    public string? Title { get; init; }                                                     // Teiltext, ohne Gross/Klein
    public IReadOnlyList<Guid>? DossierIds { get; init; }  public IReadOnlyList<Guid>? CustomerIds { get; init; }
    public Guid? ResponsibleUserId { get; init; }  public Guid? ExternalUserId { get; init; }
    public IReadOnlyList<Guid>? OrderIds { get; init; }                                     // bis 500
    public int Page { get; init; } = 1;  public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}   // nur nicht gelöschte Aufträge mit mindestens einer nicht gelöschten Position IsWarehouseRent && GroupTypeNumber == 3;
    // sortiert nach OrderDate absteigend, Number aufsteigend
public sealed record ListStorageRentOrders(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<StorageRentOrderDto>>;     // auch gelöschte (K-4)
public sealed record ListStorageRentPositions(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<StorageRentPositionDto>>; // nur Lagermiete-Positionen, auch gelöschte
public sealed record StorageRentOrderDto(Guid Id, int Number, string Title, DateOnly OrderDate, Guid DepartmentId, Guid? BranchId,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? DossierId, string CreatedBy, DateTimeOffset CreatedAt, string? ModifiedBy,
    DateTimeOffset? ModifiedAt, bool IsDeleted);
public sealed record StorageRentPositionDto(Guid PositionId, Guid OrderId, Guid TaskId, int TaskNumber, Guid? SchedulingDepartmentId,
    Guid ItemId, string ItemNumber, string ItemName, int GroupTypeNumber, bool IsWarehouseRent, decimal Quantity, bool IsDeleted);
public interface IOrderCustomerStorageStore { /* je Abfrage eine Methode, AsNoTracking, Mandant */ }
// O/Infrastructure/Persistence/CustomerStorage/OrderCustomerStorageStore.cs, OrderCustomerStorageRegistration.cs: AddOrderCustomerStorage()
```

Adapter (`H/src/Helios.Api/Integration/Warehouse/CustomerStorage/`): `CustomerStorageOrderDirectoryAdapter.cs`,
`CustomerStorageNamesAdapter.cs`, `CustomerStorageUserContextAdapter.cs`, `CustomerStorageInvoiceLookupAdapter.cs`,
`CustomerStoragePrintLayoutSourceAdapter.cs`; ((Gesamtplan 3.2, Paket KV) es bleiben nur `CustomerStorageOrderDirectoryAdapter.cs`
und `CustomerStorageInvoiceLookupAdapter.cs`; Namen, Adresszeile, Bereich und Briefkopf liefern die Adapter von LK in
`I/Warehouse/Core/`; die Registrierung heisst `AddWarehouseCustomerStorageIntegration()`) `CustomerStorageIntegrationRegistration.cs` mit
`AddHeliosCustomerStorageIntegration()` und je `services.Replace(ServiceDescriptor.Scoped<IPort, Adapter>())`
(Muster `H/src/Helios.Api/Integration/Invoice/InvoiceIntegrationRegistration.cs`). Listen über 200 Ids
teilt der Adapter; keine Fachregel. `StorageAddress.Line` setzt der Adapter aus `AddressOptionDto`
(Name, Vorname, Strasse und Nummer, PLZ, Ort; wie `P/usp_CUST_InitRentAccountCustWarehouse.sql:288`).
Tests nach `H/tests/Helios.Api.Tests/Integration/Example/UserNameLookupAdapterTests.cs`.

### 8.4 Signaturen K3 (Kundenlager, Server; Routen unter `api/v1/warehouse/customer-storage`)

Namensraum `Helios.Modules.Warehouse.Application.CustomerStorage.Storage`.

| Befehl / Abfrage | Recht | Route |
|---|---|---|
| `SearchStorageOrders(StorageOrderSearch Criteria, int Page, int PageSize) : IQuery<PagedResult<StorageOrderRowDto>>` | `.view` | `GET orders` |
| `GetStorageOrder(Guid OrderId) : IQuery<StorageOrderDto>` | `.view` | `GET orders/{orderId}` |
| `ListStorageRentJournal(Guid OrderId, int Page, int PageSize) : IQuery<PagedResult<RentJournalRowDto>>` | `.view` | `GET orders/{orderId}/rent-journal` |
| `ListStorageGoodsJournal(Guid OrderId, int Page, int PageSize) : IQuery<PagedResult<GoodsJournalRowDto>>` | `.view` | `GET orders/{orderId}/goods-journal` |
| `ListSelectableGoods(Guid OrderId, string? Search, int Page, int PageSize) : IQuery<PagedResult<SelectableGoodDto>>` | `.view` | `GET orders/{orderId}/selectable-goods` |
| `OpenStorageAccount(Guid OrderId) : ICommand<StorageAccountOpened>` | `.edit` | `POST orders/{orderId}/account` |
| `BookRentLine(Guid LineId, uint ExpectedVersion, RentMoveType MoveType, decimal Quantity, DateOnly ValueDate, string? BookingText) : ICommand` | `.edit` | `POST lines/{lineId}/bookings` |
| `SetRentLineClosed(Guid LineId, uint ExpectedVersion, bool IsClosed) : ICommand` | `.edit` | `PUT lines/{lineId}/closed` |
| `StoreGoods(Guid OrderId, Guid RentAccountLineId, DateOnly ValueDate, IReadOnlyList<GoodPlacement> Goods) : ICommand<StoreGoodsResult>` | `.edit` | `POST orders/{orderId}/goods/store` |
| `BookGood(Guid GoodId, uint ExpectedVersion, GoodsBookingKind Kind, decimal Quantity, DateOnly ValueDate, string? BookingText) : ICommand` | `.edit` | `POST goods/{goodId}/bookings` |
| `RemoveGoods(Guid OrderId, IReadOnlyList<GoodVersion> Goods) : ICommand<int>` | `.edit` | `POST orders/{orderId}/goods/remove` |
| `BuildCustomerStorageList(Guid OrderId, CustomerStorageListKind Kind, DateOnly? CutoffDate) : IQuery<CustomerStoragePdf>` | `.view` | `GET orders/{orderId}/print?kind=&cutoff=` |
| `BuildStorageOccupancyList(Guid? DepartmentId, Guid? WarehouseId) : IQuery<CustomerStoragePdf>` | `.view` | `GET print/occupancy` |
| `GetCustomerStorageCapabilities : IQuery<CustomerStorageCapabilitiesDto>` | Anmeldung | `GET capabilities` |

```csharp
public sealed record StorageOrderSearch(Guid? DepartmentId, Guid? BranchId, int? OrderNumberFrom, int? OrderNumberTo,
    DateOnly? TaskDateFrom, DateOnly? TaskDateTo, string? Title, long? InvoiceNumberFrom, long? InvoiceNumberTo, Guid? DossierId,
    Guid? ResponsibleUserId, Guid? ExternalUserId, string? Owner, int? GoodNumber, IReadOnlyList<Guid>? CustomerIds);
public sealed record StorageOrderRowDto(Guid OrderId, int Number, DateOnly OrderDate, Guid? CustomerId, string CustomerName, long? DossierNumber,
    bool IsDossierInactive);                                                         // A-KL-23
public sealed record StorageOrderDto(StorageOrderHeaderDto Header, IReadOnlyList<RentLineDto> Lines, IReadOnlyList<StoredGoodDto> Goods,
    int MissingLineCount, bool CanEdit);                                             // Goods nach Etiketten-Nr. (XW:494)
public sealed record StorageOrderHeaderDto(Guid OrderId, int Number, Guid? DossierId, long? DossierNumber, Guid? CustomerId,
    string CustomerName, string Address, Guid DepartmentId, string CreatedBy, DateTimeOffset CreatedAt, string? ModifiedBy, DateTimeOffset? ModifiedAt);
public sealed record RentLineDto(Guid Id, string ItemNumber, string ItemName, decimal Quantity, decimal ReturnedQuantity, decimal Balance,
    DateOnly? EnteredOn, bool IsClosed, string CreatedBy, DateTimeOffset CreatedAt, string? ModifiedBy, DateTimeOffset? ModifiedAt, uint Version);
public sealed record RentJournalRowDto(Guid Id, string ItemNumber, string ItemName, RentMoveType MoveType, decimal Quantity, string Text,
    DateOnly ValueDate, DateTimeOffset MovedAt);                                 // nach Valuta absteigend
public sealed record StoredGoodDto(Guid Id, int UniqueNumber, int? LabelNumber, decimal Quantity, decimal ReturnedQuantity, decimal Balance,
    Guid? LocationId, string LocationPath, decimal NetWeight, string Owner, string Description, string Remarks, DateOnly? StoredSince,
    Guid? RentAccountLineId, string CreatedBy, DateTimeOffset CreatedAt, string? ModifiedBy, DateTimeOffset? ModifiedAt, uint Version);
public sealed record GoodsJournalRowDto(Guid Id, Guid GoodId, string GoodDescription, int UniqueNumber, int? LabelNumber, int Movement,
    decimal Quantity, string Text, string FromPath, string ToPath, DateOnly ValueDate, DateTimeOffset MovedAt, int? OrderNumber); // nach Etiketten-Nr., Zeitpunkt absteigend
public sealed record SelectableGoodDto(Guid Id, int UniqueNumber, int? LabelNumber, string Description, string Owner, decimal Quantity,
    decimal NetWeight, uint Version);
public sealed record GoodPlacement(Guid GoodId, uint ExpectedVersion, Guid? LocationId, decimal NetWeight);
public sealed record StorageAccountOpened(Guid AccountId, int CreatedLines);
public sealed record StoreGoodsResult(int StoredIn, int Relocated, int Unchanged);
public enum CustomerStorageListKind { InventoryWithoutLocation = 1, InventoryWithLocation = 2, JournalAndInventory = 3 }
public sealed record CustomerStorageCapabilitiesDto(bool Orders, bool Names, bool InvoiceSearch, bool PrintLayout);
// W/Application/CustomerStorage/Storage/ICustomerStorageReadStore.cs, Umsetzung …/Reads/StorageReadStore.cs: Seiten der Journale
// (customer_goods_journal; rent_journal_entries der Zeilen aus customer_storage_positions) und der Auswahl, Güter-Kriterien
// (Eigentümer, Nr.) → Auftrags-Ids über customer_storage_positions; …/Reads/StorageReadsRegistration.cs: AddCustomerStorageScreenReads()
```

### 8.5 Signaturen K4 (Güter und Korrektur, Server)

Routen unter `api/v1/warehouse/goods` bzw. `api/v1/warehouse/goods-corrections`; Namensräume
`Helios.Modules.Warehouse.Application.CustomerStorage.Goods` bzw. `….Corrections`.

| Befehl / Abfrage | Recht | Route |
|---|---|---|
| `SearchCustomerGoods(Guid CustomerId, string? Search, int Page, int PageSize) : IQuery<PagedResult<CustomerGoodDto>>` | `goods.view` | `GET ?customerId=&search=&page=` |
| `GetCustomerGood(Guid Id) : IQuery<CustomerGoodDto>` | `goods.view` | `GET {id}` |
| `ListCustomerGoodsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<CustomerGoodDto>>` (1 bis 200 verschiedene Ids; Reihenfolge der Ids, fehlende und gelöschte fehlen) | `goods.view` | `POST by-ids` |
| `CreateCustomerGoods(Guid CustomerId, int Count, bool IsCrate) : ICommand<IReadOnlyList<Guid>>` | `goods.edit` | `POST` |
| `UpdateCustomerGoods(IReadOnlyList<CustomerGoodUpdate> Rows) : ICommand` | `goods.edit` | `PUT` |
| `DeleteCustomerGoods(IReadOnlyList<GoodVersion> Goods) : ICommand<GoodsBatchResult>` | `goods.delete` | `POST delete` |
| `TransferCustomerGoods(IReadOnlyList<GoodVersion> Goods, Guid TargetCustomerId) : ICommand<GoodsBatchResult>` | `goods.edit` | `POST transfer` |
| `BuildGoodsList(Guid CustomerId) : IQuery<CustomerStoragePdf>` | `goods.view` | `GET print?customerId=` |
| `SearchCorrectionGoods(Guid? DepartmentId, Guid? BranchId, Guid? CustomerId, int? OrderNumber, int Page, int PageSize) : IQuery<PagedResult<CorrectionGoodRowDto>>` | `goodscorrections.view` | `GET goods` |
| `LoadGoodsCorrection(IReadOnlyList<Guid> GoodIds) : IQuery<GoodsCorrectionDto>` (≤ 200) | `goodscorrections.view` | `POST load` |
| `CorrectGoodsJournal(IReadOnlyList<GoodsJournalCorrection> Rows) : ICommand` | `goodscorrections.edit` | `PUT journal` |

`GoodVersion` und `CustomerStoragePdf` legt K1 an (8.2); K3 und K4 benutzen sie.

```csharp
public sealed record CustomerGoodDto(Guid Id, Guid CustomerId, int UniqueNumber, int? LabelNumber, bool IsCrate, decimal Quantity,
    decimal ReturnedQuantity, decimal Balance, string Owner, decimal NetWeight, string Description, string Remarks, DateOnly? StoredSince,
    bool IsStored, string LocationPath, bool CanChangeQuantity, uint Version);
public sealed record CustomerGoodUpdate(Guid Id, uint ExpectedVersion, string Description, string Remarks, string Owner, int? LabelNumber,
    decimal Quantity, decimal NetWeight, DateOnly? StoredSince);
public sealed record GoodsBatchResult(int Done, IReadOnlyList<LockedGood> Skipped);      // «Eintrag ist gesperrt!»
public sealed record LockedGood(Guid Id, int? LabelNumber, string Description);
public sealed record CorrectionGoodRowDto(Guid Id, int? LabelNumber, string Description, decimal Balance);
public sealed record GoodsCorrectionDto(IReadOnlyList<CorrectionRentGroupDto> RentGroups, IReadOnlyList<CustomerGoodDto> Goods,
    IReadOnlyList<CorrectionJournalRowDto> Journal);
public sealed record CorrectionRentGroupDto(Guid OrderId, long? DossierNumber, int OrderNumber, DateOnly OrderDate, string ItemName,
    decimal Quantity, decimal ReturnedQuantity, decimal Balance);
public sealed record CorrectionJournalRowDto(Guid Id, Guid GoodId, int Movement, decimal Quantity, DateOnly ValueDate, string Text,
    string FromPath, string ToPath, DateTimeOffset MovedAt, uint Version);
public sealed record GoodsJournalCorrection(Guid Id, uint ExpectedVersion, DateOnly ValueDate, string Text);
// W/Application/CustomerStorage/Goods/IGoodsReadStore.cs, …/Corrections/ICorrectionReadStore.cs; Umsetzungen …/Reads/GoodsReadStore.cs,
// …/Reads/CorrectionReadStore.cs; …/Reads/GoodsReadsRegistration.cs: AddCustomerGoodsReads()
```

### 8.6 Signaturen K5 (Oberfläche, `H/web/src/features/warehouse/customer-storage/`)

| Datei | Inhalt |
|---|---|
| `storage/CustomerWarehousePage.tsx` | `export function CustomerWarehousePage(props: ScreenProps)` (`web/src/app/screenProps.ts:40`); `useScreenRequest` für `recordId` (`web/src/app/useScreenRequest.ts:32`) |
| `storage/customerStorageApi.ts` | Typen 8.4, TanStack-Query-Hooks |
| `storage/StorageSearchDialog.tsx`, `storage/StorageQuickSearch.tsx` | Suche (Vorbild `features/project/dossiers/DossierSearchDialog.tsx`, `DossierQuickSearch.tsx`); auch Dialog «Neu – Auftrag wählen» |
| `storage/StorageOrderHeader.tsx`, `RentLinesTab.tsx`, `RentJournalTab.tsx`, `StoredGoodsTab.tsx`, `GoodsJournalTab.tsx` | Kopfzeile und die vier Reiter |
| `storage/RentBookingDialog.tsx`, `GoodBookingDialog.tsx`, `GoodsSelectionDialog.tsx`, `StoreValueDateDialog.tsx`, `StoragePrintDialog.tsx` | Dialoge 5.2 bis 5.7 |
| `goods/CustomerGoodsPage.tsx`, `goodsApi.ts`, `GoodsListTab.tsx`, `GoodPositionTab.tsx`, `NewGoodsDialog.tsx`, `TransferGoodsDialog.tsx` | Maske «Güter» |
| `corrections/GoodsCorrectionPage.tsx`, `correctionApi.ts`, `CorrectionSearchDialog.tsx` | Maske «Korrektur» |
| `shared/LocationPicker.tsx`, `shared/storageFormat.ts` | Lagerort-Auswahl über `GET api/v1/warehouse/locations/options?kinds=4,5,6&search=` (`LE` 6.5; Suche im Pfad); Texte der Bewegungsarten («Einlagerung», «Auslagerung», «Umlagerung»), Mengen mit zwei Stellen |

Masken-Schlüssel und Sprünge nach 6.5; Auftragsnummer über `web/src/lib/orderNumber.ts`
(`formatOrderNumber`). Ausgeblendet, was `capabilities` als nicht verfügbar meldet (Re.-Nr., Druck ohne
Briefkopf mit Hinweis).

### 8.7 Signaturen K6 (Übernahme)

```csharp
// H/tools/Helios.LegacyImport/CustomerGoodsImport.cs
public static class CustomerGoodsImport { public const string Command = "customer-goods";
    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
// CustomerGoodsImportSupport.cs: Zeilenklassen LegacyGoodRow, LegacyGoodsJournalRow (je Parse(JsonElement), Spaltenprüfung 7.1);
// Nachschlagen der LegacyIds von Kunde, Auftrag, Benutzer (Module), StorageLocation.LegacyMappingId (LE), RentAccountLine.LegacyId
// samt Art des Kontos (ME); FineArtDetails-Aufbau; Schritt 2 (customer_storage_positions), Schritt 3 (Belegung über IOccupancyWriter).
// Wiederverwendet (nur lesen, nicht ändern): LegacyJson, OrderJson, LegacyDepartments, Streaming aus OrderImportSupport.
```

Wiederholbar: ein zweiter Lauf ändert keine schon übernommene Zeile (Schlüssel `LegacyId`), übernimmt
nur fehlende. Für die Übernahme gibt es kein Testprojekt (`H/tests/` hat keines für
`Helios.LegacyImport`); geprüft wird mit `--dry-run` gegen die Exporte und dem Bericht, der jede
Sonderregel aus 7.3 zählt.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-KL-01 | Kundenlager | Masken «Zollpapiere», «Güter Inventar», «Güter Zoll Angaben» | 0 Zeilen bzw. Speichern nur für Firma 2 (2.5); Annahme (10) | Kandidat |
| W-KL-02 | Kundenlager | Fine-Art-Felder und -Abläufe: Zoll IN/OUT, OZL/ZFL-Pflicht, Status 1–6, Einfärbung, Auftragsschein-Wahl, Listen 4–11 und 13–15 | In dieser Datenbank gibt es nur Firma 1 (`T/tblCompany.sql:2`); Fine Art ist ausgeschlossen. Werte aufbewahrt in `FineArtDetails`. | vorgesehen |
| W-KL-03 | Güter, Kundenlager | Spalte, Feld und «Übernehmen» «Zollpapiere» | keine Zollpapiere (`T/tblCustoms.sql:2`) | vorgesehen |
| W-KL-04 | Kundenlager, Korrektur | «Speichern» und «Löschen» im Kundenlager, «Neu», «Drucken», Dialog «Mietkonto» in der Korrektur | ohne Wirkung (2.6) | vorgesehen |
| W-KL-05 | Lagerorte | Belegungs- und Summenfelder des Lagers und Platzes | kein Schreiber (laut A16 2.10); entschieden in `LE` (R-L08) | vorgesehen |
| W-KL-06 | Kundenlager | Lagerbox-Masken und -Tabellen | nicht im Menü, 0 Zeilen | vorgesehen |
| W-KL-07 | Mietkonto | `xst_trtCustRentHistory*` | Excel-Historie; entscheidet `ME` (7.5) | – |
| W-KL-08 | Kundenlager | Abschalten der Trigger über `xst_TriggerExecution`, Audit-Tabelle | Trigger wirken nur in der Fine-Art-Datenbank (`TR/utr_CUST_InsUpdCustRentGoods.sql:30-37`) | vorgesehen |
| W-KL-09 | Kundenlager | Suchfelder Künstler, Objekttitel, Kunden-Referenz | durchsuchen Fine-Art-Felder des Guts (`P/usp_ORDE_GetOrderListWarehouse.sql:245-263`); kommen zurück, wenn die Übernahme Werte meldet | Kandidat |
| W-KL-10 | Kundenlager | Spalte «Status» als Zahl | für Firma 1 ohne Bedeutung (3.9); ersetzt durch «an Lager» / «neu» | vorgesehen |
| W-KL-11 | Kundenlager | Wartungsprozeduren ohne Aufrufer, die `tblCustRentGoods*` schreiben: `usp_CUST_TransferCustRentGoodsOrderToOrders`, `usp_CUST_UpdateCustRentGoodsBulkMoveOut` («move out good from excel»), `usp_CUST_ImportClearlookCustRentGoods`, `usp_CUST_NewCustRentGoodsWithSave`, `usp_CUST_UpdateCustRentGoodsCustomsFields`, `usp_CUST_UpdRentCustGoods_OZL_ZFL`, `usp_CUST_CorrRentGoodsJournalOrderID`, `usp_CUST_UpdCustRentGoodsJournalMoveTime`, `usp_CUST_UpdateCustomNo_in_CustRentGoodsJournal` | kein Aufrufer in Masken, Client und Jobs (`COV`, `uncoveredNames`; Kopfzeilen der Prozeduren) | Kandidat |
| W-KL-12 | Mietkonto | Versicherung, Kommission, Prozentsatz, Verantwortlich des Kontos | vom Kundenlager stets mit 0 bzw. leer angelegt, keine Maske zeigt sie (3.5); wie `ME` W-Mk-03 | vorgesehen |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-KL-01 | Kundenlager | Laden schreibt Konto und Zeilen, zeigt ungespeicherte Menge, legt leere Konten an (F-KL-01 bis 03) | eigener Befehl `OpenStorageAccount`; nur mit Lagermiete-Position; ein Konto je Kunde und Art (`ME` 3.1) | vorgesehen |
| A-KL-02 | Kundenlager | jede geänderte Zeile eine Einlagerung; Umlagerung mit ganzer Menge (F-KL-08, 09) | Bewegung nur bei Ortswechsel; Menge = Bestand | vorgesehen |
| A-KL-03 | Mietkonto | Auslagerung ohne Saldo und Buchung auf geschlossener Zeile möglich (F-KL-05, 06) | abgelehnt mit Meldung | vorgesehen |
| A-KL-04 | Kundenlager | Status 1/3 auch für Firma 1, Güter bleiben gesperrt sichtbar (F-KL-04) | kein Status; Übernahme bereinigt | vorgesehen |
| A-KL-05 | Kundenlager | Teilauslagerung je Gut, mit fremdem Benutzer, über die Etiketten-Nr. (F-KL-11, 12) | eine Speicherung, angemeldeter Benutzer, über die Id | vorgesehen |
| A-KL-06 | Druck | Stichtag zählt Umlagerungen und die Doppel-Einlagerungen aus «Speichern» als Zugang (F-KL-08, F-KL-13) | beide zählen 0 | vorgesehen |
| A-KL-07 | Güter | Etiketten-Nr. `MAX + 1` ohne Sperre (F-KL-14) | Zähler | vorgesehen |
| A-KL-08 | Güter | Menge eines eingelagerten Guts frei änderbar (F-KL-15) | nur ohne Lagerort | vorgesehen |
| A-KL-09 | Korrektur | Bereich, Sparte wirkungslos; alle Zeilen gespeichert; Gut überschrieben; Zollfelder änderbar (F-KL-16, 17) | wirken; nur geänderte Zeilen; Gut unverändert; Valuta und Text | vorgesehen |
| A-KL-10 | Suche | Dossier-Nr. und -Bezeichnung als Text; Sachbearbeiter/Berater des Dossiers; «Auftragsdatum» filtert die Etappe (F-KL-18) | Dossier-Auswahl; Zuständige des Auftrags (Annahme: vom Dossier übernommen); Beschriftung «Etappendatum» | vorgesehen |
| A-KL-11 | Mietkonto | «Konto schliessen» schreibt in Rechnungen (F-KL-20) | nur `IsClosed` | vorgesehen |
| A-KL-12 | Rechte | Bereich nur in der Oberfläche vorgegeben | auf dem Server geprüft | vorgesehen |
| A-KL-13 | Güter | lädt alle Güter aller Kunden; Güter mit `NULL`-Verweis unsichtbar (F-KL-22) | je Kunde, geblättert; alle Güter | vorgesehen |
| A-KL-14 | Kundenlager | unteres Journal zeigt nur Buchungen eingelagerter Güter, ohne solche das Journal aller Güter des Kunden (`P/usp_CUST_InitRentAccountCustWarehouse.sql:510-545`) | alle Buchungen der Güter, die einer Zeile dieses Auftrags zugeordnet sind, geblättert | vorgesehen |
| A-KL-15 | Güter | Transfer übergeht Güter mit Bestand still (F-KL-21) | Meldung | vorgesehen |
| A-KL-16 | Güter | Etiketten-Nr. nicht geprüft | je Kunde eindeutig beim Anlegen und Ändern | vorgesehen |
| A-KL-17 | Kundenlager | nur Güter aus der Auswahl, ohne Prüfung des Kunden | Server prüft den Kunden (R-KL-26) | vorgesehen |
| A-KL-18 | Kundenlager | nur Suchdialog | zusätzlich Schnellsuche Auftrags-Nr. (wie Dossier, Rechnung) | vorgesehen |
| A-KL-19 | Korrektur | Treffer zeigen Künstler und Objekttitel | Beschreibung | vorgesehen |
| A-KL-20 | Kundenlager | Rückfrage fehlt bei Teilauslagerung; ungespeicherte Änderungen verwirft sie still (`MW:161-164`) | Rückfrage; vorher «Änderungen zuerst speichern?» | vorgesehen |
| A-KL-21 | Kundenlager | «Neu»: Auswahlliste aller Lagermiete-Aufträge (`XW:652`) | Suchdialog «Neu – Auftrag wählen» (Tausende Einträge in einer Liste) | vorgesehen |
| A-KL-22 | Kundenlager | «Buchung» am Gut auch ohne Lagerort (Journal ohne Ort); Auslagerung still auf den Saldo gekappt | nur für Güter an Lager; Menge über dem Saldo abgelehnt | vorgesehen |
| A-KL-23 | Suche | nur Aufträge aktiver Dossiers (`@IsActive = 1`) | alle nicht gelöschten Dossiers, inaktive gekennzeichnet: eingelagerte Güter bleiben erreichbar, auch wenn das Dossier inaktiv ist (Annahme) | vorgesehen |
| A-KL-24 | Druck | Liste 12: gewählter Bereich wirkungslos (F-KL-23) | Bereich filtert, «alle» ohne Filter | vorgesehen |

---

## 10. Fragen an den Auftraggeber

(Gesamtplan 6) Zusammengeführt: Frage 1 ist G-4.

1. **WMS-Kundenportal und Scanner bei der Umstellung.** Helios ersetzt XS:Dispo an einem Stichtag ohne
   Parallelbetrieb (Entscheid 26.11.2026). Weil das WMS heute über sieben Trigger und eigene Befehle
   direkt in die ERP-Datenbank schreibt, muss es bis zum Stichtag mit umgestellt sein (3.2); das ist
   damit entschieden. Offen ist nur: Müssen das heutige Kundenportal (von externen Lagerkunden
   benutzt) und die Android-Scanner-App unverändert weiterarbeiten – dann baut der Entwurf «WMS» ihre
   heutige Schnittstelle nach –, oder dürfen beide eine neue Schnittstelle erhalten? *Vorläufig: neue,
   gesicherte Schnittstelle; die alte nur auf Wunsch. Hält diesen Bau nicht auf.*

Nach den Grundsätzen entschieden (keine Frage; bei der Abnahme zu bestätigen):

- «Zollpapiere», «Güter Inventar» und «Güter Zoll Angaben» entfallen: 0 Zeilen bzw. nur für Fine Art
  wirksam (Register, Grundsatz 3 «Unnötiges»; W-KL-01 als Kandidat); die Menüeinträge bleiben ohne Funktion.
- Alle Kundengüter und das ganze Güterjournal werden übernommen (zusammen 77 MB; Bestände am Stichtag
  und Ersteinlagerung brauchen die Geschichte); das Journal des Mietkontos übernimmt `ME` ganz.
- Buchungssperre auf geschlossenen Zeilen (R-KL-17), Schliessen ohne Saldo-Bedingung (R-KL-18),
  Zuständige des Auftrags in der Suche (A-KL-10), Aufträge aller Dossiers in der Suche (A-KL-23),
  Bereichsfilter der Liste 12 (A-KL-24), Aufbau der Drucklisten ohne alte Berichtsdateien (5.7).

Offen ohne Frage: Pflege neuer Lagerorte erst mit `LE` (Paket L2); Muster der vier Kundenlager-Listen
und der Güterliste wären für die Abnahme hilfreich; Bedeutung der Bewegungsarten 5–7 im Güterjournal
(die Liste 1009 kennt sie nicht, `TM`; die Übernahme zählt sie).
