# Entwurf: Masken «Mietartikelverwaltung (Mietkonto)» und «Transfer Mietartikel»

Stand: 26.11.2026. Bauplan für das Mietkonto im Modul `Helios.Modules.Warehouse` (Schema `warehouse`,
Unterbereich `Rental`, Entscheid 3.0). Grundlage: `docs/geschaeft/_auftrag-entwurf.md`,
`docs/geschaeft/geschaeftskern-vertrag.md` (Kürzel `V`; er geht diesem Entwurf vor),
`docs/geschaeft/_auftrag-bau.md`, `docs/abweichungen-vom-original.md` (Kürzel `Reg.`). Rechnung,
Dossier, Auftrag und Rückmeldung haben eigene Entwürfe (`RE`, `DE`, `AE`, `RM`).

**Gesamtplan.** `docs/geschaeft/warehouse-gesamtplan.md` (26.11.2026) geht diesem Entwurf vor: Aufbau des Moduls, Eigentum der Tabellen,
Ports, Paketzuschnitt, Wellen und Fragen gelten von dort. Angepasste Stellen tragen den Vermerk «(Gesamtplan)».

**Kennzeichnung.** Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen. «nach A07», «nach
A30» heisst: aus der Analyse übernommen, hier nicht erneut gelesen. «Annahme» = nicht belegt, nach
den Grundsätzen entschieden, bei der Abnahme zu bestätigen. «neu» = im Original nicht vorhanden.
Fehler des Originals sind aus dem Code gelesen und **nicht an Daten geprüft**.

**Kürzel der Fundstellen** (relativ zum Projektstamm `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `XR`, `XT`, `XA` | `output/sys/XS_SYS_V250_Welti/contexts/RentAccount.resolved.xml`, `ProjectTransferRentItem.resolved.xml`, `Address.resolved.xml` |
| `CR` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsCustRent.cs` |
| `SP/`, `TBL/`, `FN/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/`, `…/functions/` |
| `A07`, `A17`, `A30` | `output/analysis/framework/07-logic-invoice-quotation-rent.md`, `…/17-manager-project-documents-misc.md`, `output/analysis/satellites/30-jobs-maintenance-unassigned.md` |
| `TM` | `output/analysis/type_master.json` |
| `H/` | `helios-erp-v2/` |
| `RE`, `DE`, `AE`, `RM` | `H/docs/geschaeft/rechnung-entwurf.md`, `dossier-entwurf.md`, `auftrag-entwurf.md`, `rueckmeldung-entwurf.md` |

Abkürzungen der Prozeduren: `OrdertList` = `SP/usp_CUST_RENT_OrdertList.sql`, `InitRA` =
`SP/usp_CUST_RENT_InitRentAccount.sql`, `Book` = `SP/usp_CUST_RENT_BookCustRentAccountDetail.sql`,
`OpenClose` = `SP/usp_CUST_RENT_OpenCloseRentAccountDetail.sql`, `Sale` =
`SP/usp_CUST_RENT_SaleItemBalanceRentAccountDetail.sql`, `AutoClose` =
`SP/usp_CUST_RENT_CloseCustRentAccountDetailItemNoSerial.sql`, `History` =
`SP/usp_CUST_RENT_SaveCustomerRentItemHistory.sql`, `Transfer` =
`SP/usp_CUST_RENT_TransferRentAccount2NewProject.sql`, `TrList` = `SP/usp_PROJ_GetProjectListRentItem.sql`,
`TrCust` = `SP/usp_CUST_GetCustomerListWithRentItem.sql`, `Print` = `SP/usp_CUST_RENT_LL_InitRentAccount.sql`,
`MR3` / `MR2` = `SP/usp_INVOv3_InitInvoiceMakeRentItem.sql` / `SP/usp_INVOv2_InitInvoiceMakeRentItem.sql`,
`Remove` / `Store` = `SP/usp_WARE_SaveSimpleRemoval.sql` / `SP/usp_WARE_SaveSimpleStorage.sql`.

Inhalt: 1 Zweck · 2 Aufbau · 3 Datenmodell · 4 Regeln · 5 Abläufe · 6 Schnittstellen ·
7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## 1. Zweck und Ablauf

1. Das Mietkonto führt je Kunde, welche Mietartikel aus welchem Auftrag und welcher Etappe beim
   Kunden stehen – geliefert, zurückgenommen, Saldo – mit einem Journal jeder Bewegung
   (`TBL/tblCustRentAccountDetail.sql:6-25`, `TBL/tblCustRentAccountJournal.sql:6-30`).
2. Positionen entstehen nicht in der Maske: Das Lager bucht beim Auslagern eines Artikels der Art 3
   «Miete» oder 9 «Hilfsmaterial» (ohne Lagermiete) eine Lieferung und beim Einlagern eine Rücknahme
   (`Remove:148-247`, `Store:332-350`); das Kundenlager führt auf denselben Tabellen ein zweites
   Konto je Kunde (Art 2) für die Lagermiete (`SP/usp_CUST_InitRentAccountCustWarehouse.sql:310`, `:358`).
3. In der Maske sucht der Benutzer nach Bereich, Sparte, Kunde, Dossier, Auftrag, Artikel und
   Saldo-Status, hakt Treffer an und lädt sie (`XR:62-142`, `XR:238-319`).
4. Gezeigt werden je Kundenkonto eine Übersicht je Auftrag und Artikel, darunter die Positionen je
   Etappe und darunter das Journal der gewählten Position (`XR:450-521`).
5. Berechtigte buchen von Hand Lieferungen und Rücknahmen und schliessen oder öffnen eine Position;
   jeder Benutzer der Maske kann den offenen Saldo als Verkauf abrechnen, was eine fakturierbare
   Auftragsposition erzeugt (`XR:80-110`, `XR:203-211`, `Sale:70-128`).
6. Gedruckt wird die «Mietartikelübersicht» der ausgewählten Aufträge mit Journal und laufendem Saldo
   (`XR:9-17`, `CR:175-284`).
7. Die Rechnung liest aus dem Mietkonto die offenen Mietperioden (Halbmonate für Mietartikel, Monate
   für Lagermiete); die Abschlussrechnung schliesst die Position; die Serienfakturierung ist ein
   Mietlauf je Dossier (RE 2.2, 4.15; `MR3`; `SP/usp_INVO_SaveInvoice.sql:962-1036`).
8. Ein Dossier lässt sich nicht abschliessen, solange ein Mietartikel offen ist, und der Debitor eines
   Auftrags mit offenen Gütern ist gesperrt (`SP/usp_PROJ_GetMaxDateForClosing.sql:26-43`,
   `SP/usp_ORDE_InitGetOrder.sql:332-344`).
9. Nachts bucht ein Lauf Mietartikel ohne Seriennummer automatisch zurück und schliesst sie, ein
   zweiter sichert den Tagesbestand als Mietverlauf, aus dem die Projektbuchungen für Abacus entstehen
   (nach A30 1.2 bis 1.4).
10. «Transfer Mietartikel» zieht die Mietartikel eines Dossiers in neue Aufträge eines anderen
    Dossiers desselben Bereichs um, damit das alte Dossier abgeschlossen werden kann (`XT:22-68`,
    `Transfer:72-325`).

---

## 2. Aufbau der Masken

### 2.1 «Mietartikelverwaltung (Mietkonto)» (Context `RentAccount`, Fenster 1200 × 900, `XR:220`)

Kein Manager im Client; die Logik steht in den Prozeduren und in `CR` (drei Methoden reichen die
Parameter an je eine Prozedur, nach A07 2.2). Menüschlüssel `RentAccount`
(`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:208-209`, `:639-644`).

| Teil | Inhalt | Dahinter | Rang | Fundstelle |
|---|---|---|---|---|
| Menü «Datei» | «Neu» (Kennung `AddNewRentAccount` ohne Aufgabe), «Speichern» (gesperrt), «Drucken», «Beenden» | – | Drucken Kern; Neu, Speichern tot | `XR:401-409` |
| Menü «Bearbeiten», «Ansicht» | «Aktualisieren», «Suchen» (F3); Rückgängig … Einfügen, Löschen, Alle auswählen, Editor öffnen; Symbolgrössen | Rahmen | Aktualisieren, Suchen Kern; Rest Rahmen | `XR:410-433` |
| Aktion «Aktualisieren» | lädt im Original nur die Auswahllisten (Bereich, Sparte, Kunde, Artikel, Listen 1009 und 1355) neu und setzt den Bereich auf den des Benutzers, **nicht** die geladenen Konten | `Refresh` | Kern, Nachbau: lädt zusätzlich die geladene Auswahl neu (Annahme) | `XR:18-61` |
| Banner «Mietkonto» | blättert über die geladenen Kundenkonten; Knöpfe Neu, Speichern, Drucken, Suchen, dazu Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen; Klick auf das Banner setzt das Profil zurück | `tblCustRentAccount` (1. Ergebnis von `InitRA`) | Kern (Blättern, Drucken, Suchen); übrige Knöpfe Rahmen | `XR:435-449`; `InitRA:72-91` |
| Kopf über der Übersicht | Beschriftung «Kunde» und Feld mit dem Kundennamen, beide unsichtbar (Zeilenhöhe 0) | – | tot; der Nachbau zeigt den Kunden im Blättern (R-26) | `XR:458-465` |
| Fuss | Knopf «Abbrechen» (schliesst die Maske) | Rahmen | Rahmen | `XR:522-524` |
| Oben (14 % der Höhe, fest): Übersicht | je Auftrag und Artikel des Kontos: Dossier, Auftrag, Auftragsdatum, Artikel, Menge, Menge (Rücknahme), Saldo | 2. Ergebnis | Kern | `XR:450-475`; `InitRA:95-153`; Prozent: `decompiled/XS2.Controller/XS2/Controller/Classes/xsObjectCreator.cs:3625` |
| Mitte (30 % des Rests): Leiste «Mietkonto Detail» | «Konto schliessen» (nur bei Saldo > 0), «Konto öffnen», «Offener Saldo Verkauf», Schnellsuche | Methoden in `CR` | Kern | `XR:490-500`, `XR:200-202` |
| Mitte: Positionen | Auftrag, Arbeitsschrittnr. (= Etappe), Artikelnr., Artikel, Menge, Menge (Rücknahme), Saldo, Datum (Eingang), geschlossen (Ja/Nein), CRE, MOD | 3. Ergebnis | Kern | `XR:477-489`; `InitRA:159-189` |
| Unten: Leiste «Mietkonto Journal» | «Buchung», Schnellsuche | Methode | Kern | `XR:512-519` |
| Unten: Journal | Artikelnr., Artikel, Typ (Liste 1009), Menge, Text, Datum (Valuta), Datum, Zeit, CRE | 4. Ergebnis | Kern | `XR:501-511`; `InitRA:195-237` |
| Sichtbarkeit «Konto schliessen», «Konto öffnen», «Buchung» | nur Rollen-Id 1 und 35 (fest im Ausdruck) | – | Kern, berichtigt (3.8) | `XR:203-211` |
| Bedingung «Container.Enabled» | sperrt die Fläche, solange die Artikelliste leer ist | Rahmen | tot | `XR:194-196` |
| Laden eines Datensatzes von aussen | Aktion «Search» mit `LoadRecord`, Auftrag und Artikel als Parameter (`usp_CUST_RENT_InitRentAccountOneRecord`) | – | tot: kein Context öffnet die Maske mit Datensatz (nur das Hauptmenü, `Dispo.resolved.xml:167`) | `XR:143-178`, `XR:213-217` |

### 2.2 Suchdialog (`dlgSearch`, 780 × 820, `XR:238-319`)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Titel | Titel «Kundenlager», Untertitel «suche Offerte» (beides falsch beschriftet), Gruppe «nach Daten suchen» | `XR:238`, `XR:248` |
| Öffnen (F3, Knopf «Suchen») | setzt «Bereich» jedes Mal auf den Bereich des Benutzers zurück | `XR:144` |
| Kriterien | «Bereich» (vorbelegt mit dem Bereich des Benutzers, nur für Administratoren änderbar), «Sparte» (nach Bereich gefiltert), «Kunde» (alle Kunden), «Dossier» (Nummer), «Auftr.-Nr.», «Artikel» (Artikelgruppen mit Id 2 bis 3), «Saldo Status» (Liste 1355) | `XR:274-287`, `XR:5`, `XR:60`, `XR:35-42`; `SP/usp_ITEM_GetItem.sql:178-185` |
| Leiste | «Suchen», Anzahl angehakt, Schnellsuche | `XR:288-296` |
| Treffer | Kästchen, Dossier, Auftr.-Nr., Auftragsdatum, Kunde, Artikel, Menge, Menge (Rücknahme), Saldo; Feld «Saldo» (Summe aller Treffer) | `XR:297-309`; `OrdertList:185-243` |
| Knöpfe | «Abbrechen», «Zurücksetzen» (leert alle Kriterien ausser «Bereich», auch «Saldo Status», F-01), «Ok» (lädt die angehakten Zeilen, schliesst bei mindestens einem Konto) | `XR:312-316`, `XR:146`, `XR:140` |

Liste 1009 «Miete Bewegungstyp»: 1 «Lieferung / Eingang (Lagerhaus)», 2 «Rücknahme / Ausgang
(Lagerhaus)». Liste 1355 «Mietkonto Saldotyp»: 1 «Offene Konti», 2 «Geschlossene Konti», 3 «Alle
Konti» (`TM:29-36`, `TM:595-620`, `TM:3400-3430`). Gefiltert wird bei 2 nicht nach «geschlossen»,
sondern nach Menge = Rücknahme (`OrdertList:246-266`).

### 2.3 Dialog «Güter» (Buchung, 400 × 200, `XR:320-364`)

Titel «Mietkonto», Gruppe «Güter»: «Menge» (Vorgabe 1, Prüfung «ganze Zahl ≥ 0»; die Bindung an
`bndOrderList` zeigt ins Leere, tot), «Datum (Valuta)» (Vorgabe heute), «Typ» (Liste 1009),
«Buchungstext»; «Abbrechen», «Ok» erst mit gewähltem Typ (`XR:320`, `XR:348-360`, `XR:197-199`).
Ohne Buchungstext schreibt das Original keinen Text ins Journal (`'Lieferung: ' + NULL`, `Book:95`;
F-04).

### 2.4 «Transfer Mietartikel» (Context `ProjectTransferRentItem`, Fenster 380 × 310, `XT:80`)

Menüschlüssel `ProjectTransferRentItem` (`menu.json:212-213`, `:625-630`).

| Teil | Inhalt | Dahinter | Rang | Fundstelle |
|---|---|---|---|---|
| «Kunde» | Liste mit einem Kästchen (einfache Wahl), «Abacus ID», «Name», Schnellsuche | `TrCust`: aktive Kunden mit einer Auftragsposition eines Mietartikels | Kern | `XT:167-184`, `XT:9-19`; `TrCust:69-95` |
| «Quell Dossier» | Leiste «Suchen» (Dossiers des angehakten Kunden; ohne angehakten Kunden wird `NULL` übergeben und die Liste bleibt leer), Liste Dossier-Nr., Name, Sachbearbeiter, Kunde; Auswahl lädt die Ziele (Ereignis `SelectionChangeded` des Rasters, `decompiled/XS2.Controller/XS2/Controller/Forms/xsDataGridView.cs:677`) | `TrList` mit `@IsTargetProject = 0` | Kern | `XT:185-201`, `XT:43-55`, `XT:50`; `TrList:32`, `:47-91` |
| «Ziel Dossier» | dieselben Spalten; alle Dossiers des Bereichs der Quelle | `TrList` mit `= 1` | Kern | `XT:202-218`, `XT:56-67`; `TrList:94-130` |
| Kästchen in beiden Dossier-Listen | Spalte ohne Datenfeld; der Transfer nimmt die **markierte Zeile** (`getCurrentValue`), nicht das Kästchen | – | tot; Nachbau: einfache Auswahl je Liste | `XT:195`, `XT:212`, `XT:25-26`, `XT:36-37` |
| «Transfer» | Aktion «Save», Aufgabe «Transfer» ruft die Prozedur als Lesebefehl; darunter deren Meldung. Die Listen werden danach nicht neu geladen (die Quelle steht weiter da) | `Transfer` | Kern; Nachbau lädt Quelle und Ziel neu (neu) | `XT:219-220`, `XT:31-41` |
| Menü «Bearbeiten» → «Aktualisieren» | lädt die Kundenliste neu | `TrCust` | Kern | `XT:119`, `XT:9-21` |
| Sprachliste, Wert in nicht vorhandenes Feld `grdUser.cbxWorkLang`, Schreibaufgabe mit Kennung `Transfer_xxxxx`, unsichtbare Knöpfe, leere Fläche `grdUser.pnlProcess`, leere Aktionen «Closing», «DeleteRows», übriges Menü «Bearbeiten», Banner-Knöpfe Rückgängig … Einfügen, «Datei» → «Beenden», Fuss «Abbrechen» | – | – | tot bzw. Rahmen | `XT:4-5`, `XT:10-20`, `XT:23-30`, `XT:71`, `XT:116`, `XT:118-132`, `XT:134-141`, `XT:168`, `XT:170-172`, `XT:204`, `XT:222-224` |
| Zugriff im Original | nur die Rolle 1 «System Admin» hat die Maske freigeschaltet (alle übrigen 20 Rollen: kein Zugriff) | `xst_ContextAccess` | Hinweis für die Übernahme der Rechte | `output/export/identity/xst_ContextAccess.json` (Context `ed740a25-…`) |

### 2.5 Nachtläufe (SQL-Agent, nach A30 1.1 bis 1.5)

| Job | Zeit | Inhalt | Rang |
|---|---|---|---|
| «XSDispo Close Rent Account no serialno» | 01:00 täglich | `AutoClose`: Mietartikel ohne Seriennummer zurückbuchen und schliessen | Kern (4.9) |
| «XSDispo Save Customer Rent Histroy» | 05:00 täglich | `History`: Tagesbestand und einmalige Verkäufe sichern | Kern (4.10) |
| «ABACUS Transfer Projektbuchungen» | 05:45 täglich | `usp_PROJ_TransferProjectCosts`: Verlauf als Projektbuchung in die Zwischendatenbank | Bereitstellung hier (4.10, Paket M6), Schreiben in die Zwischendatenbank im Abacus-Paket (Reg. C-070) |
| «XSDispo delete temp data» | 21:30 täglich | leert u. a. `tblCustRentAccountJournal_Tmp` | entfällt (W-Mk-06) |

### 2.6 Wer sonst das Mietkonto liest oder schreibt

| Teil | Was | Stand im Nachbau | Folge |
|---|---|---|---|
| Lager, Scanner, Box (`Remove`, `Store`, `SDsp_/SDsp2_WARE_SaveMoveOut/In`, `usp_WARE_BOX_SaveWarehouseBox`) | Lieferung beim Auslagern, Rücknahme beim Einlagern (`TBL/tblCustRentAccountDetail.sql:5`) | Modul Lager ist ein leeres Gerüst | (Gesamtplan 3.3) Statt der Befehle `RecordRentDelivery`, `RecordRentReturn` bucht das Lager über den modulinternen Vertrag `IRentLedger` in derselben Speicherung |
| Kundenlager (`CustomerWarehouse`, Art 2, `tblCustRentGoods*`) | Konten und Positionen der Lagermiete | nicht gebaut | Konten und Positionen der Art 2 werden mit übernommen (3.0, A-Mk-09); Maske und Güter folgen mit dem Kundenlager |
| Rechnung, Serienfakturierung | Mietperioden, Abschlussrechnung | gebaut, Port P-R10 mit Ersatz (`H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Application/Common/Ports/InvoiceRentSource.cs`) | Adapter (6.3) |
| Dossier | Abschlussprüfung R-27 | Port P-5 meldet `RentAccountKnown = false` (`H/src/Helios.Api/Integration/Project/Business/DossierClosingFactsAdapter.cs`) | Erweiterung des Adapters (6.3) |
| Auftrag | Debitor bei offenen Gütern gesperrt (AE R-39) | zurückgestellt bis zum Mietkonto | Port im Auftrag (6.4, VM-5) |
| Adresse, Cockpit-Reiter «Mietkonto» | offene Mietartikel des Kunden (`XA:303-311`, `XA:991-1018`) | Cockpit nicht gebaut (`H/docs/masken/stammdaten-paket-4.md:31-33`) | Suche `SearchRentAccounts` mit Kunde steht bereit |
| Rückmeldung | Buchung ins Mietkonto auskommentiert (`SP/usp_ORDE_SavePostOrder.sql:1272-1409`); Reste in `PostOrderDetail` | weggelassen (RM W-Rm-01) | nichts |
| Excel `Esp_EXCEL_Mietkonto*`, `Mietartikel*`, Reporting `usp_RPLL_15xx` | Auswertungen | nicht Teil dieses Entwurfs | späteres Paket «Auswertungen»; die Abfragen in 6.2 liefern die Daten |

### 2.7 Anordnung im Nachbau (gleicher Ort, neues Aussehen)

Kein dauernd sichtbarer Trefferbereich: wie im Original ein geladener Bestand mit Suche (Dialog)
und Blättern (`_auftrag-bau.md`, «Stand nach Welle 6»).

- **Mietkonto:** Werkzeugleiste «Drucken», «Suchen» (F3), «Aktualisieren»; rechts daneben das
  Blättern «‹ Konto 2 von 5 ›» mit dem Kunden (Name, Kundennummer). Darunter drei gestapelte Bereiche
  in der Höhe des Originals (14 % / 26 % / 60 %), je mit Kopfzeile und eigener Rolle: Übersicht,
  Leiste «Mietkonto Detail» + Positionen, Leiste «Mietkonto Journal» + Journal. Alle Tabellen
  `Table singleLine`. Breiten der Positionen: Auftrag `w-24` (Schreibweise «300-00001»,
  `H/web/src/lib/orderNumber.ts`), Arbeitsschrittnr. `w-16`, Artikelnr. `w-24`, Artikel Rest,
  Menge `w-16`, Menge (Rücknahme) `w-24`, Saldo `w-16`, Datum (Eingang) `w-24`, geschlossen `w-14`,
  CRE `w-24`, MOD `w-24`; bei 1280 px bleiben für «Artikel» rund 330 px. Journal: «Typ» zeigt
  «Lieferung» bzw. «Rücknahme» (ganzer Text beim Darüberfahren), «Text» und «Artikel» teilen den Rest.
- **Suchdialog** 860 px breit, Kriterien zweispaltig (Beschriftung und Feld gemeinsam umbrechend),
  Treffer server-seitig geblättert, Saldo-Summe rechts über der Liste.
- **Transfer:** eine Seite mit drei Listen untereinander (Kunde, Quell Dossier, Ziel Dossier), je
  mit Suchfeld und einfacher Auswahl (Zeile markieren, kein Kästchen), darunter «Transfer» und die
  Meldung; während des Transfers ein Fortschritt «Auftrag n von m», nach einer Unterbrechung
  «Fortsetzen» (5). Bei 1280 × 760: je Liste 6 Zeilen sichtbar.

---

## 3. Datenmodell für den Nachbau

### 3.0 Zielmodul (Entscheid des Entwurfs)

Das Mietkonto wird **Teil des Moduls Lager** `Helios.Modules.Warehouse` (Schema `warehouse`),
Unterbereich `Rental`: Namensräume `Helios.Modules.Warehouse.Domain.Rental`, `…Application.Rental`,
`…Infrastructure.Persistence.Rental`, Tabellen `rent_*`, Rechte `warehouse.rent…`, Routen
`api/v1/warehouse/rent-…`. Gründe:

1. Ein Buch für zwei Masken: Mietkonto (Art 1) und Kundenlager (Art 2) teilen Konto, Position und
   Journal (`TBL/tblCustRentAccount.sql:6-21`; `SP/usp_CUST_InitRentAccountCustWarehouse.sql:310`).
2. Fast jede Bewegung entsteht mit einer Lagerbewegung in derselben Prozedur (`Remove:148-281`,
   `Store:332-350`); im Nachbau gibt es zwischen Modulen keine gemeinsame Transaktion (V 1.2). Im
   selben Modul bleiben Lagerbestand und Mietkonto atomar.
3. Das Gerüst steht und ist eingebunden: Projekte, `WarehouseDbContext` (Schema `warehouse`),
   Registrierung im Host und in der Übernahme, Testprojekt
   (`H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.Infrastructure/Persistence/WarehouseDbContext.cs:12-20`,
   `H/src/Helios.Api/Program.cs:1`, `:44`, `:66`; `H/tools/Helios.LegacyImport/Program.cs:1`;
   `H/tests/Helios.Modules.Warehouse.Tests/`).
4. WMS gehört zum Umfang (Entscheid des Auftraggebers vom 11.11.2026); die Menüpunkte stehen neben
   «Lager», «Lager Inventur», «Kundenlager» (`menu.json:206-230`, «Lager» `:219`).

Verworfen: ein eigenes Modul (zweites Gerüst, das Lager müsste jede Bewegung über eine Modulgrenze
buchen) und der Auftrag (das Konto ist kundenbezogen, nicht auftragsbezogen; der Auftrag ist schon
gross). Die späteren Lager-Pakete legen ihre Dateien ausserhalb der Ordner `Rental` an. (Gesamtplan 1) Bestätigt;
die Ports des Mietkontos liegen in `…Application/Rental/Common/Ports/` (Namensraum
`Helios.Modules.Warehouse.Application.Rental.Common.Ports`), die Lesespeicher in `…Infrastructure/Rental/<Teil>/`,
die Controller in `…Api/Rental/<Teil>/`.

### 3.1 `RentAccount` (Tabelle `rent_accounts`; alt `tblCustRentAccount`, 15'910 Zeilen)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `RentAccountId` | ja | `intRentAccountID` → neu |
| `LegacyId` | `int?` | nein | `intRentAccountID` |
| `CustomerId` | `Guid` | ja | `intCustomerID` (Kunde, nur Id) |
| `Kind` | `RentAccountKind { Rent = 1, CustomerStorage = 2 }` | ja | `intType` (`Remove:159-166`; `SP/usp_CUST_InitRentAccountCustWarehouse.sql:310`) |
| `DepartmentId` | `Guid?` | nein | `intCompDepID` (Bereich bei der Anlage; nur Anzeige) |
| Mandant, Audit, Versionsmarke, `IsDeleted` | | | wie alle Tabellen (`H/docs/masken/_auftrag-maske.md:67-74`) |

Eindeutig: (Mandant, `CustomerId`, `Kind`) unter nicht gelöschten Konten (das Original sucht mit
`TOP 1`, `Remove:159`, `:182`). Nicht übernommen: Versicherung, Kommission, Prozentsatz,
Verantwortlich (W-Mk-03).

### 3.2 `RentAccountLine` (Tabelle `rent_account_lines`; alt `tblCustRentAccountDetail`, 74'965 Zeilen)

Eigenes Aggregat (je Kunde viele Positionen); das Journal hängt als Unterzeilen daran.

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id`, `LegacyId` | `RentAccountLineId`, `int?` | ja / nein | `intRentAccountDID` |
| `AccountId` | `RentAccountId` | ja | `intRentAccountID` |
| `ItemId` | `Guid` | ja | `intItemID` (Mietartikel) |
| `OrderId`, `TaskId` | `Guid`, `Guid` | ja | `intOrderID`, `intOrderTaskID` |
| `PositionId` | `Guid?` | nein | `intOrderDID` (Auftragsposition der ersten Lieferung) |
| `Quantity` | `decimal(10,2)` | ja | `decQty` (Summe der Lieferungen) |
| `ReturnedQuantity` | `decimal(10,2)` | ja | `decQtyReturned` (Summe der Rücknahmen, Verkäufe, automatischen Rücknahmen) |
| `EnteredAt` | `DateTimeOffset` | ja | `dtmDateEntered` («Datum (Eingang)») |
| `IsClosed` | `bool` | ja | `IsClosed` |
| `ClosedReason`, `ClosedAt`, `ClosedByInvoiceId` | `RentCloseReason?`, `DateTimeOffset?`, `Guid?` | nein | neu |
| `LastInvoicedThrough`, `LastInvoiceId` | `DateOnly?`, `Guid?` | nein | neu: Kopie aus der Nachmeldung der Rechnung (4.7) |
| `LegacyBilledThrough` | `DateOnly?` | nein | neu: spätestes «bis» der Perioden im Altsystem (7.4) |
| `ItemGroupTypeNumber`, `IsWarehouseRent`, `HasSerialNumbers` | `int`, `bool`, `bool` | ja | Momentaufnahme des Artikels (Art der Artikelgruppe 1078, «Lagermiete», «Seriennummer»); nachts nachgeführt |
| Anzeigekopien (V K-3): `OrderNumber`, `OrderDate`, `TaskNumber`, `DossierId`, `DossierNumber`, `DepartmentId`, `BranchId`, `SchedulingDepartmentId`, `IsOrderDeleted` | `int`, `DateOnly`, `int`, `Guid?`, `long?`, `Guid`, `Guid?`, `Guid?`, `bool` | ja/nein | aus dem Auftrag; `intCompDepID`, `intCompDepBraID`; nur für die eigene Suche und Liste, nachts nachgeführt (R-27) |
| `TransferredFromOrderId`, `TransferredAt` | `Guid?`, `DateTimeOffset?` | nein | neu (4.11) |
| `Entries` | `IReadOnlyList<RentJournalEntry>` | | 3.3 |
| Audit | `CreatedBy`, `ModifiedBy` | | Spalten «CRE», «MOD» (`InitRA:171-172`) |

Abgeleitet: `Balance = Quantity − ReturnedQuantity` («Saldo», `InitRA:168`).

### 3.3 `RentJournalEntry` (Tabelle `rent_journal_entries`; alt `tblCustRentAccountJournal`, 1'609'772 Zeilen)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id`, `LegacyId` | `RentJournalEntryId`, `int?` | ja / nein | `intRAJournalID` |
| `LineId` | `RentAccountLineId` | ja | `intRentAccountDID` |
| `MoveType` | `RentMoveType { Delivery = 1, Return = 2 }` | ja | `intMoveType` (Liste 1009) |
| `Kind` | `RentEntryKind { Delivery = 1, Return = 2, Sale = 3, AutoReturn = 4, Correction = 5 }` | ja | neu; Altdaten aus dem Text (7.4). Ersetzt den Text «Verkauf» als Schalter (A30 Empfehlung 3) |
| `Quantity` | `decimal(10,2)` | ja | `decQty` (ohne Vorzeichen; die Richtung steht in `MoveType`, `Book:93-94`) |
| `ItemId` | `Guid` | ja | `intItemID` (beim Verkauf der Verkaufsartikel, `Sale:140`) |
| `PositionId` | `Guid?` | nein | `intOrderDID` (beim Verkauf die neue Verkaufsposition, `Sale:138`) |
| `Text` | `string` | ja | `strText` wie angezeigt («Lieferung: …», «Rücknahme: …», `Book:95`) |
| `ValueDate` | `DateOnly` | ja | `dtmValDate` («Datum (Valuta)») |
| `MovedAt` | `DateTimeOffset` | ja | `dtmMoveDate` + `dtmMoveTime` («Datum», «Zeit») |
| `Source` | `RentEntrySource { Legacy = 0, Manual = 1, Warehouse = 2, Job = 3 }` | ja | neu |
| `MovementId` | `Guid?` | nein | neu: Id der Lagerbewegung bei Quelle «Lager» (R-04); die Id der Journalzeile ist dann `RentDeterministicIds.MovementEntry(MovementId, LineId)` (8.3) |
| `IsRecordedInHistory`, `HistoryRunId` | `bool`, `Guid?` | ja / nein | neu; ersetzt den Merker 999'999'999 in `intInvoiceItemPeriodID` (`History:145-161`) |
| Audit | `CreatedBy` | | «CRE» |

Journalzeilen sind unveränderlich; korrigiert wird mit einer weiteren Buchung.

### 3.4 Mietverlauf (Tabellen `rent_history_runs`, `rent_history_entries`; alt `xst_trtCustRentHistory*`)

`RentHistoryRun`: `Id`, `RunDate DateOnly` (eindeutig je Mandant), `StartedAt`, `CompletedAt?`,
`EntryCount`, `Failed`. `RentHistoryEntry` (Unterzeile): `Id`, `ExportKey long` (eindeutig je
Mandant, 4.10 R-54), `Kind RentHistoryEntryKind { Balance = 1, Sale = 2 }`, `LineId`,
`JournalEntryId?` (nur Verkauf), `OrderId`, `OrderNumber`, `DossierId?`, `DossierNumber`, `CustomerId`,
`ItemId`, `Text` (Artikelbezeichnung, bei Verkauf «Verkauf » + Bezeichnung; `History:81`, `:114`),
`Quantity`, `ReturnedQuantity`, `Balance`, `UnitPrice`, `Amount` (`decimal(18,2)`),
`TaskDateFrom DateOnly`, `ResponsibleUserId?`, `DepartmentId`, `BranchId?`, `ExportedAt?`,
`ExportReference string?`. Summen je Lauf und je Dossier werden abgefragt, nicht gespeichert (W-Mk-07).
Nicht gespeichert: Referenz und Kontaktperson 2 des Auftrags (`History:91-92`; nur für die
Excel-Listen, das spätere Paket «Auswertungen» liest sie aus dem Auftrag).

### 3.5 `RentTransfer` (Tabellen `rent_transfers`, `rent_transfer_steps`; neu)

`RentTransfer`: `Id`, `SourceDossierId`, `TargetDossierId`, `State RentTransferState { Pending = 0,
Completed = 1, Interrupted = 2 }`, `MovedCount`, `Message`, `Steps`. `RentTransferStep`:
`SourceOrderId`, `NewOrderId` (vor dem ersten fremden Aufruf vergeben), `NewOrderNumber?`,
`LineIds` und `PositionIds` (JSON-Listen), `ChecklistId?`, `State RentTransferStepState { Open = 0,
OrderCreated = 1, Linked = 2, Done = 3 }`, `Error?`. Zweck: Der Transfer schreibt in Auftrag und
Dossier; ein gespeicherter Plan macht ihn fortsetzbar (V S-3, S-6).

### 3.6 Beziehungen, Eindeutigkeit, Indizes

| Tabelle | Index | Zweck |
|---|---|---|
| `rent_accounts` | (tenant, customer_id, kind) eindeutig, Filter nicht gelöscht; (tenant, legacy_id) eindeutig | Konto je Kunde und Art; Übernahme |
| `rent_account_lines` | (tenant, legacy_id) eindeutig; (tenant, account_id); (tenant, order_id); (tenant, task_id, item_id); (tenant, item_id); (tenant, dossier_number); (tenant, order_number); (tenant, order_date desc) gefiltert `is_closed = false`; (tenant, account_id) gefiltert `quantity <> returned_quantity` | Suche, Periodenquelle, Rücknahme je Auftrag und Artikel, Nachtläufe |
| `rent_journal_entries` | (tenant, legacy_id) eindeutig; (line_id, value_date); (tenant) gefiltert `is_recorded_in_history = false and kind in (3, 4)`; (tenant, movement_id) gefiltert `movement_id is not null` | Journal, Periodenrechnung, Verlauf, Wiederholung der Lagerbuchung (R-04) |
| `rent_history_runs` | (tenant, run_date) eindeutig | ein Lauf je Tag |
| `rent_history_entries` | (tenant, export_key) eindeutig; (run_id); (tenant) gefiltert `exported_at is null` | Abacus ohne Doppelübergabe |
| `rent_transfers` | (tenant, source_dossier_id) | Protokoll |

Fremde Ids (Kunde, Artikel, Auftrag, Etappe, Position, Dossier, Rechnung, Bereich, Sparte, Benutzer)
tragen keinen Fremdschlüssel (V M-1). Eine Position gehört zu genau einem Konto; Etappe und Artikel
bestimmen beim Liefern die Position (R-02); in den Altdaten kann es mehrere geben (7.4), deshalb ist
(task, item) nicht eindeutig.

### 3.7 Zustände einer Position

| Zustand | Bedingung | Wirkung |
|---|---|---|
| offen | nicht geschlossen, Saldo > 0 | Mietperioden laufen; Dossier nicht abschliessbar (R-43); Debitor gesperrt (R-44) |
| ausgeglichen | nicht geschlossen, Saldo = 0 | noch zu fakturieren bis zum Mietende (R-30); Dossier abschliessbar; Debitor frei |
| geschlossen | `IsClosed` mit Grund (von Hand, Verkauf, automatische Rücknahme, Abschlussrechnung, Altdaten) | keine Perioden, keine Buchung; «Konto öffnen» stellt den vorigen Zustand her |

Saldo < 0 (Rücknahme grösser als Lieferung) kommt nur in Altdaten vor; er gilt für Perioden und Läufe
als 0 und steht im Bericht der Übernahme.

### 3.8 Rechte (Präfixe für `MenuCatalog.cs`)

| Recht | Was | Original |
|---|---|---|
| `warehouse.rentaccounts.view` | Maske öffnen, suchen, laden, Journal, drucken | Zugriff auf die Maske |
| `warehouse.rentaccounts.edit` | «Offener Saldo Verkauf» | jeder Benutzer der Maske (`XR:496`) |
| `warehouse.rentaccounts.manage` (Zusatzrecht) | «Buchung», «Konto schliessen», «Konto öffnen» | fest Rollen-Id 1 «System Admin» und 35 «Disposition mit Rechnugstellung» (`XR:203-211`; Namen aus `output/export/identity/tblRole.json`); Nachbau: Zusatzrecht aus dem Schalter «Löschen» der Zugriffsberechtigung (Muster C-052, `MenuCatalog.cs:89-93`). «Löschen» der Maske haben heute 15 Rollen; er wirkt in der Maske sonst nicht (es gibt kein Löschen). Damit der Kreis gleich bleibt, setzt der Administrator nach der Übernahme «Löschen» nur bei den Rollen 1 und 35 – Frage 2 |
| `warehouse.renttransfer.view` / `.edit` | Maske «Transfer Mietartikel» öffnen / ausführen; ausführen verlangt zusätzlich `order.orders.edit` und `project.dossiers.edit` (V M-9; `EnsureDossierOrderLink` prüft das Recht des Dossiers) | Zugriff auf die Maske; heute nur Rolle 1 (2.4) |
| `system.administrator` | Bereich in der Suche frei wählen; Projektbuchungen bereitstellen | `%ISADMINISTRATOR%` (`XR:5`) |

Angebote an andere Module ohne Route verlangen nur eine Anmeldung (V M-9). Die Nachtläufe laufen mit
den Systembenutzern `system:rent-auto-close`, `system:rent-history`, `system:rent-refresh`
(`IBackgroundRunner`, `H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IBackgroundRunner.cs`).

---

## 4. Regeln und Rechnungen

### 4.1 Lieferung und Rücknahme aus dem Lager ((Gesamtplan) modulinterner Vertrag `IRentLedger`, Gesamtplan 3.3)

| Nr. | Regel | Original |
|---|---|---|
| R-01 | Ins Mietkonto gehört eine Bewegung, wenn der Artikel eine Artikelgruppe der Art 3 «Miete» oder 9 «Hilfsmaterial» ohne «Lagermiete» hat und eine Auftragsposition angegeben ist. | `Remove:148-157` |
| R-02 | Lieferung: Konto der Art «Miete» des Kunden des Auftrags (anlegen, wenn keines besteht); Position zu Konto, Artikel und Etappe (anlegen mit Menge, Rücknahme 0, Eingang = jetzt), sonst Menge erhöhen; Journal «Lieferung», Art 1, Valuta wie gemeldet (ohne: heute). | `Remove:159-247` |
| R-03 | Rücknahme: verteilt die Menge auf die nicht ausgeglichenen Positionen desselben Auftrags und Artikels in der Reihenfolge des Eingangs (älteste zuerst), je höchstens bis zum Saldo; Journal «Rücknahme», Art 2. Ein Rest, der auf keine Position passt, wird übergangen wie im Original (`Store:332-527`); die Buchung wird nicht abgelehnt (Gesamtplan 3.3, Lager-Welle W1). | `Store:332-350`, Teilmengen `Store:380-460` (nur per Suche gelesen) |
| R-04 | Jede Bewegung trägt die Id der Lagerbewegung (`MovementId`, 3.3); die Journalzeile je Position erhält die Id `RentDeterministicIds.MovementEntry(MovementId, LineId)`. Vor dem Buchen prüft der Befehl je Zielposition `HasEntryAsync`; dieselbe Bewegung ein zweites Mal ändert nichts und meldet die schon gebuchten Positionen (V S-3). | neu |
| R-05 | Ist die gefundene Position geschlossen, legt die Lieferung eine neue Position an (Gesamtplan 3.3, Lager-Welle W1; Original: die Suche prüft `IsClosed` nicht und erhöht auch die Menge einer geschlossenen Position, die in keiner Mietperiode erscheint). | `Remove:185-220` |
| R-06 | «Menge beim Kunden» eines Artikels ist abgeleitet: Summe der Salden der nicht gelöschten Positionen; der Zähler am Artikel entfällt (W-Mk-05). | `FN/udf_ITEM_GetItemRentAtCustomerQty.sql:17-24`; `Remove:275-281`; `Book:56-59`, `:77-80` |

### 4.2 Buchung von Hand (Dialog «Güter»)

| Nr. | Regel | Original |
|---|---|---|
| R-07 | Nur auf eine nicht geschlossene Position; sonst Meldung (Original: ohne Meldung keine Wirkung, F-03). | `Book:44`, `:113` |
| R-08 | Typ ist Pflicht. Lieferung: `Quantity += q`. Rücknahme: `ReturnedQuantity += q`. `q > 0`, höchstens zwei Nachkommastellen; eine Rücknahme über den Saldo wird abgelehnt (Original: Dialog verlangt eine ganze Zahl ≥ 0; die Prozedur kürzt die Rücknahme still auf den Saldo, F-04). | `XR:197-199`, `XR:349`; `Book:46-81` |
| R-09 | Journal: Text «Lieferung: » bzw. «Rücknahme: » + Buchungstext, ohne Buchungstext «Lieferung» bzw. «Rücknahme» (Original: Text leer, `NULL`), Valuta aus dem Dialog (Pflicht, Vorgabe heute), Datum und Zeit jetzt, Quelle «von Hand». | `Book:84-112`, `:95` |
| R-10 | Recht `warehouse.rentaccounts.manage`; Versionsmarke der Position (409 bei Konflikt). | `XR:209-211` |

### 4.3 Konto schliessen, Konto öffnen

| Nr. | Regel | Original |
|---|---|---|
| R-11 | «Konto schliessen» nur bei offener Position mit Saldo > 0 ((Gesamtplan) geprüft im Befehl der Maske; `RentAccountLine.Close` selbst prüft keinen Saldo, weil das Kundenlager ohne Saldo-Bedingung schliesst, KE R-KL-18); setzt `IsClosed`, Grund «von Hand». Rechnungen werden nicht geändert (Original setzt «letzte Rechnung» an der jüngsten Periode und Rechnungsposition, auch an definitiven Rechnungen, F-05). | `XR:200-202`; `OpenClose:31-62` |
| R-12 | «Konto öffnen» nur bei geschlossener Position; löscht Kennzeichen und Grund (Original: ohne Bedingung; setzt «letzte Rechnung» aller Perioden zurück, F-05). | `OpenClose:63-88` |
| R-13 | Beide mit `manage` und Versionsmarke; nach jeder Aktion wird die Anzeige neu geladen. | `XR:203-208`, `XR:111-141` |

### 4.4 Offener Saldo Verkauf

| Nr. | Regel | Original |
|---|---|---|
| R-14 | Nur offene Position mit Saldo > 0, nach Bestätigung («Offenen Saldo von n als Verkauf verrechnen?»; neu). Original: prüft nur «nicht geschlossen» und legt bei Saldo 0 eine Position mit Menge 0 an (F-06). | `Sale:43-46` |
| R-15 | Verkaufsartikel: der nicht gelöschte Artikel, dessen 4. Artikelnummer (ohne Leerstellen) gleich der Artikelnummer des Mietartikels ist (im Nachbau ein Hilfsartikel, `H/src/Modules/Helios.Modules.Item/Helios.Modules.Item.Application/Items/ItemDtos.cs:12`). Kein oder mehr als ein Treffer → Meldung (Original: Artikel 0 bzw. Abbruch mit Datenbankfehler, F-06). | `Sale:65-68` |
| R-16 | Neue Auftragsposition in Auftrag und Etappe der Mietposition: Menge = Liefermenge = Saldo, Faktor 0, Rabatt 0, Preis nach der Preisfindung des Auftrags (Preisliste des Auftrags, sonst des Kunden, sonst Einstellung «Rückfallpreisliste Verkauf» – vorbelegt mit der alten Liste 83 –, sonst Standardpreisliste) am Tag des Verkaufs; Fremdwährungspreis zum Kurs des Auftrags (Original: zum Tageskurs der Kundenwährung, F-06); Netto = Gesamt = Menge × Preis; Status 30. | `Sale:51-62`, `:70-128`; `FN/udf_ITEM_GetItemPrice.sql:17-46` |
| R-17 | Journal Art 2, Eintragsart «Verkauf», Menge = Saldo, Text «Verkauf ausstehender Saldo», Valuta heute, Artikel = Verkaufsartikel, Position = neue Verkaufsposition. | `Sale:132-160` |
| R-18 | Position: `ReturnedQuantity = Quantity`, geschlossen mit Grund «Verkauf». Keine Änderung an Rechnungen (F-05). Seriennummern auf «verkauft» setzt das Lager, sobald es Seriennummern führt (Port `IRentSerialNumbers`, bis dahin ohne Wirkung). | `Sale:163-191`, `:196-248` |
| R-19 | Die Id der Verkaufsposition wird aus der Positions-Id und der Anzahl der bisherigen Journalzeilen «Verkauf» dieser Position abgeleitet (`RentDeterministicIds.SalePosition`, Namens-UUID). Nicht aus der Versionsmarke: Sie ist `xmin` und ändert sich auch durch den Nachtlauf R-27; ein Wiederholen nach einem Abbruch in Schritt (c) ergäbe sonst eine zweite Position. Ein wiederholter Befehl legt keine zweite Position an; nach «Konto öffnen» ergibt ein neuer Verkauf eine neue Id. Recht `warehouse.rentaccounts.edit`. | neu (V S-3) |

### 4.5 Suche, Laden, Anzeige

| Nr. | Regel | Original |
|---|---|---|
| R-20 | Gesucht werden nur Positionen von Konten der Art «Miete» und von nicht gelöschten Aufträgen. Original: zusätzlich muss der Auftrag eine Position mit einem Artikel der Art 3 haben (Verbund über Etappe und Auftragsposition); Positionen mit Artikel der Art 9 erscheinen nur in solchen Aufträgen. Nachbau ohne Abfrage des Auftrags: Positionen, deren Artikel (Momentaufnahme `ItemGroupTypeNumber`) Art 3 oder 9 ist (Annahme). | `OrdertList:89-106`, `:179` |
| R-21 | Bereich: Nicht-Administratoren suchen immer im eigenen Bereich (der Server setzt ihn); Administratoren wählen frei, leer = alle. Ein Bereich trifft, wenn er Bereich des Auftrags oder Dispositionsbereich der Etappe ist. Sparte = Sparte des Auftrags. Original: Bereich und Sparte **der Etappe** (`OT.intCompDepID`, `OT.intCompDepBraID`); die Etappe des Nachbaus führt keinen eigenen Bereich (`OrderTask.cs`, nur `SchedulingDepartmentId`), deshalb der Auftrag. | `XR:5`, `XR:60`; `OrdertList:111-119` |
| R-22 | Kunde = Kunde des Kontos (Original: Kunde des Auftrags, sonst des Dossiers; gleich, solange der Debitor bei offenen Gütern gesperrt ist, R-44). Dossier-Nr., Auftr.-Nr., Artikel: genau. | `OrdertList:121-139` |
| R-23 | Saldo-Status je Position: 1 Menge ≠ Rücknahme, 2 Menge = Rücknahme, 3 alle; Pflicht, Vorgabe 1 (Original liefert ohne Wahl nichts, F-01). | `OrdertList:32`, `:185-307`; `XR:73` |
| R-24 | Trefferzeile je Konto, Auftrag und Artikel mit den Summen der gefilterten Positionen (Original: je Position, A-Mk-08); sortiert nach Auftragsdatum absteigend, dann Auftragsnummer; geblättert (50 je Seite); dazu der Gesamtsaldo aller Treffer. Dossiers werden nicht nach «aktiv» gefiltert (Original: nur aktive, `OrdertList:105`; inaktive bleiben lesbar, Reg. C-046 b; Annahme). | `OrdertList:221`, `:223-243` |
| R-25 | «Ok» lädt höchstens 500 angehakte Zeilen (Einstellung). Übersicht je Konto, Auftrag, Artikel mit den Summen aller nicht gelöschten Positionen dieses Auftrags und Artikels; Positionen nach Auftrag, Etappe, Artikeltext; Journal der gewählten Position nach Valuta und Datum absteigend, beim Wählen nachgeladen (A-Mk-03). Das Journal zeigt alle Buchungen (Original: nur solche, deren Artikel einen Text in der Arbeitssprache hat, F-02). | `InitRA:54-55`, `:119-153`, `:189`, `:230-237` |
| R-26 | Kopfzeile des Kontos: Kundenname und Kundennummer (Original: Name, Vorname, Adresse, PLZ, Ort, Abacus-Nr., `InitRA:74`). | – |
| R-27 | Anzeigekopien (Auftrags-, Etappen-, Dossiernummer, Datum, Bereich, Sparte, Dispositionsbereich, «Auftrag gelöscht») setzt der Befehl beim Anlegen und Umziehen; der Nachtlauf `RefreshRentLineReferences` gleicht die nicht geschlossenen Positionen täglich mit dem Auftrag ab. Für die Rechnung gilt nie die Kopie, sondern die Wahrheit des Auftrags (R-30). | neu (V K-3, S-4) |

### 4.6 Mietperioden für die Rechnung (Periodenquelle, Angebot `ListOpenRentPeriods`)

**Befund.** Das Original rechnet die Perioden in zwei Prozeduren verschieden: die Einzelrechnung mit
`MR2` (Rasterschleife aktiv, erster Halbmonat mit Bewegung zählt 1, jeder weitere ohne Bewegung 0.5,
`MR2:295-337`, `:437`, `:459-463`), die Serie mit `MR3` (Schleife seit 2011 stillgelegt, Periode über
ganze Monatsdifferenzen in einer `int`-Variablen, Ende = Stichtag, `MR3:317-319`, `:508-509`,
`:519-557`). Nachgerechnet (aus dem Code, nicht an Daten geprüft) hängt die Periodenzahl der Serie
vom Lauftag ab und wird für einen Folgemonat ohne Bewegung 0 (Beispiel B3). Die Excel-Auswertung
«Serienfakturierung Vergleich» vergleicht jeden Lauf mit der Vorrechnung
(`SP/Esp_EXCEL_SerienfakturierungVergleich.sql:14-16`, `:940-962`); vermutlich wird heute von Hand
korrigiert (Annahme). RE R-82 überlässt die Regel diesem Entwurf. Der Nachbau rechnet mit **einer**
Regel für Einzelrechnung und Serie (F-08, A-Mk-04); sie ist eine reine Funktion (4.14) und wird in der
Übernahme gegen die fakturierten Perioden der Altdaten verglichen (7.6). Frage 1.

| Nr. | Regel | Original |
|---|---|---|
| R-30 | Positionen: alle nicht gelöschten, nicht geschlossenen Positionen der nicht gelöschten Aufträge des Dossiers (über den Auftrag, mit Unteraufträgen), wahlweise nur der genannten Aufträge; beider Kontoarten. Saldo > 0, oder Saldo = 0 und das Mietende (letzte Rückgabe) liegt nach dem fakturierten Ende (Original: Saldo = 0 und noch keine Periode mit «Abschlussrechnung»). | `MR3:205-230` |
| R-31 | Fakturiert bis `F` = das Späteste aus `LegacyBilledThrough`, `LastInvoicedThrough` und dem spätesten «bis» der Perioden auf nicht gelöschten Rechnungen (auch Entwürfen; RE R-86), wie die Rechnung es meldet (`ListRentLineBillings`, 6.4). | `MR3:264-284` |
| R-32 | Beginn `S` = `F` + 1 Tag; ohne `F` das Frühere aus Valuta der ersten Bewegung und Eingangsdatum. | `MR3:284-305` |
| R-33 | Raster: Mietartikel (ohne Lagermiete) in Halbmonaten 1.–15. und 16.–Monatsende, je Zelle Periode 0.5; Lagermiete in Kalendermonaten, je Zelle 1. Die Abrechnungsrhythmen am Kunden wirken nicht (wie im Original, W-Mk-09). | `MR3:328-356`, `:255-259`, `:462` |
| R-34 | Fakturierbar sind die Zellen ab der Zelle, die `S` enthält (angebrochen = ganz), bis zur letzten Zelle, die spätestens am Periodenende `E` endet. Ist die Position ganz zurückgegeben und liegt die letzte Rückgabe `R` spätestens am `E`, gehört die Zelle mit `R` dazu (Mietende), auch wenn sie nach `E` endet. | `MR2:334-337` (Abbruch vor unvollständiger Zelle) |
| R-35 | Menge einer Zelle = höchster Saldo innerhalb der Zelle (Saldo bei Beginn und am Ende jedes Tages mit Bewegung, Bewegungen nach Valuta). Zellen mit Menge ≤ 0 werden nicht fakturiert. | Original: Saldo nach der letzten Bewegung (`MR3:431-449`); Annahme, Frage 1 |
| R-36 | Aufeinanderfolgende Zellen gleicher Menge bilden eine Periodenzeile: «von» = späteres aus `S` und Zellbeginn, «bis» = Ende der letzten Zelle, Periode = Summe der Zellen (zwei Stellen), Menge. | `MR2:413-481` |
| R-37 | «Rücklieferungen» (`HasReturns`) = die Zeile enthält eine Rücknahme, einen Verkauf oder eine automatische Rücknahme; «Abschlussrechnung» (`IsFinalInvoice`) = die Zeile enthält die Zelle mit `R` einer ganz zurückgegebenen Position. | `SP/usp_INVOv3_InitNewInvoiceSeries.sql:1059`; RE 3.2 |
| R-38 | Keine Nebenwirkung, gleiches Ergebnis bei gleichem Stand (Original: der Vorschlag schreibt ins Journal und in Hilfstabellen, F-09). Das «bis» ist immer ein Zellende, deshalb wird nichts doppelt fakturiert (Original: «bis» = Stichtag, F-08). | `MR3:596-597`; `SP/usp_INVOv3_InitNewInvoiceSeries.sql:278-285` |
| R-39 | Mindestmenge, Preis, MwSt. und Zusammenfassen je Etappe und Artikel bleiben bei der Rechnung (RE R-82, `InvoiceLineProposal.cs:83-122`). | – |

**Beispiele** (Pflichttests von `RentPeriodCalculator`; Mietartikel, Lieferung 10 Stück, Valuta und
Eingang 05.03.2026; «Original» = `MR3` von Hand nachgerechnet, nicht an Daten geprüft):

| Fall | Stand | Nachbau | Original (Serie) |
|---|---|---|---|
| B1 | nie fakturiert, `E` 31.03. | 05.03.–31.03., 10 × 1.0 | 05.03.–31.03., Periode 0.5 |
| B2 | nie fakturiert, `E` 20.03. | 05.03.–15.03., 10 × 0.5 | 05.03.–20.03., 0.5 |
| B3 | fakturiert bis 31.03., `E` 30.04. | 01.04.–30.04., 10 × 1.0 | 01.04.–30.04., Periode 0 |
| B4 | fakturiert bis 31.03., `E` 30.06. | 01.04.–30.06., 10 × 3.0 | 01.04.–30.06., 2 |
| B5 | wie B3, Rücknahme 4 am 10.04. | 01.04.–15.04. 10 × 0.5 (Rücklieferung); 16.04.–30.04. 6 × 0.5 | 01.04.–30.04., 6 × 1 |
| B6 | wie B3, Rücknahme 10 am 08.04., `E` 10.04. | 01.04.–15.04., 10 × 0.5, Abschlussrechnung | nichts (Menge 0); die Position bleibt offen |
| B7 | Lagermiete, Eingang 20.01., nie fakturiert, `E` 31.03. | 20.01.–31.03., × 3.0 | 20.01.–31.03., 2 |
| B8 | fakturiert bis 15.02.2028, `E` 29.02.2028 | 16.02.–29.02., × 0.5 (Schaltjahr) | – |
| B9 | `E` vor `S` | nichts | – |
| B10 | Saldo −2 (Altdaten) | nichts; Position im Bericht | – |

### 4.7 Nachmeldung der Rechnung (Angebot `ConfirmRentInvoiced`; RE R-87)

| Nr. | Regel | Original |
|---|---|---|
| R-40 | Nach dem Abschliessen meldet die Rechnung je Periode Position, Menge, Periode, von, bis, «Abschlussrechnung». Das Mietkonto setzt `LastInvoicedThrough` (Spätestes) und `LastInvoiceId`. | `SP/usp_INVO_SaveInvoice.sql:962-1007` |
| R-41 | Die Position wird geschlossen (Grund «Abschlussrechnung», mit Rechnung), wenn eine Periode «Abschlussrechnung» trägt oder die Position ganz zurückgegeben ist und das gemeldete «bis» die letzte Rückgabe erreicht (Original: schon wenn die Position beim Speichern ganz zurückgegeben ist, ohne Blick auf «bis»; Annahme, Frage 1). Wiederholbar; unbekannte Positionen werden gezählt und übergangen. | `:1013-1026` |
| R-42 | Gemeldet wird nur beim Abschliessen, nicht beim Speichern eines Entwurfs (Original schliesst schon beim Speichern und öffnet beim Löschen der Rechnung nicht wieder, F-10). Löschen einer Rechnung öffnet keine Position (wie heute). Stornieren (definitive Storno-Gutschrift mit unveränderter Abschrift, Reg. C-092) gibt die Perioden frei: Sie zählen in `ListRentLineBillings` und in der Sperre nicht mehr, «fakturiert bis» geht zurück, und eine von der stornierten Rechnung geschlossene Position ist wieder offen. | `SP/usp_INVO_DeleteInvoice.sql:134-176` |

### 4.8 Dossier, Auftrag, Bestand

| Nr. | Regel | Original |
|---|---|---|
| R-43 | Dossier: «offener Mietartikel» = Position eines nicht gelöschten Auftrags des Dossiers, nicht geschlossen, Menge > Rücknahme, nicht «Lagermiete»; dann kein Abschluss (DE R-27). | `SP/usp_PROJ_GetMaxDateForClosing.sql:26-43` |
| R-44 | Auftrag: «offene Güter» = Position des Auftrags, nicht geschlossen, Menge ≠ Rücknahme (beide Kontoarten); dann ist der Debitor gesperrt (AE R-39). | `SP/usp_ORDE_InitGetOrder.sql:332-344` |
| R-45 | Menge beim Kunden je Artikel: R-06. | – |

### 4.9 Nachtlauf «Mietkonto automatisch schliessen» (01:00)

| Nr. | Regel | Original |
|---|---|---|
| R-46 | Auswahl: Positionen mit nicht gelöschter Auftragsposition, Artikelgruppe Art 3 ohne Lagermiete, Artikel ohne Seriennummer, Saldo > 0; auch geschlossene (wie Original). Je Mandant. | `AutoClose:36-49` (Original: Saldo ≠ 0, fest Firma 1, F-11) |
| R-47 | Buchung Art 2, Eintragsart «automatische Rücknahme», Menge = Saldo, Text «Automatische Rücknahme, Mietkonto schliessen (Verkauf)», Valuta = späteste Valuta des Journals + 1 Tag (ohne Journal: Eingang + 1; Original: Positionen ohne Journalzeile wählt der Lauf gar nicht aus, F-11), Datum und Zeit der Bewegung jetzt (Original: Datum = Valuta), Quelle «Lauf». | `AutoClose:29-52`, `:59-90`, `:75` |
| R-48 | `ReturnedQuantity = Quantity`, geschlossen mit Grund «automatische Rücknahme». | `AutoClose:92-99` |
| R-49 | Wirkung: Solche Positionen liefern danach keine Mietperioden; die Rechnung fakturiert die Auftragsposition selbst (RE R-20 Stufe 5), der Mietverlauf meldet einmal «Verkauf» an Abacus (R-52). Scheitert eine Position, laufen die übrigen; Protokoll mit Anzahlen. | nach A30 1.2 |

### 4.10 Nachtlauf «Mietverlauf sichern» (05:00) und Projektbuchungen

| Nr. | Regel | Original |
|---|---|---|
| R-50 | Ein Lauf je Mandant und Tag; besteht er schon, geschieht nichts (wiederholbar; Original: jeder Aufruf legt einen weiteren Lauf an, keine Sperre). Ein ausgefallener Tag wird nicht nachgeholt (wie Original). | `History:177-189` (neu: die Sperre) |
| R-51 | Bestand: je nicht geschlossene Position mit Artikelgruppe Art 3 ohne Lagermiete, Saldo > 0 (Original: ≠ 0; negative Salden gibt es nur in Altdaten und gelten als 0, 3.7), Auftragsposition vorhanden (Original prüft deren Löschung nicht) und Dossier vorhanden: Eintrag «Bestand» mit Menge, Rücknahme, Saldo, Preis der Auftragsposition, Betrag = R2(Saldo × Preis), «Datum von» der Etappe, Auftrags- und Dossiernummer, Kunde, Sachbearbeiter des Auftrags, Bereich, Sparte. | `History:23-99`, `:206`, `:252-297` |
| R-52 | Verkauf: je Journalzeile der Art «Verkauf» oder «automatische Rücknahme», noch nicht im Verlauf, deren Position geschlossen und ausgeglichen ist: Eintrag «Verkauf» mit Menge **der Journalzeile** (Original: ganze Liefermenge der Position, F-12), Betrag = R2(Menge × Preis); die Journalzeile wird als erfasst markiert. | `History:105-161` |
| R-53 | Summen je Lauf und je Dossier sind Abfragen. Läuft ein Lauf auf einen Fehler, ist er als gescheitert protokolliert (Original: stilles Zurückrollen, F-12). | `History:191-249`, `:304-308` |
| R-54 | `ExportKey`: fortlaufend je Mandant, beginnt nach dem alten Zähler `xst_AutoId` «xst_trtCustRentHistoryDetail» (7.2); damit bleibt der Quellschlüssel `xsdId` in der Zwischendatenbank eindeutig. | `History:252-297`; nach A30 1.4 |
| R-55 | Projektbuchung (Bereitstellung, Paket M6): je Verlaufseintrag ein Satz mit Datum = «Datum von» der Etappe (auch bei Verkauf), Dossiernummer, Leistungsart nach dem Bereich des Auftrags (alter Schlüssel; Einstellung, vorbelegt 4, 5, 6, 49, 50, 51 → 3403; 11 → 3405; 14 → 3407; 53 → 3413; fehlt sie, entsteht kein Satz und das Protokoll nennt den Bereich), Artikelnummer, Anzahl (Saldo; bei Verkauf die Menge), Ansatz = Preis der Preisliste (Einstellung, vorbelegt 83, Rückfall Standardpreisliste) am Lauftag, bei Bestand geteilt durch 30, Text des Eintrags, Kostenstelle = Nummer der Sparte des Auftrags dreistellig, Auftragsnummer, Mandantennummer (Einstellung, vorbelegt 20). Bereitgestellt werden nur Einträge, deren Stichtag nach dem 30.06.2024 liegt: bei Bestand das «Datum von» der Etappe, bei Verkauf das Erstelldatum des Eintrags (Einstellung `ProjectBooking:FirstDate`, vorbelegt 01.07.2024; wie Original, Mietpositionen aus älteren Etappen gehen also nie an Abacus). Die festen Werte der Zwischendatenbank (Status 1, TArt 170, ExpTArt 171, Gegenkostenstelle, Mitarbeiter- und Fahrzeugnummer 0) setzt das Abacus-Paket. | `SP/usp_PROJ_TransferProjectCosts.sql:39-100` (Datum `:50`, Stichtag `:99-100`); nach A30 1.4 |
| R-56 | Jeder Satz wird einmal übergeben: bereitgestellt werden nur nicht bestätigte, bestätigt wird mit dem Schlüssel (wiederholbar). Der Doppelfehler der Leistungsart 3413 entfällt. | nach A30 1.4 (`SP/usp_PROJ_TransferProjectCosts.sql:98`) |

### 4.11 Transfer Mietartikel

| Nr. | Regel | Original |
|---|---|---|
| R-60 | Kunden: Kunden mit mindestens einer offenen Position der Art «Miete» (Original: aktive Kunden mit irgendeiner Auftragsposition eines Mietartikels, auch längst zurückgegebener; Annahme). Suche nach Name oder Nummer, geblättert. | `TrCust:69-95` |
| R-61 | Quell-Dossiers: Dossiers der Aufträge mit offenen Positionen dieses Kunden (Konto des Kunden); Spalten Dossier-Nr., Name, Sachbearbeiter, Kunde; nach Nummer absteigend. Original: Dossiers, deren **Dossier**-Kunde der gewählte ist (die Kundenliste fragt dagegen den Kunden des Auftrags), mit einer nicht gelöschten Auftragsposition eines Mietartikels (Art 3, ohne Lagermiete) mit Mietkonto-Position, auch längst zurückgegebener (die Prüfung «offen» ist auskommentiert); Annahme. | `TrList:47-91`, `:70-72` |
| R-62 | Ziel-Dossiers: offene Dossiers desselben Bereichs wie die Quelle, ohne die Quelle; gesperrte (inaktive) sind gekennzeichnet und werden beim Transfer abgelehnt (R-63), weil die Suche `SearchDossierOptions` nur nach «offen» filtert. Original: alle nicht gelöschten Dossiers des Bereichs, auch abgeschlossene und die Quelle selbst (F-13). Suche nach Nummer und Name, geblättert. | `TrList:94-130` |
| R-63 | Vorbedingungen: Rechte nach 3.8; Bereich von Quelle und Ziel gleich, sonst Meldung (Original: tut nichts und meldet «0 Artikel …», F-13); Ziel ≠ Quelle, Ziel offen und nicht gesperrt (`RentDossier.IsOpen`, `IsLocked`; V 2.9); mindestens eine offene Position (nicht geschlossen, Saldo > 0, Art 3 ohne Lagermiete). Die Quelle darf gesperrt sein. | `Transfer:72`, `:118-131` |
| R-64 | Je Quellauftrag mit solchen Positionen (Original: je Auftrag der Quelle, auch ohne Mietartikel, F-13) ein neuer Auftrag im Ziel: Vorgaben aus dem Zieldossier wie `CreateOrder`, ohne Offerte; aus dem Quellauftrag Kunde, Kundenadresse, Kontakt (Original: Adress-Id im Kontaktfeld, F-13), Titel, Referenz, Kontaktperson, Kontaktart, Volumen, das Feld zu `strValue` (Original: Adress-Id, F-13), Rechnungsart, Pauschale netto/brutto (auch Fremdwährung), Rabatt 1 bis 4. | `Transfer:74-112` |
| R-65 | Je Quelletappe mit solchen Positionen eine neue Etappe (Original: alle in die eine Etappe des neuen Auftrags, deren Angaben jede Quelletappe überschreibt, F-13) mit Nummer, Status, Volumen, Daten, Zeiten, Dispositionsbereich, Transferstatus, Texten (als Kopie; Original: derselbe Textschlüssel); «In Disposition anzeigen» nein. | `Transfer:118-209` |
| R-66 | Die Auftragsposition jeder offenen Mietposition wird mit allen Werten kopiert (Rechnungsbezug leer, Herkunft = alte Position) und im Quellauftrag gelöscht (Original: Status 999, auch gelöschte und fakturierte Positionen, F-13). Mietposition: Auftrag, Etappe, Position und Anzeigekopien umgehängt, `TransferredFromOrderId`; das Journal bleibt unverändert (es hängt an der Position; das Original will Auftrag und Position der Journalzeilen umhängen, sucht sie aber erst nach dem Umhängen der Position mit den alten Schlüsseln und ändert so nichts, F-13). | `Transfer:213-305`, `:281-297` |
| R-67 | Der neue Auftrag erhält im Zieldossier die Checkliste des Quellauftrags (`EnsureDossierOrderLink`). | `Transfer:86-89` |
| R-68 | Meldung «n Artikel wurden von Dossier: X nach Dossier: Y transferiert.» (n = umgezogene Positionen). Der Transfer läuft Schritt für Schritt (je Quellauftrag ein Befehl, 5); scheitert ein Schritt, ist der Transfer «unterbrochen» mit Grund; «Fortsetzen» führt die offenen Schritte aus (V S-1, S-3, S-6). Danach lädt die Maske Quelle und Ziel neu. | `Transfer:279`, `:325` |

### 4.12 Druck «Mietartikelübersicht»

| Nr. | Regel | Original |
|---|---|---|
| R-70 | Gedruckt wird die geladene Auswahl (Original: die angehakten Suchtreffer). Je Kunde: Übersicht je Artikel (Menge, Rücknahme, Saldo, Anzahl Positionen), je Auftrag und Artikel die Summen, je Position «Auftrag-M<Etappe>» (z. B. «300-00001-M1»), Artikel, Mengen, Eingang, geschlossen, darunter das Journal. | `Print:80-244`; `CR:203-262` |
| R-71 | Journal im Druck: Buchungen derselben Position, Art, Valuta und Minute zusammengefasst; Text «Lieferung», «Verkauf» (Text enthält «Verkauf») oder «Rücknahme» (Original: «Rückname»); laufender Saldo = Summe mit Vorzeichen in der Reihenfolge Datum, Zeit (Original beginnt nach einem Saldo 0 neu mit der nächsten Menge, auch bei einer Rücknahme, F-07). | `Print:250-392` |
| R-72 | «Mit Seriennummern»: Abfrage vor dem Druck, nur wenn der Port `IRentSerialNumbers` verfügbar ist (WMS); sonst ausgeblendet (Original: Abfrage immer). | `CR:198-205`; `Print:401-414` |
| R-73 | Druckbild neu (die Berichtsdatei `MietartikelKontodetailListe.lst` liegt nicht vor), PDF über `IPdfRenderer` mit Drucklayout `GetEffectivePrintLayout(null, DepartmentId des Benutzers)`; Abnahme an einem Muster. | `CR:197`; `H/docs/druck/druckgrundlage.md` |

### 4.13 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Fehler | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Ohne «Saldo Status» wird `NULL` übergeben; keine der drei Verzweigungen läuft, die Suche liefert nichts. | `XR:73`; `OrdertList:32`, `:185`, `:246`, `:307` | Pflicht, Vorgabe 1 |
| F-02 | Das Journal der Maske zeigt nur Buchungen, deren Artikel einen Text in der Arbeitssprache hat (Bedingung auf die verbundene Tabelle). | `InitRA:230`, `:235` | alle Buchungen |
| F-03 | Buchung, Verkauf auf geschlossene Position: keine Wirkung, keine Meldung. | `Book:44`, `:113`; `Sale:43`, `:251` | Meldung |
| F-04 | Rücknahme über den Saldo wird still gekürzt; Menge 0 und negative Lieferungen gehen durch; Bewegungsart leer gilt als Rücknahme; Vorgabe der Bewegungsart im Quelltext `NUL`; ohne Buchungstext bleibt der Text der Journalzeile leer. | `Book:31`, `:46`, `:61-68`, `:95`; `XR:349` | Ablehnung, `q > 0`, Typ Pflicht, Text R-09 |
| F-05 | Schliessen, Öffnen und Verkauf ändern «letzte Rechnung» an Perioden und Rechnungspositionen, auch an definitiven Rechnungen. | `OpenClose:41-60`, `:73-87`; `Sale:172-191` | Rechnungen bleiben unverändert |
| F-06 | Saldoverkauf: ohne Verkaufsartikel Position mit Artikel 0; bei Saldo 0 Position mit Menge 0; Preis fest zur Firma 1; Fremdwährungspreis zum Kurs der Kundenwährung statt des Auftrags; «Menge beim Kunden» wird nicht vermindert. | `Sale:46`, `:65-68`, `:84-85`, `:62` | R-14 bis R-16, R-06 |
| F-07 | Laufender Saldo im Druck beginnt nach Saldo 0 neu mit der nächsten Menge, auch bei einer Rücknahme. | `Print:363-367` | Summe mit Vorzeichen |
| F-08 | Periodenquelle: zwei Rechenwege (Einzelrechnung `MR2`, Serie `MR3`); in `MR3` beendet ein `BREAK` ohne eigene Schleife die Verarbeitung **aller** weiteren Positionen, halbe Perioden gehen in `int` verloren, «bis» = Stichtag statt Rasterende (Rest der Zelle wird beim nächsten Lauf erneut gezählt), Periode hängt vom Lauftag ab. Die Rechnung wurde zuletzt am 25.11.2025 geändert (`MR3:545-557`); ältere fakturierte Perioden sind also nach einem anderen Stand gerechnet (wichtig für den Prüflauf 7.6). | `MR3:357-360`, `:519-557`, `:508-509`; `MR2:295`, `:437` | eine Regel 4.6 |
| F-09 | Der Rechnungsvorschlag schreibt: Journalspalte `intPostOrderTaskID` und Hilfstabelle `tblCustRentAccountJournal_Tmp`. | `SP/usp_INVOv3_InitNewInvoiceSeries.sql:278-285`; `MR3:596-597` | ohne Nebenwirkung (RE F-08) |
| F-10 | Ein Entwurf mit «Abschlussrechnung» schliesst die Position beim Speichern; Löschen der Rechnung öffnet sie nicht wieder. | `SP/usp_INVO_SaveInvoice.sql:1013-1026`; `SP/usp_INVO_DeleteInvoice.sql:134-176` | erst beim Abschliessen (R-42) |
| F-11 | Nachtlauf Schliessen: bei Rücknahme > Lieferung negative Rücknahme; Positionen ohne Journalzeile werden nie ausgewählt (die Auswahl läuft über das Journal), Valuta leer nur, wenn keine Journalzeile eine Valuta hat; Bewegungsdatum = Valuta statt Laufdatum; fest Firma 1 und Benutzer 1. | `AutoClose:22-23`, `:29-52`, `:47`, `:74-75` | R-46, R-47; je Mandant, Systembenutzer |
| F-12 | Mietverlauf «Verkauf»: Menge = ganze Liefermenge statt verkaufter Menge; Merker 999'999'999 in einer Rechnungsspalte; Text «Verkauf» als Schalter (auch ein von Hand getippter Buchungstext mit «Verkauf» zählt); Verkäufe ohne Dossier werden markiert, aber nie gemeldet; jeder Aufruf legt einen weiteren Lauf an; Fehler still zurückgerollt. | `History:115`, `:118`, `:141`, `:145-161`, `:177-189`, `:256`, `:304-308` | R-50, R-52, R-53, eigene Felder |
| F-13 | Transfer: bei anderem Bereich keine Wirkung mit Meldung «0 Artikel»; neuer Auftrag auch ohne Mietartikel; alle Positionen einer Quelle in einer Etappe; Kontakt und «Wert» erhalten die Adress-Id; auch gelöschte und fakturierte Positionen; gemeinsamer Textschlüssel; Ziel auch abgeschlossen oder die Quelle selbst; das Umhängen des Journals wirkt nicht (Reihenfolge der Anweisungen). | `Transfer:72`, `:74-89`, `:93-100`, `:125-126`, `:148`, `:190`, `:281-297`; `TrList:110-111` | R-62 bis R-66 |
| F-14 | Artikelauswahl der Suche über feste Artikelgruppen-Ids 2 bis 3. | `XR:35-42`; `SP/usp_ITEM_GetItem.sql:178-185` | Artikel der Art 3 «Miete» |
| F-15 | Suchdialog mit «Kundenlager» / «suche Offerte» beschriftet. | `XR:238` | Titel «Mietkonto suchen»; Gruppe «nach Daten suchen» bleibt (`XR:248`) |

### 4.14 Reine, getestete Funktionen (Paket M1, `…Warehouse.Domain/Rental/Rules/`)

`RentGrid` (Zelle eines Tages, Einheit je Raster), `RentPeriodCalculator` (4.6 mit den Fällen B1 bis
B10), `RentBalance` (Saldo an einem Tag, höchster Saldo in einem Zeitraum), `RentReturnAllocator`
(R-03), `RentRunningBalance` (R-71), `RentLineRules` (Kann schliessen / öffnen / verkaufen / buchen,
Kandidat für Nachtlauf und Verlauf, R-43, R-44), `RentLegacyEntryKinds` (7.4), `RentDeterministicIds`
(R-04, R-19; UUID Version 5 nach RFC 9562 mit festem Namensraum, im Projekt gibt es dafür noch keinen
Baustein). Jede Berichtigung F-xx hat einen Test, der das berichtigte Verhalten belegt.

---

## 5. Abläufe und Aktionen

| Aktion | Vorbedingung | Wirkung | Nebenwirkung | Über Modulgrenzen |
|---|---|---|---|---|
| Suchen (F3) | `view` | Trefferseite und Gesamtsaldo (R-20 bis R-24) | – | Namen von Kunde und Artikel gebündelt über Ports (V K-2) |
| Ok / Laden | `view`; ≤ 500 Schlüssel | Konten, Übersicht, Positionen (R-25) | – | wie oben |
| Journal einer Position | `view` | Buchungen (R-25) | – | Artikelnamen gebündelt |
| Buchung | `manage`, Version, R-07, R-08 | Menge oder Rücknahme, Journal | Anzeige neu laden | – |
| Konto schliessen / öffnen | `manage`, Version, R-11, R-12 | Kennzeichen, Grund | – | – |
| Offener Saldo Verkauf | `edit`, Version, R-14, R-15 | (a) Verkaufsartikel und Etappe lesen, (b) `AddRentalSalePosition` (Auftrag), (c) Journal, schliessen | neue fakturierbare Auftragsposition | V S-1: fremder Schreibaufruf vor den eigenen Änderungen; scheitert (c), wiederholt derselbe Klick ohne zweite Position (R-19) |
| Drucken | `view` | PDF der Auswahl (4.12) | – | Drucklayout über Port (Dokumente) |
| Periodenquelle | Anmeldung | Perioden (4.6) | keine | Auftrag (Aufträge des Dossiers), Rechnung (fakturiert bis) |
| Nachmeldung | Anmeldung | R-40, R-41 | – | Aufruf von der Rechnung (Nachmeldung, V S-2) |
| Nachtläufe | Systembenutzer | 4.9, 4.10, R-27 | Protokoll | Auftrag (Preise, Kopien), Artikel (Seriennummer) |
| Transfer | 3.8, R-63 | 4.11 | Protokoll `RentTransfer` | siehe Tabelle unten |
| Löschen | – | gibt es nicht (Original auch nicht) | – | – |

**Transfer über die Modulgrenzen.** Damit V S-1 gilt (vor dem fremden Schreibaufruf liegen keine
eigenen Änderungen offen; ein über `ISender` geschickter Befehl speichert sonst auch sie, V 1.2),
besteht der Transfer aus zwei Befehlen: `TransferRentItems` plant nur, `ResumeRentTransfer` führt je
Aufruf **einen** Quellauftrag aus. Die Oberfläche ruft `ResumeRentTransfer` so lange auf, bis der
Zustand «Completed» oder «Interrupted» ist, und zeigt den Fortschritt.

| Schritt | Wer | Was | Gespeichert |
|---|---|---|---|
| 1 | Mietkonto (`POST api/v1/warehouse/rent-transfers`, `TransferRentItems`) | Rechte, Dossiers über `IWarehouseNames.GetDossiersAsync` ((Gesamtplan) statt `IRentDossierDirectory.GetManyAsync`; Bereich, offen, gesperrt), Aufträge der Quelle über `IRentOrderDirectory.ListOrderIdsOfDossierAsync`, offene Positionen, Checklisten der Quellaufträge (`GetOrderChecklistsAsync`); legt `RentTransfer` mit je einem Schritt je Quellauftrag und vorab vergebener `NewOrderId` an; kein fremder Schreibaufruf | Klammer von `TransferRentItems`: der Plan (Zustand «Pending») |
| 2a | Mietkonto → Auftrag (`POST {id}/resume`, `ResumeRentTransfer`) | nächster offener Schritt: `TransferRentalOrder(NewOrderId, SourceOrderId, TargetDossierId, PositionIds)` (wiederholbar über `NewOrderId`, liefert die Zuordnung alt → neu) | Klammer des Auftrags: neuer Auftrag; eigene Änderungen liegen keine offen |
| 2b | Mietkonto → Dossier | `EnsureDossierOrderLink(TargetDossierId, NewOrderId, ChecklistId)` (wiederholbar) | Klammer des Dossiers: Verknüpfung und Schritte |
| 2c | Mietkonto | Positionen umhängen (R-66), Schritt «Done»; beim letzten Schritt Zustand «Completed» und Meldung (R-68) | Klammer von `ResumeRentTransfer` |

Fehlerfälle: Scheitert 2a, gibt `ResumeRentTransfer` Erfolg zurück, setzt den Schritt auf den Grund
und den Transfer auf «Interrupted» (gespeichert in seiner eigenen Klammer); die erledigten Schritte
bleiben gültig. Scheitert 2b, steht der Schritt auf «OrderCreated», der neue Auftrag besteht «ohne
Checkliste» (V S-6), der Transfer ist «Interrupted». «Fortsetzen» ruft `ResumeRentTransfer` erneut auf
und beginnt beim offenen Schritt; 2a und 2b sind wiederholbar (V S-3). Bricht die Verbindung zwischen
2a und 2c ab, holt derselbe Aufruf den Schritt nach.

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Ports des Mietkontos (`…Warehouse.Application/Common/Ports/`, Paket M1; Signaturen 8.4)

(Gesamtplan 3.1, 3.2) Ordner `…Application/Rental/Common/Ports/`. `IRentCustomerDirectory`, `IRentOrganisation` und
`IRentPrintLayoutSource` entfallen zugunsten der modulweiten Ports `IWarehouseNames` und
`IWarehousePrintLayoutSource`; `IRentItemCatalog` heisst `IRentItemPricing` und behält nur `FindSaleItemsAsync` und
`GetRatesAsync` (Stammdaten der Artikel über `IWarehouseItemCatalog`); `IRentDossierDirectory` verliert `GetManyAsync`
(`IWarehouseNames.GetDossiersAsync`). Der Administrator ist das Recht `system.administrator` (`ICurrentUser`), kein
Feld eines Ports.

| Port (Datei) | Anbieter | Wofür | Ersatz-Umsetzung (Kurzname) |
|---|---|---|---|
| `IRentOrderDirectory` (`RentOrderDirectory.cs`) | Auftrag | Aufträge des Dossiers, Kopien der Etappen, Positionen und Preise, Verkaufsposition, Transfer | Listen leer; Verkauf, Transfer: Fehler `rent_order_directory` |
| `IRentItemCatalog` (`RentItemCatalog.cs`) | Artikel | Nummer, Name, Art, Lagermiete, Seriennummer; Verkaufsartikel; Ansatz der Projektbuchung | leer; Verkauf scheitert mit Meldung |
| `IRentCustomerDirectory` (`RentCustomerDirectory.cs`) | Kunde | Namen und Nummern | leer (Anzeige ohne Namen) |
| `IRentDossierDirectory` (`RentDossierDirectory.cs`) | Dossier | Kurzangaben, Checklisten der Aufträge, Verknüpfung, Suche der Ziele | leer; Transfer: Fehler `rent_dossier_directory` |
| `IRentInvoicedPeriods` (`RentInvoicedPeriods.cs`) | Rechnung | fakturiert bis je Position (R-31) | leer (nur `LegacyBilledThrough`, `LastInvoicedThrough`) |
| `IRentOrganisation` (`RentOrganisation.cs`) | Systemverwaltung | Bereich und Administrator des Benutzers, Bereiche und Sparten, Benutzernamen und Abacus-Nummern | Bereich leer, kein Administrator |
| `IRentPrintLayoutSource` (`RentPrintLayoutSource.cs`) | Dokumente | Drucklayout | ohne Briefkopf |
| `IRentSerialNumbers` (`RentSerialNumbers.cs`) | Lager (WMS, nicht gebaut) | Seriennummern im Druck, «verkauft» beim Verkauf | `IsAvailable = false`, leer, Erfolg ohne Wirkung |

`GetRentalCapabilities` meldet die `IsAvailable` (V M-7); die Oberfläche blendet aus, was fehlt.

### 6.2 Angebote des Mietkontos (`…Warehouse.Application/Rental/Integration/`, Paket M3; ohne Route, nur Anmeldung; die Records der Angebote für Rechnung, Dossier und Auftrag legt M1 in `Rental/Common/RentalOfferContracts.cs` an, 8.2)

| Angebot | Aufrufer | Inhalt |
|---|---|---|
| `ListOpenRentPeriods(DossierId, OrderIds?, PeriodEnd)` | Rechnung (P-R10 `ListOpenPeriodsAsync`) | 4.6 |
| `ConfirmRentInvoiced(InvoiceId, Periods)` | Rechnung (`ConfirmInvoicedAsync`) | 4.7 |
| `GetDossierRentFacts(DossierId)` | Dossier (P-5), Rechnung (`HasOpenRentItemsAsync`) | R-43 |
| `GetOrderRentGoods(OrderId)` | Auftrag (VM-5); auch Route `GET orders/{orderId}/open-goods` für die Oberfläche | R-44 |
| (Gesamtplan: ersetzt durch den modulinternen Vertrag `IRentLedger`, Umsetzung im Paket MA) `RecordRentDelivery(Input)`, `RecordRentReturn(Input)` | Lager | R-01 bis R-05 |
| `GetRentItemQuantitiesAtCustomer(ItemIds)` | Lager, Auftrag (Bestand, AE R-29, später) | R-06 |
| `SearchRentAccounts` (Paket M2, Route) | Adresse-Cockpit (später) | R-20 bis R-24 |

### 6.3 Adapter im Host (Paket M5; Muster `_auftrag-bau.md`, «Muster für Ports»)

| Datei (`H/src/Helios.Api/Integration/…`) | Port | ruft (über `ISender`) |
|---|---|---|
| `Warehouse/Rental/RentOrderDirectoryAdapter.cs` | `IRentOrderDirectory` | `ListOrdersOfDossier`, `ListRentalTaskReferences`, `ListRentalPositions`, `AddRentalSalePosition`, `TransferRentalOrder` (6.4) |
| `Warehouse/Rental/RentItemPricingAdapter.cs` ((Gesamtplan) Port `IRentItemPricing`; `ListItemOptionsByIds` ruft der `WarehouseItemCatalogAdapter` von LK) | `IRentItemPricing` | `ListRentSaleItems` (6.4), `FindItemPrices(ItemIds, Date, PriceListLegacyId: …)` (Namensraum `Helios.Modules.Item.Application.Items`; «kein Preis» → `HasPrice = false`, Muster `AmortizationPriceSourceAdapter.cs`) |
| (Gesamtplan: entfällt, `WarehouseNamesAdapter` von LK) `Warehouse/Rental/RentCustomerDirectoryAdapter.cs` | `IRentCustomerDirectory` | `ListCustomerOptionsByIds` |
| `Warehouse/Rental/RentDossierDirectoryAdapter.cs` | `IRentDossierDirectory` | `GetDossierSummaries` (`Responsibles.ResponsibleUserId` = Sachbearbeiter, `IsOpen`, `IsLocked`), `GetOrderChecklistFlags`, `EnsureDossierOrderLink`, `SearchDossierOptions(Search, DepartmentId, OnlyOpen: true, Page, PageSize)`; `DossierOptionDto` trägt weder Kunde noch Sachbearbeiter noch Sperre, deshalb holt der Adapter für die Ids der Seite einmal `GetDossierSummaries` nach |
| `Warehouse/Rental/RentInvoicedPeriodsAdapter.cs` | `IRentInvoicedPeriods` | `ListRentLineBillings` (6.4) |
| (Gesamtplan: entfällt, `WarehouseNamesAdapter` von LK übernimmt Bereich, Bereiche und Benutzer) `Warehouse/Rental/RentOrganisationAdapter.cs` | `IRentOrganisation` | `GetUserInvoiceFlags` (Bereich, Administrator; für den Systembenutzer eines Nachtlaufs meldet sie `NotFoundError` → `RentUser(null, null, false)`), `ListDepartmentOptions(IncludeDeleted: true)`, `ListUserOptionsByIds`, `ListUserInvoiceFlagsByIds` (Abacus-Nummer) |
| (Gesamtplan: entfällt, `WarehousePrintLayoutSourceAdapter` von LK) `Warehouse/Rental/RentPrintLayoutSourceAdapter.cs` | `IRentPrintLayoutSource` | `GetEffectivePrintLayout` |
| `Invoice/Rental/InvoiceRentSourceAdapter.cs` (neuer Unterordner) | `IInvoiceRentSource` der Rechnung | `ListOpenRentPeriods`, `ConfirmRentInvoiced`, `GetDossierRentFacts`; Zuordnung `RentPeriodDto` → `RentPeriodLine` Feld für Feld; Lesefehler mit Ausnahme wie `InvoiceIntegrationSupport.cs`, `HasOpenRentItemsAsync` → `null` bei Fehler |
| `Warehouse/Rental/DossierRentLink.cs`, `DossierRentLinkAdapter.cs` ((Gesamtplan) Ordner `Rental` statt `Dossiers`) | Host-Schnittstelle wie `IDossierInvoiceLink` (`Integration/Invoice/Dossiers/DossierInvoiceLink.cs`) | `GetDossierRentFacts` |
| `Project/Business/DossierClosingFactsAdapter.cs` (ändern) | P-5 | zusätzlicher optionaler Parameter `IDossierRentLink? rent = null`; füllt `HasOpenRentItems`, `RentAccountKnown = true` |
| `Order/Orders/OrderRentGoodsAdapter.cs` | `IOrderRentGoods` (VM-5) | `GetOrderRentGoods` |
| (Gesamtplan) `Warehouse/Rental/RentalIntegrationRegistration.cs` (`AddWarehouseRentalIntegration`), `Warehouse/Rental/RentalConfiguration.cs` | – | Einstellungen (8.7) und alle Zeilen oben ausser der Rechnung; `WarehouseIntegrationRegistration.cs` legt Paket LK an, der Koordinator ruft daraus `AddWarehouseRentalIntegration` auf |

Listen werden in einem Aufruf je Antwort geholt und über 200 Ids aufgeteilt (V K-2, K-6).

### 6.4 Was in gebauten Modulen fehlt (Paket M5; ohne Route, nur Anmeldung, wiederholbar)

| Nr. | Wo | Was |
|---|---|---|
| VM-1 | Auftrag `…Order.Application/Integration/Rental/RentalOrderOffers.cs` (neu) | `ListRentalTaskReferences`, `ListRentalPositions` (Lesen, ≤ 200 Ids) |
| VM-2 | dieselbe Datei | `AddRentalSalePosition`: neue Position nach R-16 mit vorgegebener Id; besteht sie, Erfolg ohne Wirkung. Nutzt die Preisfindung des Auftrags (`IOrderPriceSource`) und die Neuberechnung wie `AddOrderPositions` (`…Order.Application/Tasks/OrderPositionCommands.cs:95-140`), übergeht aber nicht einen schon vorhandenen Artikel der Etappe |
| VM-3 | dieselbe Datei | `TransferRentalOrder`: R-64 bis R-66 in einem Befehl; Nummer aus dem Zähler des Bereichs; die Sperre des **Quell**dossiers gilt hier nicht, die des Ziels über P-2 schon; nutzt die vorhandenen Fabriken von `OrderEntry`, `OrderTask`, `OrderPosition` wie `CopyOrder`; ändert keine Domänendatei (fehlt eine Fabrik, nennt der Bericht sie; `OrderEntry.Create`, `OrderTask.Create`, `OrderPosition.Create` nehmen die Id schon entgegen); wiederholbar über `NewOrderId` (Rückgabe der Zuordnung aus `SourcePositionId`). Herkunft: `SourceTaskId`, `SourcePositionId` = alte Etappe bzw. Position; die Felder heissen im Auftrag «… des Referenzauftrags» und werden heute nur angezeigt (`…Order.Application/Tasks/OrderTaskDtos.cs:114`, `:310`; Annahme, im Bericht nennen) |
| VM-4 | Rechnung `…Invoice.Application/Rental/RentLineBillingQueries.cs` (neu) | `ListRentLineBillings`: je Position das späteste «bis» der Perioden (`InvoiceLinePeriod.RentAccountLineId`) auf nicht gelöschten Rechnungen der Art «Rechnung», ohne die Perioden unveränderter Abschriften einer definitiven Storno-Gutschrift (`SourceInvoiceId`, Reg. C-092); Index besteht (`InvoiceLinePeriodConfiguration.cs:42`) |
| VM-5 | Auftrag: `…Order.Application/Common/Ports/OrderRentGoods.cs` (neu); Prüfung im Handler von `UpdateOrder` (`…Order.Application/Orders/OrderCommands.cs:33`); Oberfläche `H/web/src/features/order/orders/OrderHeaderForm.tsx` | AE R-39: Debitor ändern abgelehnt (Regel `order.customer.rent_goods_open`, «Der Debitor kann nicht geändert werden, solange der Auftrag offene Güter im Mietkonto hat.»); Feld gesperrt nach `GET api/v1/warehouse/rent-accounts/orders/{orderId}/open-goods` ((Gesamtplan G-W22) Port und Prüfung im Server: Paket MV in W1; `OrderHeaderForm.tsx`: Paket MM in W2 zusammen mit der Route) |
| VM-6 | Artikel `…Item.Application/Items/RentSaleItemQueries.cs` (neu) | `ListRentSaleItems`: je Mietartikel die nicht gelöschten Artikel, deren 4. Nummer (getrimmt) gleich seiner Nummer ist |

Dossier und Systemverwaltung bieten alles Nötige schon (`GetDossierSummaries`,
`GetOrderChecklistFlags`, `EnsureDossierOrderLink`, `SearchDossierOptions`; `GetUserInvoiceFlags`,
`ListUserInvoiceFlagsByIds`, `ListDepartmentOptions`, `ListUserOptionsByIds`). Die Fähigkeit
`RentAccount` des Dossiers (`DossierIntegrationQueries.cs:57-63`) bleibt beim Koordinator (wie
`Invoices`); der Abschluss braucht sie nicht, er liest `RentAccountKnown`.

### 6.5 Aufrufe aus der Oberfläche (V M-8)

| Maske | Feld | Aufruf |
|---|---|---|
| Mietkonto, Suche | Bereich, Sparte | `GET api/v1/system/departments/options` |
| Mietkonto, Suche | Kunde | `GET api/v1/customer/customers/options` |
| Mietkonto, Suche | Artikel | `GET api/v1/item/items/options?groupTypeNumber=3` |
| Mietkonto | Saldo-Status, Typ | `GET api/v1/system/types/lookup/1355`, `…/1009` |
| Mietkonto | Doppelklick auf Auftrag | `openScreen('Order', { recordId })` (neu, Annahme) |
| Auftrag | Debitor gesperrt | `GET api/v1/warehouse/rent-accounts/orders/{orderId}/open-goods` |

---

## 7. Übernahme der Altdaten

### 7.1 Mengen (Tabellenköpfe, Zeile 2 der Dateien in `TBL/`)

| Alt-Tabelle | Zeilen | Grösse | Ziel | Befehl |
|---|---|---|---|---|
| `tblCustRentAccount` | 15'910 | 2.4 MB | `rent_accounts` | `rent-accounts` |
| `tblCustRentAccountDetail` | 74'965 | 13.5 MB | `rent_account_lines` | `rent-accounts` |
| `tblCustRentAccountJournal` | 1'609'772 | 376.4 MB | `rent_journal_entries` | `rent-journal` |
| `xst_AutoId` (Schlüssel `xst_trtCustRentHistoryDetail`) | 1 von rund 300 | – | Zähler `ExportKey` | `rent-history-counter` |
| `tblInvoiceItemPeriod` | 76'114 | 14.5 MB | Verweis `invoice_line_periods.rent_account_line_id` | `rent-links` (nach `invoices`) |
| `xst_trtCustRentHistoryDetail`, `…TotalProject`, `…Total`, `…Queue` | 6'209'330, 1'721'573, 1'226, 1'226 | 1'344 MB, 150 MB | – | nicht übernommen (Frage 3) |
| `tblCustRentAccountJournal_Tmp` | 3 | – | – | nicht übernommen |

Wie viele Konten und Positionen auf die Arten 1 und 2 und auf die Firma 1 entfallen, nennt erst der
Bericht der Übernahme (die Tabellenköpfe zählen nur gesamt).

### 7.2 Befehle, Reihenfolge, Aufruf

Vorher: `identity`, `departments`, `item-groups`, `items`, `customers`, `dossiers`, `orders`,
`order-tasks`, `order-positions` (alle Verweise über `LegacyId`). Danach:

```
python scripts/20_export_masterdata.py --only rent-accounts
python scripts/20_export_masterdata.py --only rent-journal
python scripts/20_export_masterdata.py --only rent-history-counter
Helios.LegacyImport rent-accounts --dir <Export-Ordner> --tenant <Guid> --dry-run --report
Helios.LegacyImport rent-accounts --dir <Export-Ordner> --tenant <Guid> --report
Helios.LegacyImport rent-journal --dir <Export-Ordner> --tenant <Guid> --report
Helios.LegacyImport rent-history-counter --dir <Export-Ordner> --tenant <Guid> --report
Helios.LegacyImport rent-links --dir <Export-Ordner> --tenant <Guid> --report        # nach «invoices»
Helios.LegacyImport rent-period-check --dir <Export-Ordner> --tenant <Guid> --report # Prüflauf 7.6, schreibt nichts
```

`<Export-Ordner>` = `output/export/masterdata` (`scripts/20_export_masterdata.py:31`). `rent-links`
und `rent-period-check` lesen keine Datei, verlangen `--dir` aber wie jede Übernahme
(`H/tools/Helios.LegacyImport/Program.cs:120-129`). Alle Befehle sind wiederholbar über `LegacyId`
(Muster `H/tools/Helios.LegacyImport/InvoiceImport.cs:13-55`): eine übernommene Zeile, die im neuen
System seither geändert wurde, bleibt unberührt und steht im Bericht; Journalzeilen werden nur
ergänzt. `rent-journal` liest als Strom und speichert in Blöcken von 5'000 Zeilen.

Nach der Übernahme (Einführung, von Hand durch den Administrator in der Maske
«Zugriffsberechtigung»): «Löschen» der Maske «Mietkonto» nur bei den Rollen 1 und 35 lassen (3.8,
Frage 2).

### 7.3 Export-Abfragen (`H/tools/Helios.LegacyImport/exports/`, je ein `SELECT`, nur lesend)

`rent-accounts.tblCustRentAccount.sql`:

```sql
-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-accounts): Konten aus
-- tblCustRentAccount, alle Firmen, Arten und auch gelöschte (rund 16'000). Nicht exportiert
-- (Entwurf Mietkonto W-Mk-03): decInsurance, decComission, decPercentageRate, strResponsiblePerson.
SELECT
    A.intRentAccountID,
    A.intCustomerID,
    A.intType,
    A.intCompDepID,
    A.intCompanyID,
    A.dbStatus,
    A.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    A.dtmCreatedDate,
    A.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    A.dtmUpdatedDate
FROM dbo.tblCustRentAccount AS A
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = A.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = A.intUpdatedBy
ORDER BY A.intRentAccountID;
```

`rent-accounts.tblCustRentAccountDetail.sql`:

```sql
-- Export «Mietkonto» (rent-accounts): Positionen aus tblCustRentAccountDetail (rund 75'000), auch
-- gelöschte. Dazu Kennzeichen von Auftrag, Etappe und Position, Art und Kennzeichen des Artikels,
-- die Summen des Journals (Vergleich) und das späteste «bis» der nicht gelöschten Perioden aller
-- Rechnungen und Jahre (LegacyBilledThrough; Definition wie MR3:264-284).
SELECT
    D.intRentAccountDID,
    D.intRentAccountID,
    D.intItemID,
    D.intOrderID,
    D.intOrderTaskID,
    D.intOrderDID,
    D.decQty,
    D.decQtyReturned,
    D.dtmDateEntered,
    D.IsClosed,
    D.intCompDepID,
    D.intCompDepBraID,
    D.intCompanyID,
    D.dbStatus,
    CASE WHEN O.intOrderID IS NULL THEN 1 ELSE 0 END AS IsOrderMissing,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    CASE WHEN OD.intOrderDID IS NULL OR OD.dbStatus = 'D' THEN 1 ELSE 0 END AS IsPositionMissing,
    O.intOrderNo,
    T.intTaskNumber,
    P.intrProjectNo,
    IGR.intType AS intItemGroupType,
    IGR.IsWarehouseRent,
    ITM.IsSerialNo,
    J.decQtyIn,
    J.decQtyOut,
    J.intJournalCount,
    IP.dtmLastDateTo,
    IP.IsLastInvoice,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblCustRentAccountDetail AS D
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = D.intOrderID
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = D.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = D.intOrderDID
LEFT OUTER JOIN dbo.tblProject AS P ON P.intProjectID = O.intProjectID
LEFT OUTER JOIN dbo.tblItem AS ITM ON ITM.intItemID = D.intItemID
LEFT OUTER JOIN dbo.tblItemGroup AS IGR ON IGR.intItemGrpID = ITM.intItemGrpID
LEFT OUTER JOIN (
    SELECT intRentAccountDID,
           SUM(CASE WHEN intMoveType = 1 THEN decQty ELSE 0 END) AS decQtyIn,
           SUM(CASE WHEN intMoveType = 1 THEN 0 ELSE decQty END) AS decQtyOut,
           COUNT(intRAJournalID) AS intJournalCount
    FROM dbo.tblCustRentAccountJournal
    WHERE dbStatus <> 'D'
    GROUP BY intRentAccountDID) AS J ON J.intRentAccountDID = D.intRentAccountDID
LEFT OUTER JOIN (
    SELECT intRentAccountDID, MAX(dtmDateTo) AS dtmLastDateTo, MAX(IsLastInvoice) AS IsLastInvoice
    FROM dbo.tblInvoiceItemPeriod
    WHERE dbStatus <> 'D'
    GROUP BY intRentAccountDID) AS IP ON IP.intRentAccountDID = D.intRentAccountDID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intRentAccountDID;
```

`rent-journal.tblCustRentAccountJournal.sql`:

```sql
-- Export «Mietkonto» (rent-journal): Journal aus tblCustRentAccountJournal (rund 1.6 Mio. Zeilen,
-- 376 MB), auch gelöschte, sortiert nach Position und Schlüssel (Strom). Nicht exportiert (W-Mk-04):
-- intPostOrderTaskID, intUserID, intCustomerID, intCompDepID, intCompDepBraID.
SELECT
    J.intRAJournalID,
    J.intRentAccountDID,
    J.intOrderID,
    J.intOrderDID,
    J.intItemID,
    J.intMoveType,
    J.decQty,
    J.strText,
    J.dtmValDate,
    J.dtmMoveDate,
    J.dtmMoveTime,
    J.intInvoiceItemPeriodID,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblCustRentAccountJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intRentAccountDID, J.intRAJournalID;
```

`rent-history-counter.xst_AutoId.sql`: wörtlich dieselbe Abfrage wie
`exports/invoice-number-counter.xst_AutoId.sql` (alle Zeilen; die Datei heisst nach der Tabelle und
ist für alle Befehle gleich); gelesen wird nur `strTableName = 'xst_trtCustRentHistoryDetail'`.

### 7.4 Zuordnung und Umsetzungen

| Alt | Neu | Regel |
|---|---|---|
| `intCompanyID` | – | nur die Firma des Mandanten (`Company.LegacyId`, sonst 1); andere gezählt (Fine Art vorerst aussen vor) |
| `dbStatus = 'D'` | – | nicht übernommen, gezählt |
| `intType` | `Kind` | 1 → Miete, 2 → Kundenlager, sonst nicht übernommen (gezählt) |
| doppeltes Konto (Kunde, Art) | – | das mit dem kleinsten Schlüssel; Positionen der übrigen hängen daran; Bericht mit Schlüsseln |
| `intCustomerID` | `CustomerId` | über `LegacyId`; unbekannt → Konto und Positionen nicht übernommen, gezählt mit Saldo-Summe |
| `intItemID` | `ItemId` + Momentaufnahme | über `LegacyId`; Art, Lagermiete, Seriennummer aus dem Artikelstamm des Nachbaus (Muster `OrderImportLookups.ItemsAsync`), ohne Artikel aus dem Export; ohne beides nicht übernommen |
| `intOrderID`, `intOrderTaskID` | `OrderId`, `TaskId` + Kopien | über `LegacyId`; Auftrag fehlt oder gelöscht → nicht übernommen (gezählt, Saldo-Summe); Etappe fehlt → erste Etappe des Auftrags, im Bericht |
| `intOrderDID` | `PositionId` | über `LegacyId`; 0, fehlt, gelöscht → leer (gezählt) |
| `intrProjectNo` | `DossierNumber`, `DossierId` | Dossier über die `DossierId` des Auftrags |
| `intCompDepID`, `intCompDepBraID` | `DepartmentId`, `BranchId` | über `LegacyId`; leer → Bereich und Sparte des Auftrags |
| `decQty`, `decQtyReturned`, `IsClosed` | gleichnamig | `NULL` → 0; Abweichung zu `decQtyIn`/`decQtyOut` nur gezählt, nicht korrigiert |
| `dtmDateEntered` | `EnteredAt` | Schweizer Zeit; leer → `dtmCreatedDate` |
| `IsClosed = 1` | `ClosedReason` | «Verkauf» bzw. «automatische Rücknahme», wenn eine Journalzeile dieser Art besteht (zweiter Durchgang in `rent-journal`), sonst «Altdaten» |
| `dtmLastDateTo` | `LegacyBilledThrough` | Datum ohne Zeit |
| `intMoveType` | `MoveType` | 1 → Lieferung; jeder andere Wert → Rücknahme (wie `Book:61`), gezählt |
| `strText` | `Text`, `Kind` | `RentLegacyEntryKinds`: Art 1 → Lieferung; Art 2 und Text enthält «Verkauf ausstehender Saldo» → Verkauf; beginnt mit «Automatische Rücknahme» → automatische Rücknahme; beginnt mit «Korrekturbuchung» → Korrektur; sonst Rücknahme |
| `intInvoiceItemPeriodID` | `IsRecordedInHistory` | wahr bei jedem Wert ≠ 0 (Merker 999'999'999 oder Verweis einer Rechnungsperiode, den das Speichern der Rechnung setzt, `SP/usp_INVO_SaveInvoice.sql:1031-1037`) **oder** wenn der Text «Verkauf» nicht enthält: das Original erfasst nur Zeilen mit 0 und «Verkauf» im Text (`History:141-142`); falsch nur für noch nicht erfasste «Verkauf»-Zeilen mit 0, die der erste Lauf im Nachbau erfasst |
| `dtmValDate`, `dtmMoveDate` + `dtmMoveTime` | `ValueDate`, `MovedAt` | Valuta leer → Datum der Bewegung |
| `intItemID`, `intOrderDID` der Journalzeile | `ItemId`, `PositionId` | über `LegacyId`; Artikel unbekannt → Artikel der Position |
| `intCreatedBy` + Name | `CreatedBy` | Name wie gespeichert |
| `intInvoiceItemPeriodID` ↔ `intRentAccountDID` der Perioden | `InvoiceLinePeriod.RentAccountLineId` | `rent-links`: füllt nur leere Verweise über `LegacyRentAccountLineId` (`H/tools/Helios.LegacyImport/InvoiceImport.cs:892`). Der Setter ist privat und das Modul Rechnung bietet keine Methode dafür; der Befehl schreibt deshalb blockweise mit `ExecuteUpdateAsync(s => s.SetProperty(p => p.RentAccountLineId, …))` auf `InvoiceDbContext.Set<InvoiceLinePeriod>()` (Muster `H/tools/Helios.LegacyImport/EmployeeImport.cs:1207`), ohne eine Datei des Moduls Rechnung zu ändern |
| `xst_AutoId` | Zähler `ExportKey` | Grösstes aus altem Stand und höchstem Schlüssel im neuen System |

### 7.5 Nicht übernommen

| Was | Grund |
|---|---|
| Mietverlauf `xst_trtCustRentHistory*` | 1.5 GB Tagesabzüge für Excel; die Projektbuchungen bis zur Umstellung hat das Altsystem übergeben; das Altsystem bleibt Archiv (Frage 3) |
| Spalten des Kontos für das Kundenlager | W-Mk-03 |
| Journalspalten `intPostOrderTaskID`, `intUserID`, `intCustomerID`, `intCompDepID`, `intCompDepBraID` | W-Mk-04 |
| `tblCustRentAccountJournal_Tmp` | Hilfstabelle (W-Mk-06) |
| `tblCustRentGoods*`, `tblItemSerialNo*` | Kundenlager und WMS (spätere Entwürfe) |

### 7.6 Prüfungen im Bericht

Anzahlen je Tabelle, Art, Firma und Grund des Übergehens; Positionen ohne Kunde, Artikel oder Auftrag
mit Saldo-Summe; Positionen mit Saldo < 0; Abweichung Position ↔ Journalsummen; offene, ausgeglichene,
geschlossene Positionen; Konten mit Positionen in beiden Arten. Der Prüflauf `rent-period-check`
rechnet für jede übernommene Rechnungsposition mit Perioden aus 2025 und 2026 die Periode nach 4.6
für denselben Zeitraum und nennt Anzahl und Summe der Abweichungen von `Menge × Faktor` (nur
Anzahlen und alte Schlüssel). Er ist die Grundlage für die Antwort auf Frage 1.

---

## 8. Baupakete

(Gesamtplan 4) Neu geschnitten: M1 → MK (W1, mit VK-1 und dem Vertrag `IRentLedger`), M3 → MA (W1, mit der
Umsetzung von `IRentLedger`), M5 → MV (W1, ohne die Adapter der modulweiten Ports), M6 → MU (W1), M2 → MM (W2),
M4 → MT (W2). Lesespeicher in `…Infrastructure/Rental/<Teil>/` statt `…/Persistence/Rental/ReadStores/`, Controller
in `…Api/Rental/<Teil>/`. Die Signaturen unten gelten weiter, soweit der Gesamtplan sie nicht ändert.

Sechs Pakete, die gleichzeitig gebaut werden können. Jedes legt Dateien nur in seinen Ordnern an;
gemeinsame Dateien führt der Koordinator zusammen (8.8). `…Warehouse.` steht für
`H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.`; Tests unter
`H/tests/Helios.Modules.Warehouse.Tests/Rental/`.

### 8.1 Übersicht

| Paket | Aufgabe | Ordner (nur diese) |
|---|---|---|
| **M1 Kern** | Ids, Aufzählungen, Aggregate, Unterzeilen, reine Regeln (4.14), Repositories, Persistenz und Konfiguration der Tabellen, alle Ports mit Ersatz-Umsetzungen (6.1), Einstellungen, Rechte, Fehler | `…Domain/Rental/**`; `…Infrastructure/Persistence/Rental/**` ohne `ReadStores/`; `…Application/Common/Ports/Rent*.cs`; `…Application/Rental/Common/**`; Tests `Rental/Domain/**`, `Rental/Persistence/**` |
| **M2 Maske «Mietkonto»** | Suche, Laden, Journal, Buchung, Schliessen, Öffnen, Verkauf, Druck, Fähigkeiten, Controller, Oberfläche | `…Application/Rental/Accounts/**`, `…/Rental/Printing/**`; `…Infrastructure/Persistence/Rental/ReadStores/RentAccountReadStore.cs`; `…Api/RentAccountsController.cs`; `H/web/src/features/warehouse/rentaccounts/**`; Tests `Rental/Accounts/**`, `Rental/Printing/**` |
| **M3 Angebote und Läufe** | Angebote 6.2 (ohne `SearchRentAccounts`), Periodenquelle, Nachmeldung, Lieferung und Rücknahme für das Lager, Nachtläufe, Hintergrunddienst | `…Application/Rental/Integration/**`, `…/Rental/Jobs/**`; `…Infrastructure/Rental/Jobs/**`; `…Infrastructure/Persistence/Rental/ReadStores/RentIntegrationReadStore.cs`; Tests `Rental/Integration/**`, `Rental/Jobs/**` |
| **M4 «Transfer Mietartikel»** | Listen, Transfer, Fortsetzen, Controller, Oberfläche | `…Application/Rental/Transfers/**`; `…Infrastructure/Persistence/Rental/ReadStores/RentTransferReadStore.cs`; `…Api/RentTransfersController.cs`; `H/web/src/features/warehouse/renttransfer/**`; Tests `Rental/Transfers/**` |
| **M5 Verbund** | Adapter 6.3, Angebote 6.4 in Auftrag, Rechnung, Artikel, Änderungen VM-5 | `H/src/Helios.Api/Integration/Warehouse/**`; `…/Integration/Invoice/Rental/**`; `…/Integration/Order/Orders/OrderRentGoodsAdapter.cs`; als bestehende Dateien nur `…/Integration/Project/Business/DossierClosingFactsAdapter.cs`, `…Order.Application/Orders/OrderCommands.cs` (Handler `UpdateOrder`), `H/web/src/features/order/orders/OrderHeaderForm.tsx`; neu `…Order.Application/Integration/Rental/**`, `…Order.Application/Common/Ports/OrderRentGoods.cs`, `…Invoice.Application/Rental/**`, `…Item.Application/Items/RentSaleItemQueries.cs`; Tests `H/tests/Helios.Api.Tests/Integration/Warehouse/**`, `H/tests/Helios.Modules.Order.Tests/Integration/Rental/**`, `H/tests/Helios.Modules.Invoice.Tests/Rental/**`, `H/tests/Helios.Modules.Item.Tests/Items/RentSaleItemQueriesTests.cs` |
| **M6 Übernahme und Projektbuchungen** | Befehle und Exporte 7, Prüflauf, Bereitstellung der Projektbuchungen (R-55, R-56) mit Controller | `H/tools/Helios.LegacyImport/Rent*.cs`; `H/tools/Helios.LegacyImport/exports/rent-*.sql`; `…Application/Rental/Ledger/**`; `…Infrastructure/Persistence/Rental/ReadStores/RentLedgerReadStore.cs`; `…Api/RentProjectBookingsController.cs`; Tests `Rental/Import/**`, `Rental/Ledger/**` |

`…Order.Application`, `…Invoice.Application`, `…Item.Application` stehen für die Anwendungsprojekte
der Module unter `H/src/Modules/`. `…Api/` steht für `…Warehouse.Api/` (das Projekt ist leer und vom
Host schon eingebunden, `H/src/Helios.Api/Helios.Api.csproj:33`).

Lesespeicher: Die Schnittstelle liegt im Anwendungsordner des Pakets (`IRentAccountReadStore` in
`…Application/Rental/Accounts/`, `IRentIntegrationReadStore` in `…/Rental/Integration/`,
`IRentTransferReadStore` in `…/Rental/Transfers/`, `IRentLedgerReadStore` in `…/Rental/Ledger/`), die
Umsetzung in `…Infrastructure/Persistence/Rental/ReadStores/` (Datei je Paket wie in der Tabelle).

### 8.2 Reihenfolge und erster nutzbarer Stand

- Alle sechs beginnen gleichzeitig. M1 legt als Erstes die Typen aus 8.3 und 8.4 an (Ids,
  Aufzählungen, Aggregate mit Signaturen, Repository-Schnittstellen, Ports, Einstellungen, Rechte)
  **und** die Verträge der Angebote, die andere Pakete aufrufen (`RentalOfferContracts.cs`, 8.5:
  `ListOpenRentPeriods`, `RentPeriodDto`, `ConfirmRentInvoiced`, `RentInvoicedPeriodInput`,
  `GetDossierRentFacts`, `DossierRentFactsDto`, `GetOrderRentGoods`; nur die Records, ohne Handler);
  M2, M3, M4, M5, M6 übersetzen ab dann. M3 schreibt dazu nur die Handler. M5 programmiert seine
  Adapter gegen 8.4 und 8.5 und legt die Angebote 6.4 unabhängig an.
- Erster nutzbarer Stand: M1 + M2 + M3 + M5 + M6 (`rent-accounts`, `rent-journal`): Maske mit
  Altdaten, Buchung, Schliessen, Öffnen, Verkauf, Druck, Serienfakturierung und Mietperioden der
  Einzelrechnung (`capabilities.rentAccount`), Abschlussprüfung des Dossiers, Debitor-Sperre,
  Nachtläufe. Ohne M3 würden die Adapter von M5 und die Route `open-goods` von M2 zwar übersetzen,
  aber zur Laufzeit keinen Handler finden. Mit M4: Transfer (unabhängig, kann später folgen).
- Danach `rent-links` (nach `invoices`) und `rent-period-check`; erst dann Mietrechnungen aus dem
  Nachbau verschicken.

### 8.3 Signaturen von M1 (Namensraum `Helios.Modules.Warehouse.Domain.Rental`)

```csharp
// RentalIds.cs – Muster H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderIds.cs
public readonly record struct RentAccountId(Guid Value) : IGuidStronglyTypedId<RentAccountId>;
public readonly record struct RentAccountLineId(Guid Value) : IGuidStronglyTypedId<RentAccountLineId>;
public readonly record struct RentJournalEntryId(Guid Value) : IGuidStronglyTypedId<RentJournalEntryId>;
public readonly record struct RentHistoryRunId(Guid Value) : IGuidStronglyTypedId<RentHistoryRunId>;
public readonly record struct RentTransferId(Guid Value) : IGuidStronglyTypedId<RentTransferId>;

// RentalValues.cs
public enum RentAccountKind { Rent = 1, CustomerStorage = 2 }
public enum RentMoveType { Delivery = 1, Return = 2 }                     // Typgruppe 1009
public enum RentEntryKind { Delivery = 1, Return = 2, Sale = 3, AutoReturn = 4, Correction = 5 }
public enum RentEntrySource { Legacy = 0, Manual = 1, Warehouse = 2, Job = 3 }
public enum RentCloseReason { Legacy = 0, Manual = 1, Sale = 2, AutoReturn = 3, FinalInvoice = 4 }
public enum RentBalanceFilter { Open = 1, Settled = 2, All = 3 }          // Typgruppe 1355
public enum RentGridKind { HalfMonth = 1, Month = 2 }
public enum RentHistoryEntryKind { Balance = 1, Sale = 2 }
public enum RentTransferState { Pending = 0, Completed = 1, Interrupted = 2 }
public enum RentTransferStepState { Open = 0, OrderCreated = 1, Linked = 2, Done = 3 }

public sealed record RentLineReference(Guid OrderId, Guid TaskId, Guid? PositionId, int OrderNumber, DateOnly OrderDate,
    int TaskNumber, Guid? DossierId, long? DossierNumber, Guid DepartmentId, Guid? BranchId, Guid? SchedulingDepartmentId,
    bool IsOrderDeleted);
public sealed record RentItemSnapshot(Guid ItemId, int GroupTypeNumber, bool IsWarehouseRent, bool HasSerialNumbers)
{
    public RentGridKind Grid => IsWarehouseRent ? RentGridKind.Month : RentGridKind.HalfMonth;
}

// RentAccount.cs
public sealed class RentAccount : AuditableEntity<RentAccountId>
{
    public Guid CustomerId { get; }  public RentAccountKind Kind { get; }  public Guid? DepartmentId { get; }  public int? LegacyId { get; }
    public static RentAccount Create(Guid customerId, RentAccountKind kind, Guid? departmentId);
    public static RentAccount ImportLegacy(int legacyId, Guid customerId, RentAccountKind kind, Guid? departmentId);
}

// RentAccountLine.cs (Felder 3.2; Unterzeilen RentJournalEntry nach 3.3)
public sealed class RentAccountLine : AuditableEntity<RentAccountLineId>
{
    public decimal Balance => Quantity - ReturnedQuantity;
    public static RentAccountLine Create(RentAccountId accountId, RentLineReference reference, RentItemSnapshot item, DateTimeOffset enteredAt);
    public RentJournalEntry Deliver(RentJournalEntryId entryId, decimal quantity, DateOnly valueDate, string text, RentEntrySource source, Guid? positionId, Guid? movementId, DateTimeOffset now);   // (Gesamtplan) mit VK-1 (KE 3.5)
    public RentJournalEntry Return(RentJournalEntryId entryId, decimal quantity, DateOnly valueDate, string text, RentEntrySource source, Guid? movementId, DateTimeOffset now);
    public int SaleCount { get; }                                                                                       // Anzahl Journalzeilen «Verkauf», R-19
    public RentJournalEntry SellBalance(Guid saleItemId, Guid salePositionId, DateOnly saleDate, DateTimeOffset now);   // R-17, R-18
    public RentJournalEntry AutoReturn(DateOnly valueDate, DateTimeOffset now);                                        // R-47, R-48
    public void Close(RentCloseReason reason, DateTimeOffset now, Guid? invoiceId = null);   // (Gesamtplan) ohne Saldo-Bedingung; R-11 prüft der Befehl
    public void Reopen();
    public void ConfirmInvoiced(Guid invoiceId, DateOnly invoicedThrough, bool closes, DateTimeOffset now);           // R-40, R-41
    public void UpdateReferences(RentLineReference reference);
    public void UpdateItem(RentItemSnapshot item);
    public void MoveToOrder(RentLineReference reference, DateTimeOffset now);                                           // R-66
    public void MarkRecordedInHistory(RentJournalEntryId entryId, RentHistoryRunId runId);
    public DateOnly? BilledThrough(DateOnly? fromInvoices);                                                            // R-31
    public static RentAccountLine ImportLegacy(RentAccountLineLegacyData data);
    public void ImportLegacyEntry(RentJournalEntryLegacyData data);
}

// Rules/RentPeriodCalculator.cs und Nachbarn (4.14)
public sealed record RentMovement(DateOnly ValueDate, decimal SignedQuantity, bool IsReturn);
public sealed record RentPeriodInput(RentGridKind Grid, DateOnly EnteredOn, DateOnly? BilledThrough, DateOnly PeriodEnd, IReadOnlyList<RentMovement> Movements);
public sealed record RentPeriodSegment(DateOnly DateFrom, DateOnly DateTo, decimal Quantity, decimal Period, bool HasReturns, bool IsFinal);
public static class RentPeriodCalculator { public static IReadOnlyList<RentPeriodSegment> Calculate(RentPeriodInput input); }
public static class RentGrid { public static (DateOnly Start, DateOnly End) CellOf(DateOnly day, RentGridKind grid); public static decimal UnitOf(RentGridKind grid); }
public sealed record RentReturnShare(RentAccountLineId LineId, decimal Quantity);
public static class RentReturnAllocator { public static IReadOnlyList<RentReturnShare> Allocate(IReadOnlyList<(RentAccountLineId Id, DateTimeOffset EnteredAt, decimal Balance)> lines, decimal quantity); }
public static class RentRunningBalance { public static IReadOnlyList<decimal> Compute(IReadOnlyList<(RentMoveType MoveType, decimal Quantity)> entriesInOrder); }
public static class RentLegacyEntryKinds { public static RentEntryKind FromLegacy(int moveType, string text); public static bool IsRecordedInHistory(int invoicePeriodId, string text); }   // 7.4: ≠ 0 oder ohne «Verkauf» → true
public static class RentDeterministicIds                                                                           // UUID v5, fester Namensraum
{
    public static Guid SalePosition(RentAccountLineId lineId, int saleCount);                                       // R-19
    public static RentJournalEntryId MovementEntry(Guid movementId, RentAccountLineId lineId);                      // R-04
}

// RentHistoryRun.cs, RentTransfer.cs: Felder 3.4, 3.5; Fabriken Start(DateOnly runDate) bzw. Plan(Guid sourceDossierId, Guid targetDossierId, IReadOnlyList<RentTransferStepPlan> steps)
public sealed record RentHistoryEntryData(long ExportKey, RentHistoryEntryKind Kind, RentAccountLineId LineId, RentJournalEntryId? JournalEntryId,
    Guid OrderId, int OrderNumber, Guid? DossierId, long? DossierNumber, Guid CustomerId, Guid ItemId, string Text, decimal Quantity,
    decimal ReturnedQuantity, decimal Balance, decimal UnitPrice, DateOnly TaskDateFrom, Guid? ResponsibleUserId, Guid DepartmentId, Guid? BranchId);
//   RentHistoryRun: void Add(RentHistoryEntryData entry) (Amount = R2(Menge × Preis), R-51/R-52); void Complete(DateTimeOffset now); void Fail(DateTimeOffset now);
//                   void MarkExported(IReadOnlyCollection<long> exportKeys, string reference, DateTimeOffset now)   // R-56, wiederholbar
public sealed record RentTransferStepPlan(Guid SourceOrderId, Guid NewOrderId, IReadOnlyList<RentAccountLineId> LineIds, IReadOnlyList<Guid> PositionIds, Guid? ChecklistId);
//   RentTransfer: RentTransferStep? NextOpenStep { get; }; void MarkOrderCreated(Guid sourceOrderId, int newOrderNumber);
//                 void MarkLinked(Guid sourceOrderId); void MarkDone(Guid sourceOrderId, int movedCount);
//                 void Interrupt(Guid sourceOrderId, string error); void Resume(); void Complete(string message)   // 5, R-68
// RentAccountLineLegacyData / RentJournalEntryLegacyData: alle Felder aus 3.2 bzw. 3.3 samt LegacyId, ClosedReason, Text, Kind (für M6, 7.4)

// IRentalRepositories.cs – Muster IInvoiceRepositories.cs
public interface IRentAccountRepository : IRepository<RentAccount, RentAccountId>
{
    Task<RentAccount?> FindAsync(Guid customerId, RentAccountKind kind, CancellationToken ct = default);
    Task<IReadOnlyList<RentAccount>> ListAsync(IReadOnlyCollection<RentAccountId> ids, CancellationToken ct = default);
}
public interface IRentAccountLineRepository : IRepository<RentAccountLine, RentAccountLineId>
{
    Task<RentAccountLine?> GetWithEntriesAsync(RentAccountLineId id, CancellationToken ct = default);
    Task<IReadOnlyList<RentAccountLine>> ListWithEntriesAsync(IReadOnlyCollection<RentAccountLineId> ids, CancellationToken ct = default);
    Task<IReadOnlyList<RentAccountLine>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, bool openOnly, CancellationToken ct = default);
    Task<RentAccountLine?> FindAsync(RentAccountId accountId, Guid itemId, Guid taskId, CancellationToken ct = default);
    Task<IReadOnlyList<RentAccountLine>> ListReturnableAsync(Guid orderId, Guid itemId, CancellationToken ct = default);     // R-03, nach Eingang
    Task<IReadOnlyList<RentAccountLine>> ListAutoCloseCandidatesAsync(int take, CancellationToken ct = default);            // R-46
    Task<IReadOnlyList<RentAccountLine>> ListForHistoryAsync(RentAccountLineId? after, int take, CancellationToken ct = default); // R-51
    Task<IReadOnlyList<RentAccountLine>> ListWithUnrecordedSalesAsync(int take, CancellationToken ct = default);           // R-52
    Task<IReadOnlyList<RentAccountLine>> ListOpenForRefreshAsync(RentAccountLineId? after, int take, CancellationToken ct = default); // R-27
    Task<bool> HasEntryAsync(RentJournalEntryId entryId, CancellationToken ct = default);                                    // R-04
}
public interface IRentHistoryRepository : IRepository<RentHistoryRun, RentHistoryRunId> { Task<RentHistoryRun?> FindByDateAsync(DateOnly runDate, CancellationToken ct = default); }
public interface IRentTransferRepository : IRepository<RentTransfer, RentTransferId> { Task<RentTransfer?> GetWithStepsAsync(RentTransferId id, CancellationToken ct = default); }
public interface IRentExportKeyCounter { Task<long> ReserveAsync(int count, CancellationToken ct = default); }   // R-54; (Gesamtplan) Tabelle warehouse_counters, Schlüssel «rent-export-key»
```

`…Application/Rental/Common/`: `RentalPermissions` (3.8; Konstanten `View`, `Edit`, `Manage`,
`TransferView`, `TransferEdit`, `Administrator`, Jobnamen `rent-auto-close`, `rent-history`,
`rent-refresh`), `RentalErrors` (Regeln `warehouse.rent.line_closed`, `.quantity_invalid`,
`.quantity_exceeds_balance`, `.balance_zero`, `.no_sale_item`, `.sale_item_ambiguous`,
`.selection_too_large`, `.transfer_department_mismatch`, `.transfer_target_locked`,
`.transfer_nothing_open`, `.transfer_same_dossier`), `RentalSettings` (8.7).
`…Infrastructure/Persistence/Rental/RentalPersistenceRegistration.cs`:
`public static IServiceCollection AddRentalPersistence(this IServiceCollection services)`.

### 8.4 Signaturen der Ports (M1, `…Application/Common/Ports/`, Namensraum `Helios.Modules.Warehouse.Application.Common.Ports`; (Gesamtplan 3.2) Ordner `…Application/Rental/Common/Ports/`, Namensraum `…Application.Rental.Common.Ports`; geänderte und entfallene Ports dort)

Jeder Port: zuerst `bool IsAvailable { get; }`, `CancellationToken` zuletzt (unten weggelassen),
Ersatz `Unavailable<Port ohne I>` in derselben Datei, Fehler `IntegrationErrors.Unavailable("<kurzname>")`.

```csharp
public interface IRentOrderDirectory
{
    Task<IReadOnlyList<Guid>> ListOrderIdsOfDossierAsync(Guid dossierId);
    Task<IReadOnlyList<RentTaskReference>> GetTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds);
    Task<IReadOnlyList<RentPositionReference>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds);
    Task<Result<RentSalePosition>> AddSalePositionAsync(RentSalePositionRequest request);
    Task<Result<RentOrderTransfer>> TransferOrderAsync(RentOrderTransferRequest request);
}
public sealed record RentTaskReference(Guid TaskId, Guid OrderId, int OrderNumber, string OrderTitle, DateOnly OrderDate, Guid? DossierId,
    Guid? CustomerId, Guid DepartmentId, Guid? BranchId, Guid? SchedulingDepartmentId, int TaskNumber, DateOnly TaskDateFrom,
    Guid? ResponsibleUserId, bool IsOrderDeleted, bool IsTaskDeleted);
public sealed record RentPositionReference(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal UnitPrice, int Status, bool IsDeleted);
public sealed record RentSalePositionRequest(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal Quantity, DateOnly SaleDate, int? FallbackPriceListLegacyId);
public sealed record RentSalePosition(Guid PositionId, decimal UnitPrice, decimal TotalAmount);
public sealed record RentOrderTransferRequest(Guid NewOrderId, Guid SourceOrderId, Guid TargetDossierId, IReadOnlyList<Guid> PositionIds);
public sealed record RentOrderTransfer(Guid NewOrderId, int NewOrderNumber, IReadOnlyList<RentPositionMove> Moves);
public sealed record RentPositionMove(Guid SourcePositionId, Guid NewPositionId, Guid NewTaskId, int NewTaskNumber);

public interface IRentItemCatalog
{
    Task<IReadOnlyList<RentItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language);
    Task<IReadOnlyList<RentSaleItem>> FindSaleItemsAsync(IReadOnlyCollection<Guid> rentItemIds);
    Task<IReadOnlyList<RentItemRate>> GetRatesAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, int? priceListLegacyId);
}
public sealed record RentItem(Guid Id, string Number, string Name, int GroupTypeNumber, bool IsWarehouseRent, bool HasSerialNumbers);
public sealed record RentSaleItem(Guid RentItemId, IReadOnlyList<Guid> SaleItemIds);
public sealed record RentItemRate(Guid ItemId, bool HasPrice, decimal UnitPrice);

public interface IRentCustomerDirectory { Task<IReadOnlyList<RentCustomer>> GetManyAsync(IReadOnlyCollection<Guid> customerIds); }
public sealed record RentCustomer(Guid Id, int Number, string Name, bool IsActive, bool IsDeleted);

public interface IRentDossierDirectory
{
    Task<IReadOnlyList<RentDossier>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds);
    Task<IReadOnlyList<RentOrderChecklist>> GetOrderChecklistsAsync(IReadOnlyCollection<Guid> orderIds);
    Task<Result> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId);
    Task<RentDossierPage> SearchOpenAsync(string? search, Guid departmentId, int page, int pageSize);
}
public sealed record RentDossier(Guid Id, long? Number, string Name1, Guid DepartmentId, Guid? BranchId, Guid? CustomerId,
    Guid? ResponsibleUserId, bool IsOpen, bool IsLocked, bool IsDeleted);
public sealed record RentOrderChecklist(Guid OrderId, Guid DossierId, Guid? ChecklistId);
public sealed record RentDossierPage(IReadOnlyList<RentDossier> Items, int TotalCount);

public interface IRentInvoicedPeriods { Task<IReadOnlyList<RentLineBilling>> GetAsync(IReadOnlyCollection<Guid> rentAccountLineIds); }
public sealed record RentLineBilling(Guid RentAccountLineId, DateOnly BilledThrough, Guid LastInvoiceId, bool LastIsFinal);

public interface IRentOrganisation
{
    Task<RentUser> GetCurrentUserAsync();
    Task<IReadOnlyList<RentDepartment>> GetDepartmentsAsync();
    Task<IReadOnlyList<RentUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds);
}
public sealed record RentUser(Guid? UserId, Guid? DepartmentId, bool IsAdministrator);
public sealed record RentDepartment(Guid Id, int? LegacyId, int Number, string Name, IReadOnlyList<RentBranch> Branches);
public sealed record RentBranch(Guid Id, int? LegacyId, int Number, string Name);
public sealed record RentUserName(Guid Id, string DisplayName, string Initials, int? AbacusNumber);

public interface IRentPrintLayoutSource { Task<Result<RentPrintLayout?>> GetEffectiveAsync(Guid? departmentId); }   // wie IInvoicePrintLayoutSource, ohne Druckvorlage
public sealed record RentPrintLayout(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{   // PrintPageSetup, PrintLetterhead, PrintDocument aus Helios.Shared.Application.Printing
    public PrintDocument ApplyTo(PrintDocument document);   // document with { Page, Letterhead }
}
public interface IRentSerialNumbers
{
    Task<IReadOnlyList<RentSerialNumberEntry>> ListAsync(IReadOnlyCollection<Guid> rentAccountLineIds);
    Task<Result> MarkSoldAsync(Guid rentAccountLineId, Guid salePositionId);
}
public sealed record RentSerialNumberEntry(Guid RentAccountLineId, string SerialNumber, int MoveType, string Remarks, DateTimeOffset CreatedAt);
```

Kurznamen: `rent_order_directory`, `rent_item_catalog`, `rent_customer_directory`,
`rent_dossier_directory`, `rent_invoiced_periods`, `rent_organisation`, `rent_print_layout_source`,
`rent_serial_numbers`. Vorlage für `RentPrintLayout` und die Ersatz-Umsetzung (`Result.Ok(null)`,
Druck ohne Briefkopf):
`H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.Application/Common/Ports/InvoicePrintLayoutSource.cs`;
der Adapter ordnet `EffectivePrintLayoutDto` (`…Document.Application/PrintLayouts/PrintLayoutDtos.cs:78`)
Feld für Feld zu. `Result` ist `FluentResults.Result` wie in allen Ports.

### 8.5 Signaturen von M2, M3, M4, M6 (Namensraum `Helios.Modules.Warehouse.Application.Rental.…`)

```csharp
// M2 – Accounts/  (Routen unter api/v1/warehouse/rent-accounts)
public sealed record RentSearchCriteria(Guid? DepartmentId, Guid? BranchId, Guid? CustomerId, long? DossierNumber, int? OrderNumber, Guid? ItemId, RentBalanceFilter Balance);
public sealed record SearchRentAccounts(RentSearchCriteria Criteria, int Page, int PageSize) : IQuery<RentSearchResultDto>;          // GET search
public sealed record RentSearchRowDto(Guid AccountId, Guid OrderId, int OrderNumber, DateOnly OrderDate, long? DossierNumber, Guid CustomerId,
    int CustomerNumber, string CustomerName, Guid ItemId, string ItemNumber, string ItemName, decimal Quantity, decimal ReturnedQuantity, decimal Balance);
public sealed record RentSearchResultDto(PagedResult<RentSearchRowDto> Rows, decimal TotalBalance);
public sealed record RentSelectionKey(Guid AccountId, Guid OrderId, Guid ItemId);
public sealed record LoadRentAccounts(IReadOnlyList<RentSelectionKey> Selection) : IQuery<IReadOnlyList<RentAccountViewDto>>;           // POST load
public sealed record RentAccountViewDto(Guid AccountId, Guid CustomerId, int CustomerNumber, string CustomerName,
    IReadOnlyList<RentOverviewRowDto> Overview, IReadOnlyList<RentLineDto> Lines);
public sealed record RentOverviewRowDto(Guid OrderId, long? DossierNumber, int OrderNumber, DateOnly OrderDate, Guid ItemId, string ItemName,
    decimal Quantity, decimal ReturnedQuantity, decimal Balance);
public sealed record RentLineDto(Guid Id, uint Version, Guid OrderId, int OrderNumber, int TaskNumber, Guid ItemId, string ItemNumber, string ItemName,
    decimal Quantity, decimal ReturnedQuantity, decimal Balance, DateTimeOffset EnteredAt, bool IsClosed, RentCloseReason? ClosedReason,
    DateOnly? InvoicedThrough, string CreatedBy, string? ModifiedBy, bool CanClose, bool CanOpen, bool CanSell, bool CanBook);
public sealed record ListRentJournal(Guid LineId) : IQuery<IReadOnlyList<RentJournalEntryDto>>;                                         // GET lines/{id}/journal
public sealed record RentJournalEntryDto(Guid Id, Guid ItemId, string ItemNumber, string ItemName, RentMoveType MoveType, RentEntryKind Kind,
    decimal Quantity, string Text, DateOnly ValueDate, DateTimeOffset MovedAt, string CreatedBy);
public sealed record BookRentMovement(Guid LineId, uint ExpectedVersion, RentMoveType MoveType, decimal Quantity, DateOnly ValueDate, string? Text) : ICommand;   // POST lines/{id}/bookings
public sealed record CloseRentLine(Guid LineId, uint ExpectedVersion) : ICommand;                                                       // POST lines/{id}/close
public sealed record ReopenRentLine(Guid LineId, uint ExpectedVersion) : ICommand;                                                      // POST lines/{id}/open
public sealed record SellRentBalance(Guid LineId, uint ExpectedVersion) : ICommand<Guid>;                                               // POST lines/{id}/sale → Id der Verkaufsposition
public sealed record GetRentAccountPdf(IReadOnlyList<RentSelectionKey> Selection, bool ShowSerialNumbers) : IQuery<RentalPdf>;           // POST print
public sealed record RentalPdf(byte[] Content, string FileName, int PageCount);   // Printing/; Muster InvoicePdf.cs, ToString ohne Inhalt; IPdfRenderer aus Helios.Shared.Application.Printing
public sealed record GetRentalCapabilities : IQuery<RentalCapabilitiesDto>;                                                             // GET capabilities
public sealed record RentalCapabilitiesDto(bool Orders, bool Items, bool Customers, bool Dossiers, bool Invoices, bool SerialNumbers,
    bool CanEdit, bool CanManage, bool IsAdministrator, Guid? DefaultDepartmentId);
// Route GET orders/{orderId}/open-goods → GetOrderRentGoods (Record von M1, Handler von M3) im Controller von M2.

// M1 – Rental/Common/RentalOfferContracts.cs (Namensraum …Application.Rental.Common): nur die Records der
//      sieben Angebote, die M2 und M5 aufrufen (ListOpenRentPeriods … GetOrderRentGoods); Handler in M3 (8.2).
// M3 – Integration/, Jobs/ (Handler der Verträge oben und die übrigen Records)
public sealed record ListOpenRentPeriods(Guid DossierId, IReadOnlyList<Guid>? OrderIds, DateOnly PeriodEnd) : IQuery<IReadOnlyList<RentPeriodDto>>;
public sealed record RentPeriodDto(Guid OrderId, Guid TaskId, Guid RentAccountLineId, Guid ItemId, decimal Quantity, decimal Period,
    DateOnly DateFrom, DateOnly DateTo, bool IsFinalInvoice, bool HasReturns);
public sealed record ConfirmRentInvoiced(Guid InvoiceId, IReadOnlyList<RentInvoicedPeriodInput> Periods) : ICommand;
public sealed record RentInvoicedPeriodInput(Guid RentAccountLineId, decimal Quantity, decimal Period, DateOnly DateFrom, DateOnly DateTo, bool IsFinalInvoice);
public sealed record GetDossierRentFacts(Guid DossierId) : IQuery<DossierRentFactsDto>;
public sealed record DossierRentFactsDto(bool HasOpenRentItems, int OpenLineCount);
public sealed record GetOrderRentGoods(Guid OrderId) : IQuery<bool>;
// (Gesamtplan 3.3) RentMovementInput, RecordRentDelivery und RecordRentReturn entfallen: das Lager ruft den modulinternen
//   Vertrag IRentLedger (RentLedgerMovement, RecordAsync, ListOpenAsync) – ein Befehl über ISender würde die offenen
//   Änderungen der Lagerbuchung mitspeichern (UnitOfWorkBehavior speichert alle Kontexte).
public sealed record GetRentItemQuantitiesAtCustomer(IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<RentItemQuantityDto>>;
public sealed record RentItemQuantityDto(Guid ItemId, decimal Quantity);
public sealed record RunRentAutoClose(DateOnly RunDate) : ICommand<RentJobResultDto>;
public sealed record RecordRentHistory(DateOnly RunDate) : ICommand<RentJobResultDto>;
public sealed record RefreshRentLineReferences : ICommand<RentJobResultDto>;
public sealed record RentJobResultDto(int Processed, int Changed, int Failed);
// …Infrastructure/Rental/Jobs/RentalJobsWorker.cs : BackgroundService (Muster OfferFollowUpWorker); AddRentalJobs(this IServiceCollection)

// M4 – Transfers/  (Routen unter api/v1/warehouse/rent-transfers)
public sealed record ListRentTransferCustomers(string? Search, int Page, int PageSize) : IQuery<PagedResult<RentTransferCustomerDto>>;   // GET customers
public sealed record RentTransferCustomerDto(Guid CustomerId, int Number, string Name, int OpenLineCount);
public sealed record ListRentTransferSources(Guid CustomerId) : IQuery<IReadOnlyList<RentTransferDossierDto>>;                          // GET sources?customerId=
public sealed record ListRentTransferTargets(Guid SourceDossierId, string? Search, int Page, int PageSize) : IQuery<PagedResult<RentTransferDossierDto>>; // GET targets
public sealed record RentTransferDossierDto(Guid DossierId, long? Number, string Name, string ResponsibleName, Guid? CustomerId, string CustomerName, bool IsLocked, int OpenLineCount);
public sealed record TransferRentItems(Guid SourceDossierId, Guid TargetDossierId) : ICommand<Guid>;                                   // POST → Id des Transfers (nur Plan, 5)
public sealed record ResumeRentTransfer(Guid TransferId) : ICommand<RentTransferDto>;                                                 // POST {id}/resume: genau ein offener Schritt; die Oberfläche ruft bis «Completed»/«Interrupted»
public sealed record GetRentTransfer(Guid TransferId) : IQuery<RentTransferDto>;                                                       // GET {id}
public sealed record RentTransferDto(Guid Id, Guid SourceDossierId, Guid TargetDossierId, RentTransferState State, int MovedCount, string Message,
    IReadOnlyList<RentTransferStepDto> Steps);
public sealed record RentTransferStepDto(Guid SourceOrderId, Guid NewOrderId, int? NewOrderNumber, RentTransferStepState State, string? Error);

// M6 – Ledger/  (Route api/v1/warehouse/rent-project-bookings, nur system.administrator)
public sealed record ListRentProjectBookings(bool OnlyPending, int Page, int PageSize) : IQuery<PagedResult<RentProjectBookingDto>>;
public sealed record RentProjectBookingDto(long ExportKey, DateOnly BookingDate, RentHistoryEntryKind Kind, long? DossierNumber, int OrderNumber,
    string ItemNumber, decimal Quantity, decimal Rate, string Text, int? ServiceType, string CostCenter, int CompanyNumber,
    int? UserAbacusNumber, DateTimeOffset CreatedAt);
public sealed record ConfirmRentProjectBookings(IReadOnlyList<long> ExportKeys, string ExternalReference) : ICommand;
// Übernahme: public static class RentAccountImport / RentJournalImport / RentHistoryCounterImport / RentLinkImport / RentPeriodCheck
//   mit public const string Command und RunAsync nach H/docs/masken/_auftrag-maske.md («Übernahme»).
```

### 8.6 Signaturen von M5 (Angebote in anderen Modulen)

```csharp
// …Order.Application/Integration/Rental/RentalOrderOffers.cs  (Namensraum Helios.Modules.Order.Application.Integration)
public sealed record ListRentalTaskReferences(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<RentalTaskReferenceDto>>;
public sealed record RentalTaskReferenceDto(Guid TaskId, Guid OrderId, int OrderNumber, string OrderTitle, DateOnly OrderDate, Guid? DossierId,
    Guid? CustomerId, Guid DepartmentId, Guid? BranchId, Guid? SchedulingDepartmentId, int TaskNumber, DateOnly TaskDateFrom,
    Guid? ResponsibleUserId, bool IsOrderDeleted, bool IsTaskDeleted);
public sealed record ListRentalPositions(IReadOnlyList<Guid> PositionIds) : IQuery<IReadOnlyList<RentalPositionDto>>;
public sealed record RentalPositionDto(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal UnitPrice, int Status, bool IsDeleted);
public sealed record AddRentalSalePosition(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal Quantity, DateOnly SaleDate,
    int? FallbackPriceListLegacyId) : ICommand<RentalSalePositionDto>;
public sealed record RentalSalePositionDto(Guid PositionId, decimal UnitPrice, decimal TotalAmount);
public sealed record TransferRentalOrder(Guid NewOrderId, Guid SourceOrderId, Guid TargetDossierId, IReadOnlyList<Guid> PositionIds) : ICommand<RentalOrderTransferDto>;
public sealed record RentalOrderTransferDto(Guid NewOrderId, int NewOrderNumber, IReadOnlyList<RentalPositionMoveDto> Moves);
public sealed record RentalPositionMoveDto(Guid SourcePositionId, Guid NewPositionId, Guid NewTaskId, int NewTaskNumber);

// …Order.Application/Common/Ports/OrderRentGoods.cs
public interface IOrderRentGoods { bool IsAvailable { get; } Task<bool?> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken); }
public sealed class UnavailableOrderRentGoods : IOrderRentGoods { /* false; null (keine Sperre) */ }

// …Invoice.Application/Rental/RentLineBillingQueries.cs  (Namensraum Helios.Modules.Invoice.Application.Rental)
public sealed record ListRentLineBillings(IReadOnlyList<Guid> RentAccountLineIds) : IQuery<IReadOnlyList<RentLineBillingDto>>;
public sealed record RentLineBillingDto(Guid RentAccountLineId, DateOnly BilledThrough, Guid LastInvoiceId, bool LastIsFinal);

// …Item.Application/Items/RentSaleItemQueries.cs  (Namensraum Helios.Modules.Item.Application.Items)
public sealed record ListRentSaleItems(IReadOnlyList<Guid> RentItemIds) : IQuery<IReadOnlyList<RentSaleItemDto>>;
public sealed record RentSaleItemDto(Guid RentItemId, IReadOnlyList<Guid> SaleItemIds);

// H/src/Helios.Api/Integration/Warehouse/Rental/DossierRentLink.cs (intern; (Gesamtplan G-W21) Ordner Rental statt Dossiers)
internal interface IDossierRentLink { Task<Result<DossierRentLinkFacts>> GetFactsAsync(Guid dossierId, CancellationToken cancellationToken); }
internal sealed record DossierRentLinkFacts(bool HasOpenRentItems, int OpenLineCount);
```

Zuordnung im Adapter der Rechnung (`InvoiceRentSourceAdapter`): `RentPeriodDto` → `RentPeriodLine(OrderId,
TaskId, RentAccountLineId, ItemId, Quantity, Period, DateFrom, DateTo, IsFinalInvoice, HasReturns)`
(`InvoiceRentSource.cs:34-44`); `InvoicedRentPeriod` → `RentInvoicedPeriodInput` gleichnamig.

### 8.7 Einstellungen (`RentalSettings`, Abschnitt `Helios:Warehouse:Rental`; M1 mit `RentalSettings.Default` und `services.TryAddSingleton(RentalSettings.Default)` in `AddRentalPersistence`, der Host ersetzt sie mit den gelesenen Werten, M5 in `RentalConfiguration.cs`; Muster `InvoiceRegistration.cs:39`, `InvoiceIntegrationSupport.cs`)

| Einstellung | Vorgabe | Regel |
|---|---|---|
| `AutoClose:Enabled`, `AutoClose:Time` | ein (Entwicklung aus), 01:00 | R-46 bis R-49 |
| `History:Enabled`, `History:Time` | ein (Entwicklung aus), 05:00 | R-50 bis R-53 |
| `Refresh:Time` | 00:30 | R-27 |
| `SaleFallbackPriceListLegacyId` | 83 | R-16 |
| `ProjectBooking:PriceListLegacyId`, `ProjectBooking:DaysPerMonth`, `ProjectBooking:CompanyNumber`, `ProjectBooking:UserAbacusNumber` | 83, 30, 20, leer | R-55 |
| `ProjectBooking:ServiceTypes` (alter Bereichsschlüssel → Leistungsart) | 4, 5, 6, 49, 50, 51 → 3403; 11 → 3405; 14 → 3407; 53 → 3413 | R-55 |
| `ProjectBooking:FirstDate` | 2024-07-01 | R-55 (Stichtag der Bereitstellung) |
| `MaxSelection` | 500 | R-25 |

### 8.8 Oberfläche und gemeinsame Dateien (Zeilen im Bericht, eingetragen vom Koordinator)

- **Oberfläche M2:** `RentAccountPage.tsx` (`export function RentAccountPage({ active, onDirtyChange }: ScreenProps)`),
  `RentSearchDialog.tsx`, `RentBookingDialog.tsx`, `RentSaleConfirmDialog.tsx`, `rentAccountApi.ts`,
  `rentAccountTypes.ts`; Bausteine aus `H/web/src/components/ui/` (`Toolbar`, `Table singleLine`,
  `Dialog`, `Pager`, `Picker`, `Banner`); Aufbau 2.7. **M4:** `RentTransferPage.tsx`,
  `rentTransferApi.ts`.
- `…Warehouse.Infrastructure/DependencyInjection.cs` (in `AddWarehouseInfrastructure`, die Datei
  kennt kein `TryAdd…`): `services.AddRentalPersistence();` (M1),
  `services.AddScoped<IRentAccountReadStore, RentAccountReadStore>();` (M2),
  `services.AddScoped<IRentIntegrationReadStore, RentIntegrationReadStore>();` und `services.AddRentalJobs();` (M3; (Gesamtplan) dazu
  `services.AddScoped<IRentLedger, RentLedger>();`, beides in `AddRentalOffers()`),
  `services.AddScoped<IRentTransferReadStore, RentTransferReadStore>();` (M4),
  `services.AddScoped<IRentLedgerReadStore, RentLedgerReadStore>();` (M6). Repositories, Zähler,
  die (Gesamtplan) fünf Ersatz-Umsetzungen (`services.TryAddScoped<IRentOrderDirectory, UnavailableRentOrderDirectory>();`
  usw.) und `TryAddSingleton(RentalSettings.Default)` trägt M1 selbst in `AddRentalPersistence` ein
  (Muster `…Invoice.Application/Invoices/InvoiceRegistration.cs:20-40`).
- `H/src/Helios.Api/Integration/IntegrationRegistration.cs`: `services.AddHeliosWarehouseIntegration(configuration);` (M5;
  (Gesamtplan) die Datei `WarehouseIntegrationRegistration.cs` legt Paket LK an, MV meldet
  `services.AddWarehouseRentalIntegration(configuration);`).
- `H/src/Helios.Api/Integration/Invoice/InvoiceIntegrationRegistration.cs`:
  `services.Replace(ServiceDescriptor.Scoped<IInvoiceRentSource, InvoiceRentSourceAdapter>());` (M5).
- Auftrag, `…Order.Infrastructure/Persistence/Orders/OrderFoundationRegistration.cs` (in `AddOrderFoundation`,
  dort stehen alle Ersatz-Umsetzungen des Auftrags): `services.TryAddScoped<IOrderRentGoods, UnavailableOrderRentGoods>();` (M5).
- `MenuCatalog.cs` (`PermissionPrefixes`): `["RentAccount"] = "warehouse.rentaccounts",`,
  `["ProjectTransferRentItem"] = "warehouse.renttransfer",`; (`ExtraPermissions`):
  `["RentAccount"] = [(".manage", rights => rights.MayDelete)],`.
- `H/web/src/app/screens.tsx`: `import { RentAccountPage } from '../features/warehouse/rentaccounts/RentAccountPage'`,
  `import { RentTransferPage } from '../features/warehouse/renttransfer/RentTransferPage'`,
  `['RentAccount', { component: RentAccountPage }]`, `['ProjectTransferRentItem', { component: RentTransferPage }]`.
- `H/tools/Helios.LegacyImport/Program.cs`: fünf Einträge in `tableImports`
  (`[RentAccountImport.Command] = ("rent-accounts-report.json", RentAccountImport.RunAsync)` usw. für
  `rent-journal`, `rent-history-counter`, `rent-links`, `rent-period-check`) und die Zeile der Hilfe.
- Projektdateien ((Gesamtplan G-W24) vom Koordinator vor W1 gesetzt): `H/tests/Helios.Modules.Warehouse.Tests` braucht Verweise auf
  `…Warehouse.Infrastructure` und `H/tools/Helios.LegacyImport`; `…Warehouse.Api` auf nichts Neues.
- Migration: eine Migration des `WarehouseDbContext` für die Tabellen aus 3 (Koordinator). Erster
  Controller des Moduls: Hinweis zu `MvcApplicationPartsAssemblyInfo` in `_auftrag-bau.md` beachten.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-Mk-01 | Mietkonto | «Neu» (`AddNewRentAccount` ohne Aufgabe), «Speichern» (gesperrt), Rückgängig … Einfügen, Editor öffnen, Menü «Ansicht», Bedingung «Container.Enabled», Laden über `LoadRecord` mit `usp_CUST_RENT_InitRentAccountOneRecord` | ohne Wirkung bzw. ohne Aufrufer; Funktionen des Browsers (`XR:143-178`, `:194-196`, `:401-433`) | vorgesehen |
| W-Mk-02 | Transfer | Sprachliste, Wert in nicht vorhandenes Feld, Schreibaufgabe `Transfer_xxxxx`, unsichtbare Knöpfe, Saldo-Abfrage `usp_CUST_GetCustomerBalanceDue` in der Kundenliste | ohne Wirkung; die Liste zeigt keinen Saldo (`XT:10-30`, `:71`, `:170-172`, `:204`; `TrCust:65-66`) | vorgesehen |
| W-Mk-03 | Konto | Versicherung, Kommission, Prozentsatz, Verantwortlich | im Mietkonto ohne Wirkung (`Remove:163-178` setzt 0 bzw. leer); gehören zum Entwurf «Kundenlager» | Kandidat |
| W-Mk-04 | Journal | `intPostOrderTaskID` (mal Etappe, mal Rückmeldung), `intUserID` (= Ersteller), `intCustomerID` (= Konto), Bereich, Sparte, `intInvoiceItemPeriodID` (Verweis und Merker) | doppelt oder zweckentfremdet (`Book:91`; `SP/usp_INVOv3_InitNewInvoiceSeries.sql:278-285`; `History:145-161`) | vorgesehen |
| W-Mk-05 | Artikel | Zähler `tblItem.decQtyAtCustomer` | abgeleitet (R-06); der Verkauf führt ihn heute nicht nach (F-06) | vorgesehen |
| W-Mk-06 | Querschnitt | `tblCustRentAccountJournal_Tmp`, Leeren im Nachtjob «delete temp data» | Hilfstabellen des Vorschlags (F-09) | vorgesehen |
| W-Mk-07 | Verlauf | Summentabellen `xst_trtCustRentHistoryTotal`, `…TotalProject` | Abfrage über die Einträge | vorgesehen |
| W-Mk-08 | Prozeduren | `usp_CUST_RENT_CloseCustRentAccountDetail`, `usp_INVOv3_GetRentItemList_OpenForInvoice`, `usp_CUST_RENT_GetCustRentOpenBalancePerPeriod`, `FN/udf_CUST_GetItemSoldQtyByRentAccount.sql` | ohne Aufrufer bzw. auskommentiert (nach A30 4; `History:33`) | Kandidat |
| W-Mk-09 | Periodenquelle | kundenbezogene Abrechnungsrhythmen beim Rechnen | gelesen, nie verwendet (`MR3:255-259`); die Felder bleiben am Kunden | vorgesehen |
| W-Mk-10 | Rückmeldung | Buchung ins Mietkonto | auskommentiert (`SP/usp_ORDE_SavePostOrder.sql:1272-1409`) | umgesetzt (RM W-Rm-01) |

### 9.2 Abweichungen (Korrekturen und Schutz)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-Mk-01 | Rechte | Rollen-Id 1 und 35 fest im Context; geprüft nur in der Oberfläche | Recht `manage` auf dem Server (3.8) | vorgesehen |
| A-Mk-02 | Verkauf | ohne Rückfrage, auch bei Saldo 0 und ohne Verkaufsartikel | Bestätigung; nur Saldo > 0 und genau ein Verkaufsartikel (R-14, R-15) | vorgesehen |
| A-Mk-03 | Anzeige | Journal aller geladenen Positionen auf einmal | Journal der gewählten Position (R-25) | vorgesehen |
| A-Mk-04 | Mietperioden | zwei Rechenwege, lauftagabhängig (F-08) | eine Regel 4.6; Beträge können gegenüber heute abweichen; Vergleich 7.6; Frage 1 | zu klären |
| A-Mk-05 | Abschlussrechnung | schliesst beim Speichern des Entwurfs, sobald die Position ganz zurückgegeben ist; Schliessen, Öffnen, Verkauf ändern Rechnungen | schliesst beim Abschliessen, wenn das «bis» die letzte Rückgabe erreicht; Rechnungen bleiben unverändert (R-11, R-41, R-42) | vorgesehen |
| A-Mk-06 | Transfer | F-13 | nur offene Positionen, Ziel offen, eine Etappe je Quelletappe, nur Aufträge mit Mietartikeln, Checkliste der Quelle, fortsetzbar (4.11) | vorgesehen |
| A-Mk-07 | Suche | im Client zusammengesetzte Abfrage über Auftrag und Dossier | Anzeigekopien an der Position, nachts nachgeführt (R-27) | vorgesehen |
| A-Mk-08 | Suche | Trefferzeile je Position, ohne Saldo-Status nichts (F-01) | Trefferzeile je Konto, Auftrag, Artikel; Vorgabe «Offene Konti» (R-23, R-24) | vorgesehen |
| A-Mk-09 | Modell | Kundenlager auf denselben Tabellen | Konten und Positionen beider Arten im selben Modul übernommen; Maske «Kundenlager» folgt | vorgesehen |
| A-Mk-10 | Journal | Text «Verkauf» und Wert 999'999'999 als Schalter | Eintragsart und Feld «im Verlauf erfasst» | vorgesehen |
| A-Mk-11 | Abacus | Duplikatsperre ohne Leistungsart 3413 | Schlüssel `ExportKey` fortlaufend, Übergabe nur unbestätigter Sätze (R-54 bis R-56) | vorgesehen |
| A-Mk-12 | Nachtläufe | fest Firma 1, Benutzer 1; Fehler still zurückgerollt; jeder Aufruf des Verlaufs ein weiterer Lauf | je Mandant, Systembenutzer, Protokoll, ein Lauf je Tag (R-49, R-50, R-53) | vorgesehen |
| A-Mk-13 | Suche | Filter über Bereich und Sparte der Etappe und über eine Auftragsposition der Art 3 (Abfrage über Auftrag und Etappe) | Bereich und Sparte des Auftrags, Art 3 oder 9 des Artikels der Position (Anzeigekopien, R-20, R-21) | vorgesehen |
| A-Mk-14 | Transfer | ein Lauf in einer Prozedur | Plan und ein Befehl je Quellauftrag, damit kein fremder Schreibaufruf eigene offene Änderungen mitspeichert (V S-1; 5) | vorgesehen |

---

## 10. Fragen an den Auftraggeber

(Gesamtplan 6) Zusammengeführt: 1 → G-1, 2 → G-5, 3 → G-10, 4 → G-6, 5 → G-7; 6 ist erledigt.

1. **Abrechnung der Mietperioden.** Heute rechnen Einzelrechnung und Serienfakturierung die Perioden
   verschieden, und in der Serie hängt die Periodenzahl vom Lauftag ab (4.6, B1 bis B7). Gilt künftig:
   Mietartikel in Halbmonaten (je 0.5), Lagermiete in Monaten (je 1), ein angebrochener Halbmonat bzw.
   Monat zählt ganz, die Menge ist der höchste Bestand im Halbmonat, fakturiert wird bis zum letzten
   abgeschlossenen Halbmonat vor dem Stichtag, der Halbmonat der Rückgabe zählt? **Vorläufig:** ja;
   der Prüflauf 7.6 zeigt vor der Einführung, wie stark das von den heute fakturierten Beträgen abweicht.
2. **Rechte.** «Buchung», «Konto schliessen» und «Konto öffnen» sehen heute nur zwei fest eingetragene
   Rollen: «System Admin» und «Disposition mit Rechnugstellung»; «Offener Saldo Verkauf» kann jeder
   Benutzer der Maske. Wer soll was dürfen? **Vorläufig:** Verkauf mit «Ändern», die drei anderen mit
   «Löschen» der Zugriffsberechtigung «Mietkonto». Weil «Löschen» dort heute 15 Rollen haben (der
   Schalter wirkt in dieser Maske sonst nicht), lässt der Administrator ihn nach der Übernahme nur bei
   diesen zwei Rollen; so bleibt der Kreis wie heute.
3. **Mietverlauf.** Der nächtliche Verlauf umfasst 6,2 Mio. Tageszeilen (1,3 GB) für die Excel-Listen
   «MietmaterialAmortisation». Übernehmen oder im Altsystem lassen? **Vorläufig:** nicht übernommen;
   Helios beginnt mit dem ersten eigenen Lauf, der Schlüssel der Projektbuchung setzt den alten
   Zähler fort. (Hält den Bau nicht auf.)
4. **Automatisches Schliessen.** Soll der Nachtlauf weiterhin jede Nacht alle Mietartikel ohne
   Seriennummer zurückbuchen, schliessen und als «Verkauf» an Abacus melden (A30 Frage 5)?
   **Vorläufig:** ja, wie heute.
5. **Transfer.** Sollen auch geschlossene und ausgeglichene Mietpositionen samt ihrer fakturierten
   Auftragsposition ins Zieldossier wandern (wie heute), und darf das Ziel ein abgeschlossenes
   Dossier sein? **Vorläufig:** nur offene Positionen; das Ziel muss offen und nicht gesperrt sein.
6. **Lieferungen ohne Lager.** (Gesamtplan: erledigt – die Lagerbuchungen kommen mit Paket LB in Welle W3, vor
   der Einführung.) Neue Mietkonto-Positionen entstehen nur aus dem Lager; solange das
   Lager im Nachbau fehlt, entsteht keine. Braucht es bis dahin eine Erfassung von Hand (neu)?
   **Vorläufig:** nein; das Mietkonto geht mit dem Lager in Betrieb, die Befehle für das Lager sind
   gebaut und getestet.

### 10.1 Annahmen, bei der Abnahme zu bestätigen

Kunde des Kontos statt des Auftrags in der Suche (R-22) · inaktive Dossiers erscheinen in der Suche
(R-24) · Rest einer Rücknahme ohne passende Position wird abgelehnt (R-03) · geschlossene Position
nimmt keine Lieferung an (R-05) · Rückfallpreisliste 83 und Kurs des Auftrags beim Verkauf (R-16) ·
Perioden einer stornierten Rechnung gelten wieder als offen (R-42, VM-4) · Kundenliste des Transfers
nur mit offenen Mietartikeln (R-60) · Quell-Dossiers nach dem Kunden des Kontos statt des Dossiers
(R-61) · Suche über die Art 3 oder 9 des Artikels statt über eine Auftragsposition der Art 3 (R-20) ·
Bereich und Sparte des Auftrags statt der Etappe (R-21) · «Aktualisieren» lädt auch die geladene
Auswahl neu (2.1) · Abschlussrechnung erst, wenn das «bis» die letzte Rückgabe erreicht (R-41) ·
Bewegungsdatum der automatischen Rücknahme = Zeitpunkt des Laufs (R-47) · Stichtag 01.07.2024 der
Projektbuchungen bleibt (R-55) · Doppelklick auf einen Auftrag öffnet
ihn (6.5) · Kopfzeile ohne Adresse (R-26) · Höhe der drei Bereiche wie im Original (2.7).

### 10.2 Nicht gelesen oder offen geblieben

- Nur auszugsweise gelesen: `Store` (Zeilen 326-470, Verteilung der Rücknahme), die Scanner-Prozeduren
  `SDsp_/SDsp2_WARE_SaveMoveOut/In` (nur Köpfe), `usp_WARE_BOX_SaveWarehouseBox` (nur Kopf),
  `usp_CUST_InitRentAccountCustWarehouse` und `usp_CUST_SaveCustRentAccountDetail` (Kundenlager, nur
  Stellen mit der Kontoart), `SP/usp_INVOv3_InitNewInvoiceSeries.sql` (Stellen 270-345, 735-760,
  1040-1080), `SP/Esp_EXCEL_SerienfakturierungVergleich.sql` (Kopf, 660-700, 900-962).
- Nicht gelesen: `usp_INVOv2_InitInvoiceRentItemOrderList` (welche Aufträge die Einzelrechnung wegen
  Miete anbietet; im Nachbau entscheidet die Liste der Rechnung nach RE R-10, R-11),
  `usp_RPLL_15xx`, `Esp_EXCEL_Mietkonto*`, die Berichtsdatei `MietartikelKontodetailListe.lst` (liegt
  nicht vor), die Daten selbst (keine Datenbank).
- Geklärt bei der Prüfung: Rolle 35 heisst «Disposition mit Rechnugstellung», Rolle 1 «System Admin»
  (`output/export/identity/tblRole.json`; Frage 2). Den «Transfer Mietartikel» darf heute nur die
  Rolle 1 öffnen (`xst_ContextAccess.json`).
- Offen: wie viele Konten der Art 2 und wie viele offene Positionen es gibt (Bericht der Übernahme); ob Seriennummern im WMS-Entwurf am Mietkonto hängen (Port
  `IRentSerialNumbers` vorbereitet); die Abbildung der Lager-, Scanner- und Box-Buchungen auf
  `RecordRentDelivery`/`RecordRentReturn` gehört zum Entwurf des Lagers ((Gesamtplan 3.3) entfällt: das Lager bucht über `IRentLedger`).
